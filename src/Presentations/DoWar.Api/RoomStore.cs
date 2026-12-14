using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DoWar.Client.Local;
using DoWar.Core;
using DoWar.Game.Contracts;

namespace DoWar.Api;

public sealed class RoomStore
{
    private const string CodeAlphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    private const int PreviousRuleVersion = 1;
    private const int RuleVersion = 4;
    private static readonly TimeSpan JoinWindow = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan TurnDuration = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan PresenceWindow = TimeSpan.FromSeconds(22);
    private static readonly TimeSpan Reservation = TimeSpan.FromMinutes(2);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly object gate = new();
    private readonly Dictionary<string, RoomRuntime> rooms = new(StringComparer.OrdinalIgnoreCase);
    private readonly string path;

    public RoomStore(IConfiguration configuration, IWebHostEnvironment environment, ILogger<RoomStore> logger)
    {
        path = configuration["DoWar:RoomPath"] ?? Path.Combine(environment.ContentRootPath, "App_Data", "rooms");
        Directory.CreateDirectory(path);
        foreach (var file in Directory.EnumerateFiles(path, "*.json"))
        {
            try
            {
                var record = JsonSerializer.Deserialize<StoredRoom>(File.ReadAllText(file), JsonOptions);
                if (record is null || record.RuleVersion is < PreviousRuleVersion or > RuleVersion) continue;
                var runtime = new RoomRuntime(record, Replay(record));
                rooms[record.Code] = runtime;
            }
            catch (Exception error) when (error is IOException or JsonException or InvalidOperationException)
            {
                logger.LogError(error, "Erro ao recuperar sala persistida {File}.", Path.GetFileName(file));
            }
        }
    }

    public RoomResult Create(CreateRoomRequest request)
    {
        var name = CleanName(request.Name);
        if (name is null || request.Capacity is < 2 or > 6) return Fail(422, "Informe um nome e escolha de dois a seis vagas.");
        lock (gate)
        {
            string code;
            do { code = RandomCode(); } while (rooms.ContainsKey(code));

            var token = NewToken();
            var record = new StoredRoom(code, request.Capacity, RuleVersion, [new(name, TokenHash(token))],
                null, [], 1, null, 0, false, null, null, DateTimeOffset.UtcNow);
            Save(record);
            var room = new RoomRuntime(record, null);
            room.LastSeen[0] = DateTimeOffset.UtcNow;
            rooms.Add(code, room);
            return Ok(room, 0, token);
        }
    }

    public RoomResult Join(string code, JoinRoomRequest request)
    {
        var name = CleanName(request.Name);
        if (name is null) return Fail(422, "Informe um nome de até 20 caracteres.");
        lock (gate)
        {
            if (!rooms.TryGetValue(code, out var room)) return Fail(404, "Código de sala inválido.");
            if (room.Engine is not null || room.State.Members.Length >= room.State.Capacity)
                return Fail(409, "A sala está cheia ou a partida já começou.");

            var token = NewToken();
            var seat = room.State.Members.Length;
            Commit(room, room.State with
            {
                Members = [.. room.State.Members, new(name, TokenHash(token))],
                Version = room.State.Version + 1
            }, null);
            room.LastSeen[seat] = DateTimeOffset.UtcNow;
            return Ok(room, seat, token);
        }
    }

    public RoomResult Get(string code, string? token)
    {
        lock (gate)
        {
            if (!TryAuthorize(code, token, out var room, out var seat)) return Unauthorized();
            return Ok(room, seat);
        }
    }

    public RoomResult Start(string code, string? token)
    {
        lock (gate)
        {
            if (!TryAuthorize(code, token, out var room, out var seat)) return Unauthorized();
            if (seat != 0) return Fail(403, "Apenas quem criou a sala pode iniciar.");
            if (room.Engine is not null) return Ok(room, seat);

            LaunchGame(room, DateTimeOffset.UtcNow);
            return Ok(room, seat);
        }
    }

