using DoWar.Client.Local;
using DoWar.Core;
using DoWar.Game.Contracts;

VerifyMap();
VerifyValidationAndSeed();
VerifyHandoff();
VerifyNoCombatDraw();
var simulated = Simulate(100);
Console.WriteLine($"Mapa, privacidade, validação, sorteio e empate verificados. {simulated} partidas completas com bots.");

static void VerifyMap()
{
    var map = OrlaMap.Definition;
    Check(map.Territories.Length == 24 && map.Regions.Length == 4, "tamanho do mapa");
    Check(map.Territories.Select(territory => territory.Id).SequenceEqual(Enumerable.Range(0, 24)), "IDs");
    foreach (var territory in map.Territories)
    {
        Check(territory.Outline.Length >= 3, "polígono do território");
        foreach (var neighbor in territory.Neighbors)
            Check(map.Territories[neighbor].Neighbors.Contains(territory.Id), "rota bidirecional");
    }

    Check(Reach(map, 0, _ => true).Count == 24, "conectividade do mapa");
    foreach (var region in map.Regions)
    {
        var land = map.Territories.Where(territory => territory.Region == region.Id).ToArray();
        Check(land.Length == 6 && land.Count(territory => territory.Depot) == 2, "composição da região");
        Check(Reach(map, land[0].Id, id => map.Territories[id].Region == region.Id).Count == 6, "conectividade regional");
    }
}

static void VerifyValidationAndSeed()
{
    foreach (var size in new[] { 3, 4 })
    {
        var engine = Create(size, 33);
        var initial = engine.View(engine.ActiveSeat);
        var duplicate = Create(size, 33).View(engine.ActiveSeat);
        Check(initial.Territories.SequenceEqual(duplicate.Territories) && initial.Objective == duplicate.Objective
            && initial.ActiveSeat == duplicate.ActiveSeat, "sorteio repetível");
        Check(initial.Seats.All(seat => seat.Territories == 24 / size), "lotes iniciais");
        var depotsPerSeat = initial.Territories.Where(territory => initial.Map.Territories[territory.Id].Depot)
            .GroupBy(territory => territory.Owner).Select(group => group.Count()).Order().ToArray();
        Check(depotsPerSeat.SequenceEqual(size == 3 ? new[] { 2, 3, 3 } : new[] { 2, 2, 2, 2 }), "depósitos iniciais");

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

static int Simulate(int count)
{
    var attacks = 0;
    var conquests = 0;
    var objectiveWins = 0;
    for (var seed = 0; seed < count; seed++)
    {
        var engine = Create(seed % 2 + 3, seed);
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
            Check(delta == (command.Kind == CommandKind.Reinforce ? command.Amount : command.Kind == CommandKind.Attack ? -1 : 0),
                "variação prevista de tropas");
            if (command.Kind == CommandKind.Attack)
            {
                attacks++;
                var owned = after.Territories[command.Target];
                if (owned.Owner == before.ActiveSeat)
                {
                    conquests++;
                    Check(owned.Troops == command.Amount, "ocupação com tropas comprometidas");
                }
                var battle = after.Events.Last(entry => entry.Battle is not null).Battle!;
                Check(battle.AttackerRoll is >= 1 and <= 6 && battle.DefenderRoll is >= 1 and <= 6
                    && battle.AttackerWon == (battle.AttackerRoll + battle.AttackerBonus > battle.DefenderRoll + battle.DefenderBonus),
                    "comparação de dados");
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
            Check(++steps <= 240, $"partida sem conclusão na semente {seed}");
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

static GameEngine Create(int seats, int seed) => new(new(
    Enumerable.Range(1, seats).Select(id => new SeatOptions($"Bot {id}", true)).ToArray(), seed));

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
