using Microsoft.AspNetCore.SignalR;

namespace DoWar.Api;

public sealed class RoomHub(RoomStore rooms) : Hub
{
    public Task Watch(string code, string token)
    {
        if (rooms.Get(code, token).Status != 200) throw new HubException("Vaga inválida.");
        return Groups.AddToGroupAsync(Context.ConnectionId, Group(code));
    }

    internal static Task Publish(IHubContext<RoomHub> hub, string code) =>
        hub.Clients.Group(Group(code)).SendAsync("RoomChanged");

    private static string Group(string code) => $"room:{code.ToUpperInvariant()}";
}

public sealed class RoomClock(RoomStore rooms, IHubContext<RoomHub> hub, ILogger<RoomClock> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var clock = new PeriodicTimer(TimeSpan.FromMilliseconds(750));
        while (await clock.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                foreach (var code in rooms.Tick())
                    await RoomHub.Publish(hub, code);
            }
            catch (IOException error)
            {
                logger.LogError(error, "Não foi possível persistir o próximo estado da sala.");
            }
        }
    }
}
