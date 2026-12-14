using DoWar.Client.Local;
using DoWar.Core;
using DoWar.Game.Contracts;

VerifyMap();
VerifyValidationAndSeed();
VerifyHandoff();
VerifyNoCombatDraw();
VerifyDealOptions();
VerifyTurnLocks();
var simulated = Simulate(100);
Console.WriteLine($"Mapa, privacidade, validação, sorteio e empate verificados. {simulated} partidas completas com bots.");

static void VerifyMap()
{
    var orla = GameMaps.Get(GameScenario.Orla);
    Check(orla.Territories.Length == 24 && orla.Regions.Length == 4, "mapa de replays antigos");
    VerifyRoutes(orla);
    var map = GameMaps.Get(GameScenario.Brazil);
    Check(map.Territories.Length == 27 && map.Regions.Length == 5, "26 estados e DF em cinco regiões");
    Check(map.Territories.Select(territory => territory.Code).ToHashSet().SetEquals(
        "AC AL AP AM BA CE DF ES GO MA MT MS MG PA PB PR PE PI RJ RN RS RO RR SC SP SE TO".Split(' ')),
        "siglas das unidades federativas");
    Check(map.Territories.All(territory => territory.Geometry is { Length: > 0 }
        && territory.Geometry.All(polygon => polygon.Boundary.Length >= 3)), "geometrias dos estados");
    Check(map.Regions.Select(region => map.Territories.Count(territory => territory.Region == region.Id))
        .SequenceEqual(new[] { 7, 9, 4, 3, 4 }), "composição das regiões oficiais");
    var df = map.Territories.Single(territory => territory.Code == "DF");
    Check(df.Neighbors.Select(id => map.Territories[id].Code).ToHashSet().SetEquals(new[] { "GO", "MG" }),
        "fronteiras oficiais do DF");
    var cities = map.Territories.SelectMany(territory => territory.Cities ?? []).ToArray();
    Check(map.PopulationYear == 2026 && cities.Length == 49 && cities.All(city => city.Population > 500_000),
        "corte das estimativas populacionais do IBGE");
    Check(df.Cities is [{ Name: "Brasília", Population: 3_009_996, LogisticsHub: true }], "cidade e polo do DF");
    Check(cities.Any(city => city.Name == "Boa Vista" && city.Population == 500_965), "cidade perto do corte populacional");
    VerifyRoutes(map);
}

static void VerifyRoutes(MapDefinition map)
{
    Check(map.Territories.Select(territory => territory.Id).SequenceEqual(Enumerable.Range(0, map.Territories.Length)), "IDs");
    foreach (var territory in map.Territories)
        foreach (var neighbor in territory.Neighbors)
            Check(map.Territories[neighbor].Neighbors.Contains(territory.Id), "rota bidirecional");

    Check(Reach(map, 0, _ => true).Count == map.Territories.Length, "conectividade do mapa");
    foreach (var region in map.Regions)
    {
        var land = map.Territories.Where(territory => territory.Region == region.Id).ToArray();
        Check(land.Count(territory => territory.Depot) == 2, "dois polos logísticos por região");
        // O DF faz parte do Centro-Oeste e também faz fronteira com Minas Gerais.
        Check(Reach(map, land[0].Id, id => map.Territories[id].Region == region.Id).Count == land.Length, "conectividade regional");
    }
}

