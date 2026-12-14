namespace DoWar.Game.Contracts;

public record RoomMember(int Id, string Name, bool IsBot);
public record RoomSnapshot(string Code, int Capacity, int ViewerSeat, bool IsHost, long Version,
    IReadOnlyList<RoomMember> Members, GameSnapshot? Game, DateTimeOffset? Deadline, bool ViewerReplaced,
    DateTimeOffset? LobbyDeadline = null);
public record RoomReply(RoomSnapshot? Room, string? Error = null, string? Token = null, bool Unchanged = false);
public record CreateRoomRequest(string Name, int Capacity);
public record JoinRoomRequest(string Name);
public record RoomCommand(Guid Id, long ExpectedVersion, GameCommand Command);
public record RoomCredentials(string Code, string Token);

public interface IRoomSession
{
    event Action? Changed;
    RoomSnapshot? Snapshot { get; }
    string? Error { get; }
    bool Reconnecting { get; }
    Task<bool> RestoreAsync();
    Task<bool> CreateAsync(string name, int capacity);
    Task<bool> JoinAsync(string name, string code);
    Task StartAsync();
    Task<CommandResult> SendAsync(GameCommand command);
    Task LeaveAsync();
}