    public RoomResult Apply(string code, string? token, RoomCommand request)
    {
        lock (gate)
        {
            if (!TryAuthorize(code, token, out var room, out var seat)) return Unauthorized();
            if (request.Id == Guid.Empty || request.Command is null) return Fail(422, "Comando inválido.");
            var accepted = room.State.Commands.FirstOrDefault(item => item.Seat == seat && item.Id == request.Id);
            if (accepted is not null)
                return accepted.Command == request.Command ? Ok(room, seat) : Fail(422, "O identificador pertence a outra jogada.");

            if (room.State.Version != request.ExpectedVersion)
                return Fail(409, "A partida foi atualizada. Confira o tabuleiro antes de tentar novamente.", View(room, seat));
            if (room.Engine is null || room.Engine.IsFinished || IsReplaced(room.State, seat))
                return Fail(409, "Esta vaga não pode jogar agora.", View(room, seat));
            if (room.State.BotTurn || DateTimeOffset.UtcNow >= room.State.Deadline)
                return Fail(409, "O tempo do turno terminou.", View(room, seat));

            var result = ApplyMove(room, new(seat, request.Id, request.Command), room.State, DateTimeOffset.UtcNow);
            return result.Accepted ? Ok(room, seat) : Fail(422, result.Error!, View(room, seat));
        }
    }

    private static readonly string[] BotNames =
        ["Companhia de Ferro", "Casa da Maré", "Vanguarda Rubra", "Círculo da Bruma", "Legião Amazônica", "Pacto do Litoral"];

    private void LaunchGame(RoomRuntime room, DateTimeOffset now)
    {
        var members = room.State.Members.ToList();
        for (var bot = 0; members.Count < room.State.Capacity; bot++)
            members.Add(new(BotNames[bot], null));

        var start = room.State with
        {
            Seed = RandomNumberGenerator.GetInt32(int.MaxValue),
            Members = members.ToArray(),
            Deadline = now + TurnDuration,
            RuleVersion = RuleVersion,
            Deal = TerritoryDeal.Balanced,
            MaxRounds = 12,
            Version = room.State.Version + 1
        };
        Commit(room, start, Replay(start));
    }

    public string[] Tick()
    {
        var changed = new List<string>();
        var now = DateTimeOffset.UtcNow;
        lock (gate)
        {
            foreach (var room in rooms.Values)
            {
                if (room.Engine is null && room.State.CreatedAt is { } created && now >= created + JoinWindow)
                {
                    LaunchGame(room, now);
                    changed.Add(room.State.Code);
                }

                var engine = room.Engine;
                if (engine is null || engine.IsFinished) continue;

                var state = room.State;
                var replaced = state.Replaced;
                for (var seat = 0; seat < state.Members.Length; seat++)
                    if (state.Members[seat].TokenHash is not null && now - room.LastSeen[seat] >= Reservation)
                        replaced |= 1 << seat;

                var active = engine.ActiveSeat;
                var permanentBot = state.Members[active].TokenHash is null || (replaced & (1 << active)) != 0;
                var expired = now >= state.Deadline;
                if (permanentBot || expired || state.BotTurn)
                {
                    var game = engine.View(active);
                    var playAsBot = permanentBot || state.BotTurn || now - room.LastSeen[active] >= PresenceWindow;
                    var command = playAsBot ? BotStrategy.Choose(game) : PassCurrentPhase(game);
                    var next = state with { Replaced = replaced, BotTurn = playAsBot };
                    if (ApplyMove(room, new(active, null, command), next, now).Accepted)
                        changed.Add(state.Code);
                }
                else if (replaced != state.Replaced)
                {
                    Commit(room, state with { Replaced = replaced, Version = state.Version + 1 }, engine);
                    changed.Add(state.Code);
                }
            }
        }
        return changed.ToArray();
    }

    private CommandResult ApplyMove(RoomRuntime room, StoredCommand move, StoredRoom state, DateTimeOffset now)
    {
        var next = Replay(state)!;
        var result = next.Apply(move.Seat, move.Command);
        if (!result.Accepted) return result;

        var newTurn = move.Command.Kind == CommandKind.EndTurn || next.IsFinished;
        Commit(room, state with
        {
            Commands = [.. state.Commands, move],
            Version = state.Version + 1,
            Deadline = next.IsFinished ? null : newTurn ? now + TurnDuration : state.Deadline,
            BotTurn = !newTurn && state.BotTurn
        }, next);
        return result;
    }

    private static GameCommand PassCurrentPhase(GameSnapshot game) => game.Phase == TurnPhase.Reinforcements
        ? new(CommandKind.Reinforce, Target: game.Territories.First(territory => territory.Owner == game.ActiveSeat).Id, Amount: game.Reinforcements)
        : new(CommandKind.EndTurn);

    private void Commit(RoomRuntime room, StoredRoom state, GameEngine? engine)
    {
        Save(state);
        room.State = state;
        room.Engine = engine;
    }

