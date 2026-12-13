using DoWar.Client.Local;
using DoWar.Game.Contracts;
using DoWar.Ui;
using DoWar.Web.Online;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.Services.AddScoped<IGameSession, LocalGameSession>();
builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(builder.HostEnvironment.BaseAddress), Timeout = TimeSpan.FromSeconds(12) });
builder.Services.AddScoped<IRoomSession, BrowserRoomSession>();
await builder.Build().RunAsync();
