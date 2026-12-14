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
    private readonly int maxRounds;
    private readonly TerritoryDeal deal;
    private readonly Position[] positions;
    private readonly bool[] supplied;
    private readonly HashSet<int> remainingInRound;
    private readonly HashSet<int> attackedOrigins = [];
    private readonly HashSet<int> movedTargets = [];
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
        if (options.Seats.Count is < 2 or > 6 || options.Seats.Any(seat =>
            string.IsNullOrWhiteSpace(seat.Name) || seat.Name.Trim().Length > 20))
            throw new ArgumentException("Escolha de dois a seis participantes com nomes de até 20 caracteres.");

        map = GameMaps.Get(options.Scenario);
        seats = options.Seats.Select(seat => seat with { Name = seat.Name.Trim() }).ToArray();
        random = new Random(options.Seed);
        maxRounds = options.MaxRounds < 0 ? MaxRounds : options.MaxRounds;
        deal = options.Deal;
        order = Enumerable.Range(0, seats.Length).ToArray();
        random.Shuffle(order);
        remainingInRound = [.. order];
        var catalog = Objectives.CatalogFor(map.Scenario);
        objectives = seats.Select((_, index) => catalog[index % catalog.Count]).ToArray();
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

        return new(map, territories, seatViews, ActiveSeat, round, maxRounds, phase,
            reinforcements, actionsLeft, attackedOrigins.Order().ToArray(), movedTargets.Order().ToArray(),
            awaitingHandoff, objective, events.TakeLast(36).ToArray(), outcome);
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
            if (attackedOrigins.Contains(command.Origin))
                return Reject("Tropas que atacaram não podem se mover neste turno.");
            positions[command.Origin] = origin with { Troops = origin.Troops - command.Amount };
            positions[command.Target] = target with { Troops = target.Troops + command.Amount };
            movedTargets.Add(command.Target);
            actionsLeft--;
            Log(EventKind.Moved, $"{seats[seat].Name} moveu {Troops(command.Amount)} para {map.Territories[command.Target].Name}.");
            return new(true);
        }

        if (command.Kind == CommandKind.Attack && target.Owner != seat && command.Amount <= 3)
        {
            if (movedTargets.Contains(command.Origin))
                return Reject("Tropas recém-movidas não podem atacar neste turno.");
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
        var attackerDice = Roll(command.Amount);
        var defenderDice = Roll(Math.Min(2, target.Troops));
        var pairs = Math.Min(attackerDice.Length, defenderDice.Length);
        var attackerLosses = 0;
        var defenderLosses = 0;
        for (var i = 0; i < pairs; i++)
        {
            if (attackerDice[i] > defenderDice[i]) defenderLosses++;
            else attackerLosses++;
        }

        var territory = map.Territories[command.Target].Name;
        var conquered = defenderLosses == target.Troops;
        var battle = new BattleView(origin.Owner, target.Owner, command.Target, attackerDice, defenderDice,
            attackerLosses, defenderLosses, conquered);
        Log(EventKind.Attacked, $"{seats[origin.Owner].Name} atacou {seats[target.Owner].Name} em {territory}.", battle);
        attackedOrigins.Add(command.Origin);

        if (!conquered)
        {
            positions[command.Origin] = origin with { Troops = origin.Troops - attackerLosses };
            positions[command.Target] = target with { Troops = target.Troops - defenderLosses };
            return;
        }

        positions[command.Origin] = origin with { Troops = origin.Troops - command.Amount };
        positions[command.Target] = new(origin.Owner, command.Amount);
        RefreshSupply();
        Log(EventKind.Conquered, $"{seats[origin.Owner].Name} conquistou {territory} de {seats[target.Owner].Name}.");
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
            if (maxRounds > 0 && round == maxRounds)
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
        attackedOrigins.Clear();
        movedTargets.Clear();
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
        if (deal == TerritoryDeal.Balanced)
        {
            DealBalancedTerritories();
            return;
        }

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

    private void DealBalancedTerritories()
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            Array.Clear(positions);
            if (TryDealBalanced()) return;
        }
    }

    private bool TryDealBalanced()
    {
        var pool = map.Territories.Where(territory => territory.Depot).Select(territory => territory.Id).ToArray();
        if (pool.Length < seats.Length)
            pool = map.Territories.Select(territory => territory.Id).ToArray();
        var seeds = FarthestTerritories(pool, seats.Length);
        var dealOrder = order.ToArray();

        var owner = Enumerable.Repeat(-1, positions.Length).ToArray();
        var counts = new int[seats.Length];
        var quotas = new int[seats.Length];
        var quota = positions.Length / seats.Length;
        var extra = positions.Length % seats.Length;
        for (var i = 0; i < dealOrder.Length; i++)
            quotas[dealOrder[i]] = quota + (i < extra ? 1 : 0);

        var frontiers = Enumerable.Range(0, seats.Length).Select(_ => new List<int>()).ToArray();
        for (var i = 0; i < seeds.Length; i++)
        {
            var seat = dealOrder[i];
            owner[seeds[i]] = seat;
            positions[seeds[i]] = new(seat, 2);
            counts[seat]++;
            foreach (var neighbor in map.Territories[seeds[i]].Neighbors)
                if (owner[neighbor] < 0) frontiers[seat].Add(neighbor);
        }

        var remaining = positions.Length - seeds.Length;
        while (remaining > 0)
        {
            var progressed = false;
            foreach (var seat in dealOrder)
            {
                if (remaining == 0 || counts[seat] >= quotas[seat]) continue;
                var id = TakeFrontier(frontiers[seat], owner);
                if (id < 0) continue;
                owner[id] = seat;
                positions[id] = new(seat, 2);
                counts[seat]++;
                remaining--;
                progressed = true;
                foreach (var neighbor in map.Territories[id].Neighbors)
                    if (owner[neighbor] < 0) frontiers[seat].Add(neighbor);
            }
            if (!progressed) break;
        }

        while (remaining > 0)
        {
            var id = Enumerable.Range(0, owner.Length)
                .Where(candidate => owner[candidate] < 0
                    && map.Territories[candidate].Neighbors.Any(neighbor => owner[neighbor] >= 0))
                .OrderByDescending(candidate => map.Territories[candidate].Neighbors.Count(neighbor => owner[neighbor] >= 0))
                .ThenBy(_ => random.Next())
                .First();
            var seat = map.Territories[id].Neighbors
                .Where(neighbor => owner[neighbor] >= 0)
                .Select(neighbor => owner[neighbor])
                .GroupBy(candidate => candidate)
                .OrderBy(group => counts[group.Key])
                .ThenBy(_ => random.Next())
                .First().Key;
            owner[id] = seat;
            positions[id] = new(seat, 2);
            counts[seat]++;
            remaining--;
        }

        for (var guard = 0; guard < positions.Length * 4; guard++)
        {
            var minCount = counts.Min();
            var maxCount = counts.Max();
            if (maxCount - minCount <= 1) break;
            var moved = false;
            foreach (var id in Enumerable.Range(0, owner.Length).OrderBy(_ => random.Next()))
            {
                if (map.Territories[id].Depot && !Enumerable.Range(0, owner.Length).Any(other =>
                    other != id && owner[other] == owner[id] && map.Territories[other].Depot)) continue;
                var source = owner[id];
                if (counts[source] != maxCount) continue;
                var targets = map.Territories[id].Neighbors
                    .Select(neighbor => owner[neighbor])
                    .Where(candidate => candidate >= 0 && candidate != source)
                    .Distinct()
                    .Where(candidate => counts[candidate] < counts[source])
                    .OrderBy(candidate => counts[candidate])
                    .ToArray();
                if (targets.Length == 0 || !StaysConnected(owner, source, id)) continue;
                var destination = targets[0];
                owner[id] = destination;
                positions[id] = new(destination, 2);
                counts[source]--;
                counts[destination]++;
                moved = true;
                break;
            }
            if (!moved) break;
        }

        var finalCounts = new int[seats.Length];
        foreach (var id in owner) finalCounts[id]++;
        if (!finalCounts.Order().SequenceEqual(quotas.Order())) return false;
        for (var seat = 0; seat < seats.Length; seat++)
        {
            var own = Enumerable.Range(0, owner.Length).Where(id => owner[id] == seat).ToArray();
            if (!own.Any(id => map.Territories[id].Depot)) return false;
            var seen = new HashSet<int> { own[0] };
            var queue = new Queue<int>([own[0]]);
            while (queue.TryDequeue(out var id))
                foreach (var neighbor in map.Territories[id].Neighbors)
                    if (owner[neighbor] == seat && seen.Add(neighbor))
                        queue.Enqueue(neighbor);
            if (seen.Count != own.Length) return false;
        }

        RefreshSupply();
        var snapshot = View();
        for (var seat = 0; seat < seats.Length; seat++)
            if (Objectives.IsComplete(objectives[seat].Kind, snapshot, seat)) return false;
        return true;
    }

    private bool StaysConnected(int[] owner, int source, int removed)
    {
        var remaining = Enumerable.Range(0, owner.Length)
            .Where(id => owner[id] == source && id != removed).ToArray();
        if (remaining.Length <= 1) return true;
        var seen = new HashSet<int> { remaining[0] };
        var queue = new Queue<int>([remaining[0]]);
        while (queue.TryDequeue(out var id))
            foreach (var neighbor in map.Territories[id].Neighbors)
                if (owner[neighbor] == source && neighbor != removed && seen.Add(neighbor))
                    queue.Enqueue(neighbor);
        return seen.Count == remaining.Length;
    }

    private int[] FarthestTerritories(int[] pool, int count)
    {
        var seeds = new List<int> { pool[random.Next(pool.Length)] };
        while (seeds.Count < count)
        {
            var next = pool.Where(id => !seeds.Contains(id))
                .OrderByDescending(id => seeds.Min(other =>
                    DistanceSquared(map.Territories[id].Center, map.Territories[other].Center)))
                .First();
            seeds.Add(next);
        }
        return seeds.ToArray();
    }

    private static int TakeFrontier(List<int> frontier, int[] owner)
    {
        while (frontier.Count > 0)
        {
            var id = frontier[^1];
            frontier.RemoveAt(frontier.Count - 1);
            if (owner[id] < 0) return id;
        }
        return -1;
    }

    private static double DistanceSquared(MapPoint a, MapPoint b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return dx * dx + dy * dy;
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

    private int[] Roll(int count)
    {
        var dice = new int[count];
        for (var i = 0; i < count; i++) dice[i] = random.Next(1, 7);
        Array.Sort(dice);
        Array.Reverse(dice);
        return dice;
    }

    private bool Exists(int id) => id >= 0 && id < positions.Length;
    private void Log(EventKind kind, string message, BattleView? battle = null) =>
        events.Add(new(++nextEvent, kind, round, message, battle));
    private static string Troops(int count) => $"{count} {(count == 1 ? "tropa" : "tropas")}";
    private static CommandResult Reject(string message) => new(false, message);
    private readonly record struct Position(int Owner, int Troops);
}
