using DoWar.Game.Contracts;

namespace DoWar.Core;

public sealed class GameEngine
{
    public const int MaxRounds = 12;
    private const int ActionsPerTurn = 3;
    private readonly MapDefinition map;
    private readonly SeatOptions[] seats;
    private readonly ObjectiveView[] objectives;
    private readonly int[] order;
    private readonly Random random;
    private readonly Position[] positions;
    private readonly bool[] supplied;
    private readonly HashSet<int> remainingInRound;
    private readonly List<GameEvent> events = [];
    private int activeIndex;
    private int round = 1;
    private int reinforcements;
    private int actionsLeft;
    private TurnPhase phase;
    private MatchOutcome? outcome;
    private long nextEvent;

    public int ActiveSeat => order[activeIndex];
    public bool IsFinished => outcome is not null;

    public GameEngine(GameOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.Seats.Count is < 3 or > 4 || options.Seats.Any(seat =>
            string.IsNullOrWhiteSpace(seat.Name) || seat.Name.Trim().Length > 20))
            throw new ArgumentException("Escolha três ou quatro participantes com nomes de até 20 caracteres.");

        map = GameMaps.Get(options.Scenario);
        seats = options.Seats.Select(seat => seat with { Name = seat.Name.Trim() }).ToArray();
        random = new Random(options.Seed);
        order = Enumerable.Range(0, seats.Length).ToArray();
        random.Shuffle(order);
        remainingInRound = [.. order];
        objectives = Objectives.CatalogFor(map.Scenario).ToArray();
        random.Shuffle(objectives);
        positions = new Position[map.Territories.Length];
        supplied = new bool[positions.Length];

