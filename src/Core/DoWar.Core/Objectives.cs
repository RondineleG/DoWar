using DoWar.Game.Contracts;

namespace DoWar.Core;

public static class Objectives
{
    public static IReadOnlyList<ObjectiveView> Catalog { get; } = Array.AsReadOnly<ObjectiveView>(
    [
        new(ObjectiveKind.ConnectedExpansion, "Expansão conectada",
            "Controle 12 territórios, com pelo menos 9 deles abastecidos."),
        new(ObjectiveKind.RegionalControl, "Domínio regional",
            "Controle uma região inteira e mantenha 4 territórios abastecidos fora dela."),
        new(ObjectiveKind.DepotNetwork, "Rede de depósitos",
            "Controle 5 depósitos ligados pela mesma rede de territórios próprios."),
        new(ObjectiveKind.DistributedPresence, "Presença distribuída",
            "Controle 4 depósitos e mantenha 3 territórios abastecidos em cada uma de três regiões.")
    ]);

    public static bool IsComplete(ObjectiveKind objective, GameSnapshot game, int owner)
    {
        var owned = game.Territories.Where(territory => territory.Owner == owner).ToArray();
        var supplied = owned.Where(territory => territory.Supplied).ToArray();
        var depots = owned.Where(territory => game.Map.Territories[territory.Id].Depot).ToArray();
        return objective switch
        {
            ObjectiveKind.ConnectedExpansion => owned.Length >= 12 && supplied.Length >= 9,
            ObjectiveKind.RegionalControl => game.Map.Regions.Any(region =>
                game.Map.Territories.Where(territory => territory.Region == region.Id)
                    .All(territory => game.Territories[territory.Id].Owner == owner)
                && supplied.Count(territory => game.Map.Territories[territory.Id].Region != region.Id) >= 4),
            ObjectiveKind.DepotNetwork => depots.Length >= 5 && HasConnectedDepots(game, owner, depots),
            ObjectiveKind.DistributedPresence => depots.Length >= 4 && supplied
                .GroupBy(territory => game.Map.Territories[territory.Id].Region).Count(group => group.Count() >= 3) >= 3,
            _ => false
        };
    }

    private static bool HasConnectedDepots(GameSnapshot game, int owner, TerritoryView[] depots)
    {
        var reached = new HashSet<int>();
        foreach (var depot in depots)
        {
            if (!reached.Add(depot.Id)) continue;
            var pending = new Queue<int>();
            var count = 0;
            pending.Enqueue(depot.Id);

            while (pending.TryDequeue(out var id))
            {
                var definition = game.Map.Territories[id];
                if (definition.Depot && ++count >= 5) return true;
                foreach (var neighbor in definition.Neighbors)
                    if (game.Territories[neighbor].Owner == owner && reached.Add(neighbor))
                        pending.Enqueue(neighbor);
            }
        }
        return false;
    }
}
