using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace iDriveSim.MenuApp.Tests;

public class MenuSocketTests
{
    [Fact]
    public async Task ExampleExchangesOneReplyPerInputAndRestoresFocus()
    {
        await WithConnection(async (server, app, log, token) =>
        {
            var register = await Read(server, token);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"type":"register","appId":"pidrive","label":"PiDrive"}"""), register));

            // Exactly 64 KiB, including a multibyte character split across WebSocket frames.
            var json = """{"type":"input","requestId":1,"action":"open","pageId":"ä","itemId":null}""";
            var text = Encoding.UTF8.GetBytes(json.PadRight(MenuSocket.MaxBytes - 1));
            int cut = Array.IndexOf(text, (byte)0xC3) + 1;
            await server.SendAsync(text.AsMemory(0, cut), WebSocketMessageType.Text, false, token);
            await server.SendAsync(text.AsMemory(cut), WebSocketMessageType.Text, true, token);
            var root = await Read(server, token);
            AssertScreen(root, 1, "home", "now-playing");
            Assert.Equal("sources", (string?)root["items"]![1]!["id"]);

            async Task<JsonNode> Send(long requestId, string action, string? pageId, string? itemId)
            {
                var input = JsonSerializer.SerializeToUtf8Bytes(new { type = "input", requestId, action, pageId, itemId });
                await server.SendAsync(input.AsMemory(), WebSocketMessageType.Text, true, token);
                return await Read(server, token);
            }

            var sources = await Send(2, "activate", "home", "sources");
            AssertScreen(sources, 2, "sources", "webradio");
            Assert.False((bool)sources["items"]![2]!["enabled"]!);
            var radio = await Send(3, "activate", "sources", "webradio");
            Assert.Equal("Webradio ausgewählt.", (string?)radio["status"]);
            var dab = await Send(4, "activate", "sources", "dab");
            AssertScreen(dab, 4, "sources", "dab");
            Assert.Equal("DAB ausgewählt.", (string?)dab["status"]);
            AssertScreen(await Send(5, "activate", "sources", "bluetooth"), 5, "sources", "dab");
            Assert.DoesNotContain("itemId=bluetooth", log.ToString());
            Assert.Contains("pageId=sources itemId=dab action=dab", log.ToString());
            AssertScreen(await Send(6, "back", "sources", null), 6, "home", "sources");
            var exit = await Send(7, "back", "home", null);
            Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{"type":"exit","requestId":7}"""), exit));
            await Send(8, "activate", "home", "sources");
            AssertScreen(await Send(9, "open", null, null), 9, "home", "now-playing");
            Assert.Equal("exit", (string?)(await Send(long.MaxValue, "back", "home", null))["type"]);
            await server.CloseAsync(WebSocketCloseStatus.NormalClosure, null, token);
            await app;
        });
    }

    [Fact]
    public async Task RejectsFragmentedInputBeyond64KiB()
    {
        await WithConnection(async (server, app, _, token) =>
        {
            await Read(server, token);
            var data = new byte[MenuSocket.MaxBytes];
            await server.SendAsync(data.AsMemory(), WebSocketMessageType.Text, false, token);
            await server.SendAsync(data.AsMemory(0, 1), WebSocketMessageType.Text, true, token);
            var error = await Assert.ThrowsAsync<InvalidDataException>(() => app);
            Assert.Contains("64 KiB", error.Message);
        });
    }

    private static void AssertScreen(JsonNode response, long requestId, string page, string focus)
    {
        Assert.Equal("screen", (string?)response["type"]);
        Assert.Equal(requestId, (long)response["requestId"]!);
        Assert.Equal(page, (string?)response["pageId"]);
        Assert.Equal(focus, (string?)response["focusId"]);
    }

    private static async Task<JsonNode> Read(WebSocket socket, CancellationToken token)
    {
        var buffer = new byte[256];
        using var message = new MemoryStream();
        while (true)
        {
            var result = await socket.ReceiveAsync(buffer.AsMemory(), token);
            Assert.Equal(WebSocketMessageType.Text, result.MessageType);
            message.Write(buffer, 0, result.Count);
            if (result.EndOfMessage) return JsonNode.Parse(message.ToArray())!;
        }
    }

    private static async Task WithConnection(Func<WebSocket, Task, StringWriter, CancellationToken, Task> test)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        using var clientTcp = new TcpClient();
        await clientTcp.ConnectAsync((IPEndPoint)listener.LocalEndpoint, timeout.Token);
        using var serverTcp = await listener.AcceptTcpClientAsync(timeout.Token);
        using var client = WebSocket.CreateFromStream(clientTcp.GetStream(), false, null, Timeout.InfiniteTimeSpan);
        using var server = WebSocket.CreateFromStream(serverTcp.GetStream(), true, null, Timeout.InfiniteTimeSpan);
        using var log = new StringWriter();
        var menu = MenuDefinitionTests.Load(MenuDefinitionTests.Example);
        var app = MenuSocket.ExchangeAsync(client, menu, log, timeout.Token);
        await test(server, app, log, timeout.Token);
    }
}
