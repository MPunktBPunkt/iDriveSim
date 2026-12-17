using System.Net;
using System.Net.WebSockets;
using System.Text.Json;
using System.Threading.Channels;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Web.Api;

public static class LabMenuWebSocketApi
{
    private static readonly TimeSpan MessageTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);

    public static void MapLabMenuWebSocket(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/lab/menu", HandleAsync);

    private static async Task HandleAsync(HttpContext context, HuRuntime runtime)
    {
        var request = context.Request;
        if (!IsLoopback(context.Connection.RemoteIpAddress) || request.Headers.ContainsKey("Forwarded") ||
            request.Headers.ContainsKey("X-Forwarded-For") || request.Headers.ContainsKey("X-Original-For") ||
            !HasLocalOrigin(request))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        using var socket = await context.WebSockets.AcceptWebSocketAsync();
        var token = Guid.NewGuid();
        var status = WebSocketCloseStatus.NormalClosure;
        var reason = "Closed";
        try
        {
            await RunSessionAsync(socket, runtime, token, context.RequestAborted);
        }
        catch (LabMenuProtocolException ex)
        {
            status = ex.Status;
            reason = ex.Message;
        }
        catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException)
        {
            socket.Abort();
        }
        catch
        {
            status = WebSocketCloseStatus.InternalServerError;
            reason = "Session failed";
            throw;
        }
        finally
        {
            runtime.UnregisterLabMenu(token);
            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await socket.CloseOutputAsync(status, reason, timeout.Token); }
                catch (Exception ex) when (ex is OperationCanceledException or WebSocketException or IOException)
                {
                    socket.Abort();
                }
            }
        }
    }

    private static bool IsLoopback(IPAddress? ip) =>
        ip is not null && IPAddress.IsLoopback(ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip);

    private static bool HasLocalOrigin(HttpRequest request)
    {
        if (!request.Headers.TryGetValue("Origin", out var origins)) return true;
        if (origins.Count != 1 || !Uri.TryCreate(origins[0], UriKind.Absolute, out var origin) ||
            origin.Scheme != request.Scheme || origin.UserInfo.Length != 0 || origin.PathAndQuery != "/" ||
            origin.Fragment.Length != 0)
            return false;

        string host = request.Host.Host.Trim('[', ']');
        return (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
                (IPAddress.TryParse(host, out var ip) && IsLoopback(ip))) &&
            host.Equals(origin.Host.Trim('[', ']'), StringComparison.OrdinalIgnoreCase) &&
            origin.Port == (request.Host.Port ?? (request.IsHttps ? 443 : 80));
    }

    private static async Task RunSessionAsync(WebSocket socket, HuRuntime runtime, Guid token, CancellationToken ct)
    {
        // One extra byte detects oversize without rejecting an empty final fragment at exactly 64 KiB.
        var buffer = new byte[LabMenuProtocol.MaxMessageBytes + 1];
        var size = await ReceiveMessageAsync(socket, buffer, registering: true, ct);
        if (size is null) return;
        var (appId, label) = LabMenuProtocol.ReadRegistration(buffer.AsMemory(0, size.Value));

        var outgoing = Channel.CreateBounded<LabMenuInput>(new BoundedChannelOptions(8)
        {
            SingleReader = true,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false
        });
        var overflow = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Enqueue(LabMenuInput input)
        {
            if (!outgoing.Writer.TryWrite(input)) overflow.TrySetResult();
        }
        if (!runtime.RegisterLabMenu(token, appId, label, Enqueue))
            throw new LabMenuProtocolException(WebSocketCloseStatus.PolicyViolation, "Registration rejected");

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var send = SendInputsAsync(socket, outgoing.Reader, stop.Token);
        var receive = ReceiveRepliesAsync(socket, buffer, runtime, token, stop.Token);
        try
        {
            var finished = await Task.WhenAny(send, receive, overflow.Task);
            if (finished == overflow.Task)
                throw new LabMenuProtocolException(WebSocketCloseStatus.PolicyViolation, "Input queue full");
            await finished;
        }
        finally
        {
            outgoing.Writer.TryComplete();
            await stop.CancelAsync();
            // Observe both loops and stop all I/O before sending the close frame.
            await Task.WhenAll(send, receive).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private static async Task SendInputsAsync(WebSocket socket, ChannelReader<LabMenuInput> outgoing, CancellationToken ct)
    {
        await foreach (var input in outgoing.ReadAllAsync(ct))
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                type = "input", requestId = input.RequestId, action = input.Action,
                pageId = input.PageId, itemId = input.ItemId
            });
            if (bytes.Length > LabMenuProtocol.MaxMessageBytes)
                throw new LabMenuProtocolException(WebSocketCloseStatus.MessageTooBig, "Input too large");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(SendTimeout);
            await socket.SendAsync(bytes.AsMemory(), WebSocketMessageType.Text, true, timeout.Token);
        }
    }

    private static async Task ReceiveRepliesAsync(WebSocket socket, byte[] buffer, HuRuntime runtime, Guid token,
        CancellationToken ct)
    {
        while (await ReceiveMessageAsync(socket, buffer, registering: false, ct) is int size)
        {
            var (requestId, page) = LabMenuProtocol.ReadReply(buffer.AsMemory(0, size));
            // The runtime owns the pending request; a stale reply is a no-op, not a connection error.
            runtime.ApplyLabMenuReply(token, requestId, page);
        }
    }

    private static async Task<int?> ReceiveMessageAsync(WebSocket socket, byte[] buffer, bool registering,
        CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bool deadlineSet = registering;
        if (deadlineSet) timeout.CancelAfter(MessageTimeout);
        int used = 0;
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(used), timeout.Token);
            if (part.MessageType == WebSocketMessageType.Close) return null;
            if (part.MessageType != WebSocketMessageType.Text)
                throw new LabMenuProtocolException(WebSocketCloseStatus.InvalidMessageType, "Expected text");
            used += part.Count;
            if (used > LabMenuProtocol.MaxMessageBytes)
                throw new LabMenuProtocolException(WebSocketCloseStatus.MessageTooBig, "Message exceeds 64 KiB");
            if (part.EndOfMessage) return used;
            if (!deadlineSet)
            {
                timeout.CancelAfter(MessageTimeout);
                deadlineSet = true;
            }
        }
    }
}
