using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace iDriveSim.MenuApp;

internal static class MenuSocket
{
    internal const int MaxBytes = 64 * 1024;
    internal const string DefaultUri = "ws://127.0.0.1:38304/api/lab/menu";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static Uri LoopbackUri(string value)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "ws" or "wss" &&
            uri.UserInfo.Length == 0 && uri.Fragment.Length == 0)
        {
            if (string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase))
                return new UriBuilder(uri) { Host = "127.0.0.1" }.Uri;
            if (IPAddress.TryParse(uri.DnsSafeHost, out var ip) && IPAddress.IsLoopback(ip))
                return uri;
        }
        throw new InvalidDataException("Der WebSocket-Endpunkt muss eine lokale ws://- oder wss://-Adresse sein.");
    }

    private static object Registration(MenuDefinition menu) => new { type = "register", menu.AppId, menu.Label };
    private static byte[] Encode(object message) => JsonSerializer.SerializeToUtf8Bytes(message, MenuJson.Options);

    // Include the longest legal requestId, focus and action response before making any connection.
    internal static void ValidateWireSize(MenuDefinition menu)
    {
        CheckSize(Encode(Registration(menu)).Length);
        foreach (var page in menu.Pages)
        {
            var size = Encode(MenuSession.MakeScreen(long.MaxValue, page, null, null)).Length;
            CheckSize(size);
            foreach (var item in page.Items.Where(i => i.Enabled))
            {
                var extra = Encode(new { focusId = item.Id, status = item.Action is null ? null : item.Status ?? item.Label });
                // Substituting a comma for the outer braces adds extra.Length - 1 bytes.
                CheckSize((long)size + extra.Length - 1);
            }
        }
    }

    internal static async Task RunAsync(Uri endpoint, MenuDefinition menu, CancellationToken cancellation)
    {
        using var socket = new ClientWebSocket();
        using var http = new HttpMessageInvoker(new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = false });
        await socket.ConnectAsync(endpoint, http, cancellation);
        await ExchangeAsync(socket, menu, Console.Out, cancellation);
    }

    internal static async Task ExchangeAsync(WebSocket socket, MenuDefinition menu, TextWriter log,
        CancellationToken cancellation)
    {
        var session = new MenuSession(menu, log);
        await SendAsync(socket, Registration(menu), cancellation);
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        while (true)
        {
            var frame = await socket.ReceiveAsync(buffer.AsMemory(), cancellation);
            if (frame.MessageType == WebSocketMessageType.Close)
            {
                await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, cancellation);
                if (socket.CloseStatus is { } status && status != WebSocketCloseStatus.NormalClosure)
                    throw new InvalidDataException($"Menüsitzung beendet: {status} – {socket.CloseStatusDescription}");
                return;
            }
            if (frame.MessageType != WebSocketMessageType.Text)
                throw new InvalidDataException("Textnachricht erwartet.");
            CheckSize(message.Length + frame.Count);
            message.Write(buffer, 0, frame.Count);
            if (!frame.EndOfMessage) continue;

            var bytes = message.GetBuffer().AsMemory(0, (int)message.Length);
            StrictUtf8.GetCharCount(bytes.Span);
            using var json = JsonDocument.Parse(bytes);
            var input = MenuJson.Read<MenuInput>(json.RootElement);
            await SendAsync(socket, session.Handle(input), cancellation);
            message.SetLength(0);
        }
    }

    private static async Task SendAsync(WebSocket socket, object reply, CancellationToken cancellation)
    {
        var payload = Encode(reply);
        CheckSize(payload.Length);
        await socket.SendAsync(payload.AsMemory(), WebSocketMessageType.Text, true, cancellation);
    }

    private static void CheckSize(long size)
    {
        if (size > MaxBytes) throw new InvalidDataException("Die WebSocket-Nachricht überschreitet 64 KiB.");
    }
}
