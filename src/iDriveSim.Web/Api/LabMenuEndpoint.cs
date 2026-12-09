using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Web.Api;

public static class LabMenuEndpoint
{
    public static void MapLabMenu(this WebApplication app)
    {
        app.UseWebSockets();
        app.Map("/api/lab/menu", async (HttpContext http, HuRuntime runtime) =>
        {
            if (!http.WebSockets.IsWebSocketRequest)
            {
                http.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            using var socket = await http.WebSockets.AcceptWebSocketAsync();
            await RunAsync(socket, runtime, http.RequestAborted);
        });
    }

    private static async Task RunAsync(WebSocket socket, HuRuntime runtime, CancellationToken cancellation)
    {
        var token = Guid.NewGuid();
        var registered = false;
        var outgoing = Channel.CreateUnbounded<LabMenuInput>(new UnboundedChannelOptions { SingleReader = true });
        try
        {
            using var registerDoc = await ReadAsync(socket, cancellation);
            if (registerDoc is null
                || registerDoc.RootElement.GetProperty("type").GetString() != "register")
            {
                return;
            }

            var appId = registerDoc.RootElement.GetProperty("appId").GetString();
            var label = registerDoc.RootElement.GetProperty("label").GetString();
            if (string.IsNullOrWhiteSpace(appId) || string.IsNullOrWhiteSpace(label)
                || !runtime.RegisterLabMenu(token, appId, label, input => outgoing.Writer.TryWrite(input)))
            {
                return;
            }

            registered = true;
            var send = SendAsync(socket, outgoing.Reader, cancellation);
            while (socket.State == WebSocketState.Open && !cancellation.IsCancellationRequested)
            {
                using var message = await ReadAsync(socket, cancellation);
                if (message is null)
                {
                    break;
                }

                var root = message.RootElement;
                var type = root.GetProperty("type").GetString();
                var requestId = root.GetProperty("requestId").GetInt64();
                if (type == "exit")
                {
                    runtime.ApplyLabMenuReply(token, requestId, null);
                    continue;
                }

                if (type != "screen")
                {
                    continue;
                }

                var items = root.GetProperty("items").EnumerateArray()
                    .Select(item => new LabMenuItem(
                        item.GetProperty("id").GetString() ?? "",
                        item.GetProperty("label").GetString() ?? "",
                        !item.TryGetProperty("enabled", out var enabled) || enabled.GetBoolean()))
                    .ToArray();
                runtime.ApplyLabMenuReply(token, requestId, new LabMenuPage(
                    root.GetProperty("pageId").GetString() ?? "",
                    root.GetProperty("title").GetString() ?? "",
                    items,
                    root.TryGetProperty("focusId", out var focus) ? focus.GetString() : null,
                    root.TryGetProperty("status", out var status) ? status.GetString() : null));
            }

            outgoing.Writer.TryComplete();
            await send;
        }
        finally
        {
            outgoing.Writer.TryComplete();
            if (registered)
            {
                runtime.UnregisterLabMenu(token);
            }
        }
    }

    private static async Task SendAsync(WebSocket socket, ChannelReader<LabMenuInput> inputs, CancellationToken cancellation)
    {
        await foreach (var input in inputs.ReadAllAsync(cancellation))
        {
            var json = JsonSerializer.SerializeToUtf8Bytes(new
            {
                type = "input",
                requestId = input.RequestId,
                action = input.Action,
                pageId = input.PageId,
                itemId = input.ItemId
            });
            await socket.SendAsync(json, WebSocketMessageType.Text, true, cancellation);
        }
    }

    private static async Task<JsonDocument?> ReadAsync(WebSocket socket, CancellationToken cancellation)
    {
        var buffer = new byte[4096];
        using var message = new MemoryStream();
        while (true)
        {
            var frame = await socket.ReceiveAsync(buffer, cancellation);
            if (frame.MessageType == WebSocketMessageType.Close)
            {
                return null;
            }

            message.Write(buffer, 0, frame.Count);
            if (message.Length > 64 * 1024)
            {
                throw new InvalidDataException("Die WebSocket-Nachricht überschreitet 64 KiB.");
            }

            if (frame.EndOfMessage)
            {
                return JsonDocument.Parse(message.ToArray());
            }
        }
    }
}
