using CardGame.Handlers;
using CardGame.Services;

var builder = WebApplication.CreateBuilder(args);

// Listen on all interfaces for LAN access
builder.WebHost.UseUrls("http://0.0.0.0:5000");

builder.Services.AddSingleton<GameService>();
builder.Services.AddSingleton<WebSocketHandler>();
builder.Services.AddLogging();

var app = builder.Build();

// Serve static files (the client HTML/JS)
app.UseDefaultFiles();
app.UseStaticFiles();

// WebSocket support
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(30)
});

// WS endpoint
app.Map("/ws", async context =>
{
    if (context.WebSockets.IsWebSocketRequest)
    {
        var ws = await context.WebSockets.AcceptWebSocketAsync();
        var handler = context.RequestServices.GetRequiredService<WebSocketHandler>();
        await handler.HandleAsync(ws, context);
    }
    else
    {
        context.Response.StatusCode = 400;
    }
});

// Show LAN IP on startup
app.Lifetime.ApplicationStarted.Register(() =>
{
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine("\n╔══════════════════════════════════════════╗");
    Console.WriteLine("║       🃏  УГАДАЙ КАРТУ  - Сервер         ║");
    Console.WriteLine("╠══════════════════════════════════════════╣");
    Console.WriteLine("║  Локально:   http://localhost:5000       ║");

    // Show LAN IPs
    var host = System.Net.Dns.GetHostName();
    var ips = System.Net.Dns.GetHostAddresses(host)
        .Where(ip => ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                     && !System.Net.IPAddress.IsLoopback(ip));
    foreach (var ip in ips)
        Console.WriteLine($"║  В сети:     http://{ip,-22}║");

    Console.WriteLine("╠══════════════════════════════════════════╣");
    Console.WriteLine("║  Откройте адрес в браузере на любом      ║");
    Console.WriteLine("║  устройстве в локальной сети              ║");
    Console.WriteLine("╚══════════════════════════════════════════╝\n");
    Console.ResetColor();
});

app.Run();