static void VerifyValidationAndSeed()
{
    foreach (var size in new[] { 3, 4 })
    {
        var engine = Create(size, 33, TerritoryDeal.Random);
        var initial = engine.View(engine.ActiveSeat);
        var duplicate = Create(size, 33, TerritoryDeal.Random).View(engine.ActiveSeat);
        Check(initial.Territories.SequenceEqual(duplicate.Territories) && initial.Objective == duplicate.Objective
            && initial.ActiveSeat == duplicate.ActiveSeat, "sorteio repetível");
        var statesPerSeat = initial.Seats.Select(seat => seat.Territories).Order().ToArray();
        Check(statesPerSeat.SequenceEqual(size == 3 ? new[] { 9, 9, 9 } : new[] { 6, 7, 7, 7 }), "lotes iniciais equilibrados");
        var depotsPerSeat = initial.Territories.Where(territory => initial.Map.Territories[territory.Id].Depot)
            .GroupBy(territory => territory.Owner).Select(group => group.Count()).Order().ToArray();
        Check(depotsPerSeat.SequenceEqual(size == 3 ? new[] { 3, 3, 4 } : new[] { 2, 2, 3, 3 }), "depósitos iniciais");

        var home = initial.Territories.First(territory => territory.Owner == initial.ActiveSeat).Id;
        var enemy = initial.Territories.First(territory => territory.Owner != initial.ActiveSeat).Id;
        Check(!engine.Apply(initial.ActiveSeat, new(CommandKind.EndTurn)).Accepted, "reforço obrigatório");
        Check(!engine.Apply(initial.ActiveSeat, new(CommandKind.Reinforce, Target: enemy, Amount: 1)).Accepted, "posse do reforço");
        Check(!engine.Apply(initial.ActiveSeat, new(CommandKind.Reinforce, Target: -1, Amount: 1)).Accepted, "ID fora do mapa");
        Check(!engine.Apply(initial.ActiveSeat, new(CommandKind.Reinforce, Target: home, Amount: int.MaxValue)).Accepted, "saldo do reforço");
        Check(!engine.Apply((initial.ActiveSeat + 1) % size, new(CommandKind.Reinforce, Target: home, Amount: 1)).Accepted, "vaga do comando");
        var after = engine.View();
        Check(initial.Territories.SequenceEqual(after.Territories) && initial.Events.SequenceEqual(after.Events)
            && initial.Reinforcements == after.Reinforcements && after.Objective is null, "rejeição sem mutação");
        Check(engine.Apply(initial.ActiveSeat, new(CommandKind.Reinforce, Target: home, Amount: initial.Reinforcements)).Accepted,
            "reforço válido");
        Check(!engine.Apply(initial.ActiveSeat, new(CommandKind.Move, home, home, 1)).Accepted, "movimento inválido");
        Check(engine.View().Phase == TurnPhase.Operations && engine.View().ActionsLeft == 3, "orçamento de operações");
    }
}

static void VerifyHandoff()
{
    var session = new LocalGameSession();
    session.Start(new([new("Ana", false), new("Bruno", false), new("Clara", false)], 7));
    var hidden = session.Snapshot!;
    Check(hidden.AwaitingHandoff && hidden.Objective is null, "missão oculta antes da passagem");
    Check(!session.Send(new(CommandKind.EndTurn)).Accepted, "comando bloqueado na passagem");
    session.AcknowledgeHandoff();
    var ready = session.Snapshot!;
    Check(ready.Objective is not null, "missão revelada à vaga ativa");
    var owned = ready.Territories.First(territory => territory.Owner == ready.ActiveSeat);
    Check(session.Send(new(CommandKind.Reinforce, Target: owned.Id, Amount: ready.Reinforcements)).Accepted, "ação local");
    Check(session.Send(new(CommandKind.EndTurn)).Accepted, "fim do turno local");
    Check(session.Snapshot is { AwaitingHandoff: true, Objective: null } && session.Snapshot.ActiveSeat != ready.ActiveSeat,
        "missão oculta na troca de turno");
}

static void VerifyNoCombatDraw()
{
    var engine = Create(4, 72);
    var turns = 0;
    while (!engine.IsFinished)
    {
        var game = engine.View();
        var owned = game.Territories.First(territory => territory.Owner == game.ActiveSeat).Id;
        Check(engine.Apply(game.ActiveSeat, new(CommandKind.Reinforce, Target: owned, Amount: game.Reinforcements)).Accepted, "reforço");
        Check(engine.Apply(game.ActiveSeat, new(CommandKind.EndTurn)).Accepted, "passagem válida");
        Check(++turns <= 48, "limite de turnos");
    }
    Check(engine.View() is { Round: 12, Outcome.Reason: FinishReason.Draw } && turns == 48, "empate na rodada 12");
}

