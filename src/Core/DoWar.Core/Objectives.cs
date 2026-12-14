using DoWar.Game.Contracts;

namespace DoWar.Core;

public static class Objectives
{
    private static readonly IReadOnlyList<ObjectiveView> OrlaCatalog = Array.AsReadOnly<ObjectiveView>(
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

    private static readonly IReadOnlyList<ObjectiveView> BrazilCatalog = Array.AsReadOnly<ObjectiveView>(
    [
        new(ObjectiveKind.ConnectedExpansion, "Expansão nacional",
            "Controle 14 unidades federativas, com pelo menos 10 abastecidas."),
        new(ObjectiveKind.RegionalControl, "Domínio regional",
            "Controle uma região inteira, pelo menos 11 UFs e 5 UFs abastecidas fora da região dominada."),
        new(ObjectiveKind.DepotNetwork, "Corredor logístico",
            "Controle 6 polos logísticos ligados pela mesma rede de territórios próprios."),
        new(ObjectiveKind.DistributedPresence, "Presença inter-regional",
            "Controle 5 polos e abasteça 3 UFs em cada uma de três regiões.")
    ]);

    public static IReadOnlyList<ObjectiveView> CatalogFor(GameScenario scenario) =>
        scenario == GameScenario.Brazil ? BrazilCatalog : OrlaCatalog;

    public static bool IsComplete(ObjectiveKind objective, GameSnapshot game, int owner)
    {
        var brazil = game.Map.Scenario == GameScenario.Brazil;
        var scale = Math.Min(1.0, 4.0 / Math.Max(1, game.Seats.Count));
        int Need(double value) => (int)Math.Ceiling(value * scale);
        var owned = game.Territories.Where(territory => territory.Owner == owner).ToArray();
        var supplied = owned.Where(territory => territory.Supplied).ToArray();
        var depots = owned.Where(territory => game.Map.Territories[territory.Id].Depot).ToArray();
        return objective switch
        {
            ObjectiveKind.ConnectedExpansion => owned.Length >= Need(brazil ? 14 : 12)
                && supplied.Length >= Need(brazil ? 10 : 9),
            ObjectiveKind.RegionalControl => (!brazil || owned.Length >= Need(11)) && game.Map.Regions.Any(region =>
                game.Map.Territories.Where(territory => territory.Region == region.Id)
                    .All(territory => game.Territories[territory.Id].Owner == owner)
                && supplied.Count(territory => game.Map.Territories[territory.Id].Region != region.Id) >= Need(brazil ? 5 : 4)),
            ObjectiveKind.DepotNetwork => HasConnectedDepots(game, owner, depots, Need(brazil ? 6 : 5)),
            ObjectiveKind.DistributedPresence => depots.Length >= Need(brazil ? 5 : 4) && supplied
                .GroupBy(territory => game.Map.Territories[territory.Id].Region).Count(group => group.Count() >= Need(3)) >= 3,
            _ => false
        };
    }

    private static bool HasConnectedDepots(GameSnapshot game, int owner, TerritoryView[] depots, int required)
    {
        if (depots.Length < required) return false;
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
                if (definition.Depot && ++count >= required) return true;
                foreach (var neighbor in definition.Neighbors)
                    if (game.Territories[neighbor].Owner == owner && reached.Add(neighbor))
                        pending.Enqueue(neighbor);
            }
        }
        return false;
    }
}
