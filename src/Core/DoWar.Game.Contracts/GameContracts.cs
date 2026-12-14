namespace DoWar.Game.Contracts;

public enum TurnPhase { Reinforcements, Operations, Finished }
public enum CommandKind { Reinforce, Attack, Move, EndTurn }
public enum EventKind { TurnStarted, Reinforced, Moved, Attacked, Conquered, Eliminated, Finished }
public enum FinishReason { Objective, LastPlayer, Draw }
public enum GameScenario { Orla, Brazil }
public enum ObjectiveKind { ConnectedExpansion, RegionalControl, DepotNetwork, DistributedPresence }
public enum TerritoryDeal { Random, Balanced }

public record MapPoint(double X, double Y);
public record MapPolygon(MapPoint[] Boundary, MapPoint[][]? Holes = null);
public record CityDefinition(string Name, int Population, MapPoint Location, bool LogisticsHub);
public record TerritoryDefinition(int Id, string Name, int Region, bool Depot, int[] Neighbors,
    MapPoint Center, MapPoint[] Outline, string? Code = null, MapPolygon[]? Geometry = null,
    CityDefinition[]? Cities = null, MapPoint? Marker = null);
public record RegionDefinition(int Id, string Name, MapPoint Label);
public record MapDefinition(string Name, int Width, int Height, RegionDefinition[] Regions,
    TerritoryDefinition[] Territories, GameScenario Scenario = GameScenario.Orla, int? PopulationYear = null);

public record SeatOptions(string Name, bool IsBot);
public record GameOptions(IReadOnlyList<SeatOptions> Seats, int Seed, GameScenario Scenario = GameScenario.Brazil,
    int MaxRounds = 12, TerritoryDeal Deal = TerritoryDeal.Balanced);
public record GameCommand(CommandKind Kind, int Origin = 0, int Target = 0, int Amount = 0);
public record CommandResult(bool Accepted, string? Error = null);
public record TerritoryView(int Id, int Owner, int Troops, bool Supplied);
public record SeatView(int Id, string Name, bool IsBot, int Territories, int Troops, bool Eliminated);
public record ObjectiveView(ObjectiveKind Kind, string Name, string Description);
public record BattleView(int Attacker, int Defender, int Territory, int[] AttackerDice, int[] DefenderDice,
    int AttackerLosses, int DefenderLosses, bool Conquered);
public record GameEvent(long Id, EventKind Kind, int Round, string Message, BattleView? Battle = null);
public record MatchOutcome(FinishReason Reason, int? Winner, ObjectiveView? RevealedObjective);

public record GameSnapshot(
    MapDefinition Map,
    IReadOnlyList<TerritoryView> Territories,
    IReadOnlyList<SeatView> Seats,
    int ActiveSeat,
    int Round,
    int MaxRounds,
    TurnPhase Phase,
    int Reinforcements,
    int ActionsLeft,
    IReadOnlyList<int> AttackedOrigins,
    IReadOnlyList<int> MovedTargets,
    bool AwaitingHandoff,
    ObjectiveView? Objective,
    IReadOnlyList<GameEvent> Events,
    MatchOutcome? Outcome);

public interface IGameSession
{
    GameSnapshot? Snapshot { get; }
    void Start(GameOptions options);
    void AcknowledgeHandoff();
    CommandResult Send(GameCommand command);
    bool AdvanceBot();
}
