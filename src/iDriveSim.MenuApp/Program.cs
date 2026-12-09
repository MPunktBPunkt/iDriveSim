using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using iDriveSim.MenuApp;

const string usage = "Aufruf: dotnet run --project src/iDriveSim.MenuApp -- <menu.json> [ws://127.0.0.1:38304/api/lab/menu]\n" +
                     "        dotnet run --project src/iDriveSim.MenuApp -- --validate <menu.json>";

var validateOnly = args is ["--validate", _];
if (!validateOnly && (args.Length is < 1 or > 2 || args[0].StartsWith("--", StringComparison.Ordinal)))
{
    Console.Error.WriteLine(usage);
    return 2;
}

using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
try
{
    var file = validateOnly ? args[1] : args[0];
    MenuDefinition menu;
    using (var stream = File.OpenRead(file)) menu = MenuDefinition.Load(stream);
    MenuSocket.ValidateWireSize(menu);
    if (validateOnly)
    {
        Console.WriteLine($"Menü gültig: {menu.AppId}, Startseite {menu.RootPageId}, {menu.Pages.Length} Seiten.");
        return 0;
    }

    var uri = MenuSocket.LoopbackUri(args.Length == 2 ? args[1] : MenuSocket.DefaultUri);
    await MenuSocket.RunAsync(uri, menu, stop.Token);
    return 0;
}
catch (OperationCanceledException) when (stop.IsCancellationRequested)
{
    return 0;
}
catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
    or JsonException or WebSocketException or HttpRequestException or DecoderFallbackException or ArgumentException)
{
    Console.Error.WriteLine($"MenuApp: {ex.Message}");
    return 1;
}