        DealTerritories();
        RefreshSupply();
        OpenTurn();
    }

    public GameSnapshot View(int? privateSeat = null, bool awaitingHandoff = false)
    {
        var territories = positions.Select((position, id) =>
            new TerritoryView(id, position.Owner, position.Troops, supplied[id])).ToArray();
        var seatViews = seats.Select((seat, id) =>
        {
            var owned = territories.Where(territory => territory.Owner == id).ToArray();
            return new SeatView(id, seat.Name, seat.IsBot, owned.Length,
                owned.Sum(territory => territory.Troops), owned.Length == 0);
        }).ToArray();
        var objective = !awaitingHandoff && !IsFinished && privateSeat is int id && id >= 0 && id < seats.Length
            ? objectives[id]
            : null;

        return new(map, territories, seatViews, ActiveSeat, round, MaxRounds, phase,
            reinforcements, actionsLeft, awaitingHandoff, objective, events.TakeLast(36).ToArray(), outcome);
    }

    public CommandResult Apply(int seat, GameCommand command)
    {
        if (IsFinished) return Reject("Esta partida já terminou.");
        if (seat != ActiveSeat) return Reject("Aguarde o seu turno.");
        if (command.Kind == CommandKind.Reinforce) return Reinforce(command);
        if (phase != TurnPhase.Operations) return Reject("Distribua todos os reforços primeiro.");

        if (command.Kind == CommandKind.EndTurn)
        {
            CloseTurn();
            return new(true);
        }

        if (actionsLeft == 0) return Reject("Você já usou todas as operações deste turno.");
        if (!Exists(command.Origin) || !Exists(command.Target)
            || !map.Territories[command.Origin].Neighbors.Contains(command.Target))
            return Reject("Escolha dois territórios ligados por uma rota.");

        var origin = positions[command.Origin];
        var target = positions[command.Target];
        if (origin.Owner != seat) return Reject("A origem precisa ser sua.");
        if (command.Amount <= 0 || command.Amount >= origin.Troops)
            return Reject("Deixe pelo menos uma tropa de guarda na origem.");

        if (command.Kind == CommandKind.Move && target.Owner == seat)
        {
            positions[command.Origin] = origin with { Troops = origin.Troops - command.Amount };
            positions[command.Target] = target with { Troops = target.Troops + command.Amount };
            actionsLeft--;
            Log(EventKind.Moved, $"{seats[seat].Name} moveu {Troops(command.Amount)} para {map.Territories[command.Target].Name}.");
            return new(true);
        }

        if (command.Kind == CommandKind.Attack && target.Owner != seat && command.Amount <= 3)
        {
            actionsLeft--;
            Attack(command, origin, target);
            return new(true);
        }

        return Reject("Essa operação não é válida para o destino e a quantidade escolhidos.");
    }

    private CommandResult Reinforce(GameCommand command)
    {
        if (phase != TurnPhase.Reinforcements)
            return Reject("A fase de reforços já terminou.");
        if (!Exists(command.Target) || positions[command.Target].Owner != ActiveSeat)
            return Reject("Escolha um território que você controla.");
        if (command.Amount <= 0 || command.Amount > reinforcements)
            return Reject("Escolha uma quantidade dentro dos reforços disponíveis.");

        var position = positions[command.Target];
        positions[command.Target] = position with { Troops = position.Troops + command.Amount };
        reinforcements -= command.Amount;
        Log(EventKind.Reinforced, $"{seats[ActiveSeat].Name} alocou {Troops(command.Amount)} em {map.Territories[command.Target].Name}.");
        if (reinforcements == 0) phase = TurnPhase.Operations;
        return new(true);
    }

    private void Attack(GameCommand command, Position origin, Position target)
    {
        var attack = random.Next(1, 7);
        var defense = random.Next(1, 7);
        var defenseBonus = Math.Min(3, target.Troops);
        var wins = attack + command.Amount > defense + defenseBonus;
        var battle = new BattleView(attack, defense, command.Amount, defenseBonus, wins);
        var territory = map.Territories[command.Target].Name;
        Log(EventKind.Attacked, wins
            ? $"{seats[origin.Owner].Name} venceu a rolagem em {territory}. A defesa perdeu uma tropa."
            : $"{seats[target.Owner].Name} defendeu {territory}. O ataque perdeu uma tropa.", battle);

        if (!wins)
        {
            positions[command.Origin] = origin with { Troops = origin.Troops - 1 };
            return;
        }

        if (target.Troops > 1)
        {
            positions[command.Target] = target with { Troops = target.Troops - 1 };
            return;
        }

        positions[command.Origin] = origin with { Troops = origin.Troops - command.Amount };
        positions[command.Target] = new(origin.Owner, command.Amount);
        RefreshSupply();
        Log(EventKind.Conquered, $"{seats[origin.Owner].Name} conquistou {territory}.");
        if (positions.All(position => position.Owner != target.Owner))
        {
            remainingInRound.Remove(target.Owner);
            Log(EventKind.Eliminated, $"{seats[target.Owner].Name} saiu da partida.");
        }
        if (positions.All(position => position.Owner == origin.Owner))
            Finish(FinishReason.LastPlayer, origin.Owner);
    }

    private void CloseTurn()
    {
        if (Objectives.IsComplete(objectives[ActiveSeat].Kind, View(), ActiveSeat))
        {
            Finish(FinishReason.Objective, ActiveSeat, objectives[ActiveSeat]);
            return;
        }

        remainingInRound.Remove(ActiveSeat);
        if (remainingInRound.Count == 0)
        {
            if (round == MaxRounds)
            {
                Finish(FinishReason.Draw);
                return;
            }

            round++;
            remainingInRound.UnionWith(positions.Select(position => position.Owner));
        }

        do { activeIndex = (activeIndex + 1) % order.Length; }
        while (!remainingInRound.Contains(ActiveSeat));
        OpenTurn();
    }

    private void OpenTurn()
    {
        reinforcements = 2 + Math.Min(2, Enumerable.Range(0, positions.Length)
            .Count(id => supplied[id] && positions[id].Owner == ActiveSeat) / 4);
        actionsLeft = ActionsPerTurn;
        phase = TurnPhase.Reinforcements;
        Log(EventKind.TurnStarted, $"Começou o turno de {seats[ActiveSeat].Name}.");
    }

    private void Finish(FinishReason reason, int? winner = null, ObjectiveView? objective = null)
    {
        phase = TurnPhase.Finished;
        reinforcements = 0;
        actionsLeft = 0;
        outcome = new(reason, winner, objective);
        Log(EventKind.Finished, winner is int id
            ? $"{seats[id].Name} venceu a partida."
            : "A partida terminou empatada.");
    }

    private void DealTerritories()
    {
        var dealOrder = order.ToArray();
        random.Shuffle(dealOrder);
        var depots = map.Territories.Where(territory => territory.Depot).Select(territory => territory.Id).ToArray();
        var land = map.Territories.Where(territory => !territory.Depot).Select(territory => territory.Id).ToArray();
        random.Shuffle(depots);
        random.Shuffle(land);
        var dealt = new int[seats.Length];
        for (var i = 0; i < depots.Length; i++)
        {
            var owner = dealOrder[i % seats.Length];
            positions[depots[i]] = new(owner, 2);
            dealt[owner]++;
        }

        var nextLand = 0;
        var quota = positions.Length / seats.Length;
        var extraSeats = positions.Length % seats.Length;
        for (var index = 0; index < dealOrder.Length; index++)
        {
            var owner = dealOrder[index];
            var territoryCount = quota + (index < extraSeats ? 1 : 0);
            for (var i = dealt[owner]; i < territoryCount; i++)
                positions[land[nextLand++]] = new(owner, 2);
        }
    }

    private void RefreshSupply()
    {
        Array.Clear(supplied);
        var reachable = new Queue<int>();
        foreach (var depot in map.Territories.Where(territory => territory.Depot))
        {
            supplied[depot.Id] = true;
            reachable.Enqueue(depot.Id);
        }

        while (reachable.TryDequeue(out var id))
        {
            foreach (var neighbor in map.Territories[id].Neighbors)
            {
                if (supplied[neighbor] || positions[neighbor].Owner != positions[id].Owner)
                    continue;
                supplied[neighbor] = true;
                reachable.Enqueue(neighbor);
            }
        }
    }

    private bool Exists(int id) => id >= 0 && id < positions.Length;
    private void Log(EventKind kind, string message, BattleView? battle = null) =>
        events.Add(new(++nextEvent, kind, round, message, battle));
    private static string Troops(int count) => $"{count} {(count == 1 ? "tropa" : "tropas")}";
    private static CommandResult Reject(string message) => new(false, message);
    private readonly record struct Position(int Owner, int Troops);
}