static void VerifyDealOptions()
{
    foreach (var size in new[] { 3, 4, 6 })
    {
        var engine = new GameEngine(new(
            Enumerable.Range(1, size).Select(id => new SeatOptions($"Bot {id}", true)).ToArray(),
            91, Deal: TerritoryDeal.Balanced));
        var view = engine.View();
        var counts = view.Seats.Select(seat => seat.Territories).Order().ToArray();
        var expected = size switch
        {
            3 => new[] { 9, 9, 9 },
            4 => new[] { 6, 7, 7, 7 },
            _ => new[] { 4, 4, 4, 5, 5, 5 }
        };
        if (!counts.SequenceEqual(expected))
        {
            var detail = view.Territories.Select(t => $"{t.Id}:{view.Map.Territories[t.Id].Name[..2]}=o{t.Owner}{(view.Map.Territories[t.Id].Depot ? "D" : "")}");
            var adj = view.Territories.Select(t => $"{t.Id}:[{string.Join(",", view.Map.Territories[t.Id].Neighbors)}]");
            throw new InvalidOperationException($"lotes size={size}: [{string.Join(",", counts)}] esperado [{string.Join(",", expected)}]\n{string.Join(" ", detail)}\n{string.Join(" ", adj)}");
        }
        if (view.Territories.Any(territory => !territory.Supplied))
        {
            var bad = view.Territories.Where(territory => !territory.Supplied)
                .Select(territory => $"{territory.Id}:{view.Map.Territories[territory.Id].Name}/d{view.Map.Territories[territory.Id].Depot}/o{territory.Owner}");
            var depots = view.Territories.Where(territory => territory.Owner != -1)
                .GroupBy(territory => territory.Owner)
                .Select(g => $"seat{g.Key}:depots={g.Count(t => view.Map.Territories[t.Id].Depot)} n={g.Count()}");
            throw new InvalidOperationException($"sem abastecimento size={size}: {string.Join(" ", bad)} | {string.Join(" ", depots)}");
        }
        foreach (var seat in view.Seats)
        {
            var own = view.Territories.Where(territory => territory.Owner == seat.Id).Select(territory => territory.Id).ToHashSet();
            Check(Reach(view.Map, own.First(), own.Contains).SetEquals(own), "quinhão inicial contíguo");
            Check(view.Territories.Any(territory => territory.Owner == seat.Id && view.Map.Territories[territory.Id].Depot),
                "polo logístico inicial");
        }
        var repeat = new GameEngine(new(
            Enumerable.Range(1, size).Select(id => new SeatOptions($"Bot {id}", true)).ToArray(),
            91, Deal: TerritoryDeal.Balanced)).View();
        Check(view.Territories.SequenceEqual(repeat.Territories), "distribuição equilibrada repetível");
    }

    var endless = new GameEngine(new(
        Enumerable.Range(1, 3).Select(id => new SeatOptions($"Bot {id}", true)).ToArray(), 5, MaxRounds: 0));
    Check(endless.View().MaxRounds == 0, "rodadas sem limite");

    var shortGame = new GameEngine(new(
        Enumerable.Range(1, 3).Select(id => new SeatOptions($"Bot {id}", true)).ToArray(), 5, MaxRounds: 4));
    var steps = 0;
    while (!shortGame.IsFinished)
    {
        var game = shortGame.View();
        var owned = game.Territories.First(territory => territory.Owner == game.ActiveSeat).Id;
        Check(shortGame.Apply(game.ActiveSeat, new(CommandKind.Reinforce, Target: owned, Amount: game.Reinforcements)).Accepted, "reforço");
        Check(shortGame.Apply(game.ActiveSeat, new(CommandKind.EndTurn)).Accepted, "passagem");
        Check(++steps <= 40, "limite de passadas");
    }
    var end = shortGame.View();
    if (end is not { Round: 4, Outcome.Reason: FinishReason.Draw })
        throw new InvalidOperationException($"fim inesperado: round={end.Round} outcome={end.Outcome?.Reason} winner={end.Outcome?.Winner} steps={steps}");
}

