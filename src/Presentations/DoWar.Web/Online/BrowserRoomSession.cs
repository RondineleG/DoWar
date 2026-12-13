using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DoWar.Game.Contracts;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.JSInterop;

namespace DoWar.Web.Online;

public sealed class BrowserRoomSession(HttpClient http, NavigationManager navigation, IJSRuntime js)
    : IRoomSession, IAsyncDisposable
{
    private RoomCredentials? credentials;
    private HubConnection? hub;
    private CancellationTokenSource? connectionLife;
    public event Action? Changed;
    public RoomSnapshot? Snapshot { get; private set; }
    public string? Error { get; private set; }
    public bool Reconnecting { get; private set; }

    public async Task<bool> RestoreAsync()
    {
        var saved = await js.InvokeAsync<RoomCredentials?>("doWar.loadRoom");
        if (saved is null) return false;

        credentials = saved;
        var reply = await Request(HttpMethod.Get, $"api/rooms/{saved.Code}", null, saved);
        if (reply.Room is null)
        {
            credentials = null;
            return false;
        }

        Snapshot = reply.Room;
        Error = null;
        StartConnection(saved);
        return true;
    }

    public Task<bool> CreateAsync(string name, int capacity) => EnterAsync("api/rooms/",
        JsonContent.Create(new CreateRoomRequest(name, capacity), RoomJsonContext.Default.CreateRoomRequest));

    public Task<bool> JoinAsync(string name, string code) => EnterAsync($"api/rooms/{Uri.EscapeDataString(code.Trim().ToUpperInvariant())}/join",
        JsonContent.Create(new JoinRoomRequest(name), RoomJsonContext.Default.JoinRoomRequest));

    public async Task StartAsync()
    {
        if (credentials is not { } account) return;
        var reply = await Request(HttpMethod.Post, $"api/rooms/{account.Code}/start", null, account);
        ApplyReply(reply, account);
    }

    public async Task<CommandResult> SendAsync(GameCommand command)
    {
        if (credentials is not { } account || Snapshot is not { } snapshot) return new(false, "A sala não está conectada.");
        var content = new RoomCommand(Guid.NewGuid(), snapshot.Version, command);
        RoomReply reply;
        try
        {
            reply = await SendCommand(content, account);
        }
        catch (HttpRequestException)
        {
            reply = await Request(HttpMethod.Post, $"api/rooms/{account.Code}/commands",
                JsonContent.Create(content, RoomJsonContext.Default.RoomCommand), account);
        }
        ApplyReply(reply, account);
        return new(reply.Error is null && reply.Room is not null, reply.Error);
    }

    public async Task LeaveAsync()
    {
        await CloseConnection();
        credentials = null;
        Snapshot = null;
        Error = null;
        Reconnecting = false;
        await js.InvokeVoidAsync("doWar.saveRoom", (object?)null);
        Changed?.Invoke();
    }

    private async Task<bool> EnterAsync(string path, HttpContent content)
    {
        using (content)
        {
            var reply = await Request(HttpMethod.Post, path, content, null);
            if (reply.Room is not { } room || reply.Token is not { } token)
            {
                Error = reply.Error ?? "Não foi possível abrir a sala.";
                return false;
            }

            await CloseConnection();
            var account = new RoomCredentials(room.Code, token);
            credentials = account;
            Snapshot = room;
            Error = null;
            await js.InvokeVoidAsync("doWar.saveRoom", account);
            StartConnection(account);
            Changed?.Invoke();
            return true;
        }
    }

    private void StartConnection(RoomCredentials account)
    {
        connectionLife = new CancellationTokenSource();
        var token = connectionLife.Token;
        var connection = new HubConnectionBuilder().WithUrl(navigation.ToAbsoluteUri("room-updates"))
            .WithAutomaticReconnect().Build();
        hub = connection;
        connection.On("RoomChanged", () => Refresh(account, token));
        connection.Reconnected += async _ =>
        {
            await Watch(connection, account, token);
            await Refresh(account, token);
        };
        _ = LiveUpdates(connection, account, token);
    }

    private async Task LiveUpdates(HubConnection connection, RoomCredentials account, CancellationToken token)
    {
        using var heartbeat = new PeriodicTimer(TimeSpan.FromSeconds(4));
        try
        {
            do
            {
                if (connection.State == HubConnectionState.Disconnected) await Watch(connection, account, token);
                await Refresh(account, token);
            } while (await heartbeat.WaitForNextTickAsync(token));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private static async Task Watch(HubConnection connection, RoomCredentials account, CancellationToken token)
    {
        try
        {
            if (connection.State == HubConnectionState.Disconnected) await connection.StartAsync(token);
            await connection.InvokeAsync("Watch", account.Code, account.Token, token);
        }
        catch (Exception failure) when (failure is HttpRequestException or HubException or InvalidOperationException)
        {
            // The heartbeat continues to synchronize revisions if the live connection cannot be established.
        }
    }

    private async Task Refresh(RoomCredentials account, CancellationToken token)
    {
        var path = $"api/rooms/{account.Code}";
        if (Snapshot is { } snapshot) path += $"?revision={snapshot.Version}";
        var reply = await Request(HttpMethod.Get, path, null, account, token);
        if (credentials != account || token.IsCancellationRequested) return;
        var reconnecting = reply.Room is null && !reply.Unchanged;
        var notify = Reconnecting != reconnecting;
        Reconnecting = reconnecting;
        if (reply.Room is { } room && (Snapshot is null || room.Version > Snapshot.Version))
        {
            Snapshot = room;
            notify = true;
        }
        if (notify || Snapshot?.Deadline is not null) Changed?.Invoke();
    }

    private void ApplyReply(RoomReply reply, RoomCredentials account)
    {
        if (credentials != account) return;
        if (reply.Room is { } room && (Snapshot is null || room.Version >= Snapshot.Version)) Snapshot = room;
        Error = reply.Error;
        Changed?.Invoke();
    }

    private async Task<RoomReply> SendCommand(RoomCommand command, RoomCredentials account)
    {
        return await Request(HttpMethod.Post, $"api/rooms/{account.Code}/commands",
            JsonContent.Create(command, RoomJsonContext.Default.RoomCommand), account, propagateTransportError: true);
    }

    private async Task<RoomReply> Request(HttpMethod method, string path, HttpContent? content, RoomCredentials? account,
        CancellationToken token = default, bool propagateTransportError = false)
    {
        using var request = new HttpRequestMessage(method, path) { Content = content };
        if (account is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", account.Token);
        try
        {
            using var response = await http.SendAsync(request, token);
            if (response.StatusCode == HttpStatusCode.NoContent) return new(null, Unchanged: true);
            if (response.StatusCode == HttpStatusCode.TooManyRequests) return new(null, "Espere um pouco antes de tentar novamente.");
            if (response.Content.Headers.ContentType?.MediaType != "application/json")
                return new(null, "O servidor de salas está indisponível.");
            return await response.Content.ReadFromJsonAsync(RoomJsonContext.Default.RoomReply, token)
                ?? new(null, "O servidor devolveu uma resposta vazia.");
        }
        catch (HttpRequestException) when (!propagateTransportError)
        {
            return new(null, "Não foi possível conectar ao servidor de salas.");
        }
        catch (JsonException)
        {
            return new(null, "O servidor devolveu uma resposta inválida.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            return new(null, "O servidor demorou para responder. Confira o estado da sala.");
        }
    }

    private async Task CloseConnection()
    {
        connectionLife?.Cancel();
        connectionLife?.Dispose();
        connectionLife = null;
        if (hub is not null) await hub.DisposeAsync();
        hub = null;
    }

    public async ValueTask DisposeAsync() => await CloseConnection();
}
