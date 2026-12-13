using System.Threading.RateLimiting;
using DoWar.Api;
using DoWar.Game.Contracts;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<RoomStore>();
builder.Services.AddSignalR();
builder.Services.AddHostedService<RoomClock>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("lobby-entry", context =>
        RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
});

var app = builder.Build();
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
app.UseRateLimiter();

var rooms = app.MapGroup("/api/rooms").AddEndpointFilter(async (context, next) =>
{
    context.HttpContext.Response.Headers.CacheControl = "no-store";
    return await next(context);
});
rooms.MapPost("/", (CreateRoomRequest request, RoomStore store) => ToResponse(store.Create(request)))
    .RequireRateLimiting("lobby-entry");
rooms.MapPost("/{code}/join", async (string code, JoinRoomRequest request, RoomStore store, IHubContext<RoomHub> hub) =>
{
    var result = store.Join(code, request);
    if (result.Status == 200) await RoomHub.Publish(hub, code);
    return ToResponse(result);
}).RequireRateLimiting("lobby-entry");

rooms.MapGet("/{code}", (string code, long? revision, HttpContext context, RoomStore store) =>
{
    var result = store.Get(code, GetToken(context));
    return revision.HasValue && result.Reply.Room?.Version == revision ? Results.NoContent() : ToResponse(result);
});
rooms.MapPost("/{code}/start", async (string code, HttpContext context, RoomStore store, IHubContext<RoomHub> hub) =>
{
    var result = store.Start(code, GetToken(context));
    if (result.Status == 200) await RoomHub.Publish(hub, code);
    return ToResponse(result);
});
rooms.MapPost("/{code}/commands", async (string code, RoomCommand command, HttpContext context, RoomStore store, IHubContext<RoomHub> hub) =>
{
    var result = store.Apply(code, GetToken(context), command);
    if (result.Status == 200) await RoomHub.Publish(hub, code);
    return ToResponse(result);
});
app.MapHub<RoomHub>("/room-updates");
app.MapFallbackToFile("index.html");
app.Run();

static string? GetToken(HttpContext context)
{
    const string prefix = "Bearer ";
    var header = context.Request.Headers.Authorization.ToString();
    return header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? header[prefix.Length..] : null;
}

static IResult ToResponse(RoomResult result) => Results.Json(result.Reply, statusCode: result.Status);