static void VerifyTurnLocks()
{
    var engine = Create(3, 11);
    var game = engine.View();
    var active = game.ActiveSeat;
    var home = game.Territories.Select(territory => territory.Id).First(id =>
        game.Territories[id].Owner == active
        && game.Map.Territories[id].Neighbors.Any(n => game.Territories[n].Owner == active)
        && game.Map.Territories[id].Neighbors.Any(n => game.Territories[n].Owner != active));
    Check(engine.Apply(active, new(CommandKind.Reinforce, Target: home, Amount: game.Reinforcements)).Accepted,
        "reforço inicial");
    game = engine.View();
    var enemy = game.Map.Territories[home].Neighbors.First(n => game.Territories[n].Owner != active);
    Check(engine.Apply(active, new(CommandKind.Attack, home, enemy, 1)).Accepted, "ataque válido");
    var ally = game.Map.Territories[home].Neighbors.First(n => game.Territories[n].Owner == active);
    Check(!engine.Apply(active, new(CommandKind.Move, home, ally, 1)).Accepted,
        "origem que atacou não pode mover");

    game = engine.View();
    var pivots = game.Territories.Where(territory => territory.Id != home
        && territory.Owner == active
        && game.Map.Territories[territory.Id].Neighbors.Any(n => game.Territories[n].Owner != active)
        && game.Map.Territories[territory.Id].Neighbors.Any(n => n != home
            && game.Territories[n].Owner == active && game.Territories[n].Troops >= 2)).ToArray();
    Check(pivots.Length > 0, "território pivô para testar movimento");
    var pivotId = pivots[0].Id;
    var source = game.Map.Territories[pivotId].Neighbors.First(n => n != home
        && game.Territories[n].Owner == active && game.Territories[n].Troops >= 2);
    Check(engine.Apply(active, new(CommandKind.Move, source, pivotId, 1)).Accepted, "movimento válido");
    var target = game.Map.Territories[pivotId].Neighbors.First(n => game.Territories[n].Owner != active);
    Check(!engine.Apply(active, new(CommandKind.Attack, pivotId, target, 1)).Accepted,
        "destino de movimento não pode atacar");
}

