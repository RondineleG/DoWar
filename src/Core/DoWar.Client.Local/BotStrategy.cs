using DoWar.Game.Contracts;

namespace DoWar.Client.Local;

public static class BotStrategy
{
    public static GameCommand Choose(GameSnapshot game)
    {
        var seat = game.ActiveSeat;
        var map = game.Map.Territories;
        var owned = game.Territories.Where(territory => territory.Owner == seat).ToArray();

        if (game.Phase == TurnPhase.Reinforcements)
        {
            var target = owned.MaxBy(territory => BorderScore(game, territory))!;
            return new(CommandKind.Reinforce, Target: target.Id, Amount: game.Reinforcements);
        }
        if (game.Phase != TurnPhase.Operations || game.ActionsLeft == 0)
            return new(CommandKind.EndTurn);

        GameCommand? bestAttack = null;
        var bestScore = double.NegativeInfinity;
        foreach (var origin in owned.Where(territory => territory.Troops > 1
            && !game.MovedTargets.Contains(territory.Id)))
        {
            var committed = Math.Min(3, origin.Troops - 1);
            foreach (var targetId in map[origin.Id].Neighbors)
            {
                var target = game.Territories[targetId];
                if (target.Owner == seat) continue;
                var targetDefinition = map[target.Id];
                var interest = targetDefinition.Depot ? 3 : 0;
                if (game.Objective?.Kind == ObjectiveKind.DepotNetwork && targetDefinition.Depot)
                    interest += 2;
                if (game.Objective?.Kind is ObjectiveKind.RegionalControl or ObjectiveKind.DistributedPresence)
                    interest += owned.Count(territory => map[territory.Id].Region == targetDefinition.Region) / 2;

                var score = 2 * (committed - Math.Min(2, target.Troops))
                    + interest + (target.Troops <= 2 ? 5 : 0) + Math.Min(4, origin.Troops) * .25;
                if (score <= bestScore) continue;

                bestScore = score;
                bestAttack = new(CommandKind.Attack, origin.Id, target.Id, committed);
            }
        }
        if (bestAttack is not null && bestScore >= -1)
            return bestAttack;

        foreach (var origin in owned.Where(territory => territory.Troops >= 3
            && !game.AttackedOrigins.Contains(territory.Id)))
        {
            if (map[origin.Id].Neighbors.Any(id => game.Territories[id].Owner != seat)) continue;
            foreach (var neighbor in map[origin.Id].Neighbors)
                if (map[neighbor].Neighbors.Any(id => game.Territories[id].Owner != seat))
                    return new(CommandKind.Move, origin.Id, neighbor, origin.Troops - 1);
        }

        return new(CommandKind.EndTurn);
    }

    private static int BorderScore(GameSnapshot game, TerritoryView territory)
    {
        var definition = game.Map.Territories[territory.Id];
        var enemies = definition.Neighbors.Select(id => game.Territories[id])
            .Where(neighbor => neighbor.Owner != territory.Owner).ToArray();
        if (enemies.Length == 0) return territory.Troops;
        return 20 + enemies.Length + (definition.Depot ? 2 : 0)
            + (territory.Supplied ? 2 : 0) + Math.Min(4, territory.Troops)
            + (enemies.Any(enemy => enemy.Troops == 1) ? 5 : 0);
    }
}