    private void Save(StoredRoom room)
    {
        var file = Path.Combine(path, room.Code + ".json");
        var pending = file + ".tmp";
        using (var stream = File.Create(pending))
        {
            JsonSerializer.Serialize(stream, room, JsonOptions);
            stream.Flush(flushToDisk: true);
        }
        File.Move(pending, file, overwrite: true);
    }

    private static GameEngine? Replay(StoredRoom room)
    {
        if (room.Seed is not int seed) return null;
        var seats = room.Members.Select(member => new SeatOptions(member.Name, member.TokenHash is null)).ToArray();
        var scenario = room.RuleVersion == 1 ? GameScenario.Orla : GameScenario.Brazil;
        var engine = new GameEngine(new(seats, seed, scenario,
            MaxRounds: room.MaxRounds ?? 12, Deal: room.Deal ?? TerritoryDeal.Balanced));
        foreach (var command in room.Commands)
            if (!engine.Apply(command.Seat, command.Command).Accepted)
                throw new InvalidOperationException("A sequência gravada contém uma jogada inválida.");
        return engine;
    }

    private bool TryAuthorize(string code, string? token, out RoomRuntime room, out int seat)
    {
        seat = -1;
        room = null!;
        if (token is null || token.Length != 64 || !rooms.TryGetValue(code, out var found)) return false;
        var hash = TokenHash(token);
        seat = Array.FindIndex(found.State.Members, member => member.TokenHash == hash);
        if (seat < 0) return false;
        room = found;
        var now = DateTimeOffset.UtcNow;
        if (room.Engine is not null && now - room.LastSeen[seat] >= Reservation && !IsReplaced(room.State, seat))
        {
            Commit(room, room.State with
            {
                Replaced = room.State.Replaced | (1 << seat),
                Version = room.State.Version + 1
            }, room.Engine);
        }
        room.LastSeen[seat] = now;
        return true;
    }

    private static bool IsReplaced(StoredRoom room, int seat) => (room.Replaced & (1 << seat)) != 0;
    private static RoomResult Unauthorized() => Fail(401, "Sessão da sala inválida.");
    private static RoomResult Fail(int status, string error, RoomSnapshot? room = null) => new(status, new(room, error));
    private static RoomResult Ok(RoomRuntime room, int seat, string? token = null) => new(200, new(View(room, seat), Token: token));

    private static RoomSnapshot View(RoomRuntime room, int seat)
    {
        var state = room.State;
        var members = state.Members.Select((member, index) =>
            new RoomMember(index, member.Name, member.TokenHash is null || IsReplaced(state, index))).ToArray();
        var replaced = IsReplaced(state, seat);
        var game = room.Engine?.View(replaced ? null : seat);
        if (game is not null)
            game = game with { Seats = game.Seats.Select(entry =>
                entry with { IsBot = members[entry.Id].IsBot || (state.BotTurn && entry.Id == game.ActiveSeat) }).ToArray() };
        return new(state.Code, state.Capacity, seat, seat == 0, state.Version, members, game, state.Deadline, replaced,
            room.Engine is null && state.CreatedAt is { } created ? created + JoinWindow : null);
    }

    private static string? CleanName(string? value) => value?.Trim() is { Length: >= 1 and <= 20 } name ? name : null;
    private static string RandomCode() => new(Enumerable.Range(0, 6)
        .Select(_ => CodeAlphabet[RandomNumberGenerator.GetInt32(CodeAlphabet.Length)]).ToArray());
    private static string NewToken() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    private static string TokenHash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private sealed record StoredMember(string Name, string? TokenHash);
    private sealed record StoredCommand(int Seat, Guid? Id, GameCommand Command);
    private sealed record StoredRoom(string Code, int Capacity, int RuleVersion, StoredMember[] Members,
        int? Seed, StoredCommand[] Commands, long Version, DateTimeOffset? Deadline, int Replaced, bool BotTurn,
        TerritoryDeal? Deal = null, int? MaxRounds = null, DateTimeOffset? CreatedAt = null);
    private sealed class RoomRuntime(StoredRoom state, GameEngine? engine)
    {
        public StoredRoom State { get; set; } = state;
        public GameEngine? Engine { get; set; } = engine;
        public DateTimeOffset[] LastSeen { get; } = Enumerable.Repeat(DateTimeOffset.UtcNow, state.Capacity).ToArray();
    }
}

public record RoomResult(int Status, RoomReply Reply);