static int Simulate(int count)
{
    var attacks = 0;
    var conquests = 0;
    var objectiveWins = 0;
    for (var seed = 0; seed < count; seed++)
    {
        var engine = Create(seed % 4 + 3, seed);
        var steps = 0;
        while (!engine.IsFinished)
        {
            var before = engine.View(engine.ActiveSeat);
            var command = BotStrategy.Choose(before);
            var result = engine.Apply(before.ActiveSeat, command);
            Check(result.Accepted, $"jogada do bot na semente {seed}: {result.Error}");
            var after = engine.View();
            Check(after.Territories.All(territory => territory.Troops > 0), "guarnição positiva");
            Check(after.Round is >= 1 and <= 12 && after.Round >= before.Round, "progressão da rodada");
            var delta = after.Territories.Sum(territory => territory.Troops)
                - before.Territories.Sum(territory => territory.Troops);
            var battle = command.Kind == CommandKind.Attack
                ? after.Events.Last(entry => entry.Battle is not null).Battle!
                : null;
            Check(delta == (command.Kind == CommandKind.Reinforce ? command.Amount
                : battle is not null ? -(battle.AttackerLosses + battle.DefenderLosses) : 0),
                "variação prevista de tropas");
            if (battle is not null)
            {
                attacks++;
                var targetBefore = before.Territories[command.Target];
                var originAfter = after.Territories[command.Origin];
                var targetAfter = after.Territories[command.Target];
                Check(battle.Attacker == before.ActiveSeat && battle.Defender == targetBefore.Owner
                    && battle.AttackerDice.Length == command.Amount
                    && battle.DefenderDice.Length == Math.Min(2, targetBefore.Troops)
                    && battle.AttackerDice.All(die => die is >= 1 and <= 6)
                    && battle.DefenderDice.All(die => die is >= 1 and <= 6)
                    && battle.AttackerDice.SequenceEqual(battle.AttackerDice.OrderByDescending(die => die))
                    && battle.DefenderDice.SequenceEqual(battle.DefenderDice.OrderByDescending(die => die)),
                    "dados do combate");
                Check(battle.AttackerLosses >= 0 && battle.AttackerLosses <= battle.AttackerDice.Length
                    && battle.DefenderLosses >= 0 && battle.DefenderLosses <= battle.DefenderDice.Length
                    && battle.DefenderLosses <= targetBefore.Troops
                    && battle.Conquered == (battle.DefenderLosses == targetBefore.Troops),
                    "baixas dentro dos limites");
                if (battle.Conquered)
                {
                    conquests++;
                    Check(targetAfter.Owner == before.ActiveSeat && targetAfter.Troops == command.Amount
                        && originAfter.Troops == before.Territories[command.Origin].Troops - command.Amount,
                        "conquista com tropas comprometidas");
                }
                else
                {
                    Check(targetAfter.Owner == targetBefore.Owner
                        && targetAfter.Troops == targetBefore.Troops - battle.DefenderLosses
                        && originAfter.Troops == before.Territories[command.Origin].Troops - battle.AttackerLosses,
                        "baixas aplicadas nos dois lados");
                }
                Check(after.AttackedOrigins.Contains(command.Origin), "origem travada para mover");
                foreach (var seat in after.Seats)
                {
                    var depots = after.Territories.Where(territory => territory.Owner == seat.Id
                        && after.Map.Territories[territory.Id].Depot);
                    var reachable = depots.SelectMany(depot =>
                        Reach(after.Map, depot.Id, id => after.Territories[id].Owner == seat.Id)).ToHashSet();
                    Check(after.Territories.Where(territory => territory.Owner == seat.Id && territory.Supplied)
                        .Select(territory => territory.Id).ToHashSet().SetEquals(reachable), "abastecimento após combate");
                }
            }
            Check(++steps <= 400, $"partida sem conclusão na semente {seed}");
        }
        if (engine.View().Outcome is { Reason: FinishReason.Objective, Winner: int winner, RevealedObjective: { } mission })
        {
            objectiveWins++;
            Check(Objectives.IsComplete(mission.Kind, engine.View(), winner), "revelação confirma a missão");
        }
    }

    Check(attacks > 0 && conquests > 0 && objectiveWins > 0, "cobertura do ciclo de jogo");
    Console.WriteLine($"{attacks} ataques, {conquests} conquistas e {objectiveWins} vitórias por missão.");
    return count;
}

static GameEngine Create(int seats, int seed, TerritoryDeal deal = TerritoryDeal.Balanced) => new(new(
    Enumerable.Range(1, seats).Select(id => new SeatOptions($"Bot {id}", true)).ToArray(), seed, Deal: deal));

static HashSet<int> Reach(MapDefinition map, int start, Func<int, bool> allowed)
{
    var known = new HashSet<int> { start };
    var pending = new Queue<int>();
    pending.Enqueue(start);
    while (pending.TryDequeue(out var id))
        foreach (var neighbor in map.Territories[id].Neighbors)
            if (allowed(neighbor) && known.Add(neighbor))
                pending.Enqueue(neighbor);
    return known;
}

static void Check(bool success, string description)
{
    if (!success) throw new InvalidOperationException($"Falha: {description}.");
}
