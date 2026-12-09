using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Xunit;

namespace iDriveSim.MenuApp.Tests;

public class MenuDefinitionTests
{
    internal static string Example => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "pidrive-menu.json"));
    internal static MenuDefinition Load(string json)
    {
        using var data = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return MenuDefinition.Load(data);
    }

    [Theory]
    [InlineData("bad-id")]
    [InlineData("duplicate-page")]
    [InlineData("duplicate-item")]
    [InlineData("missing-root")]
    [InlineData("missing-target")]
    [InlineData("missing-action")]
    [InlineData("ambiguous-action")]
    public void RejectsInvalidMenus(string error)
    {
        var doc = JsonNode.Parse(Example)!;
        var pages = doc["pages"]!.AsArray();
        var items = pages[0]!["items"]!.AsArray();
        switch (error)
        {
            case "bad-id": doc["appId"] = "bad id"; break;
            case "duplicate-page": pages.Add(pages[0]!.DeepClone()); break;
            case "duplicate-item": items.Add(items[0]!.DeepClone()); break;
            case "missing-root": doc["rootPageId"] = "missing"; break;
            case "missing-target": items[1]!["targetPageId"] = "missing"; break;
            case "missing-action": items[1]!.AsObject().Remove("targetPageId"); break;
            case "ambiguous-action": items[1]!["action"] = "play"; break;
        }
        Assert.Throws<InvalidDataException>(() => Load(doc.ToJsonString()));
    }

    [Fact]
    public void RejectsDuplicateAndMisCasedJsonKeys()
    {
        Assert.Throws<JsonException>(() => Load(Example.Replace("\"appId\":", "\"appId\":\"a\", \"appId\":")));
        Assert.Throws<JsonException>(() => Load(Example.Replace("\"appId\"", "\"AppId\"")));
    }

    [Fact]
    public void RejectsOversizeActionTextDuringPreflight()
    {
        var doc = JsonNode.Parse(Example)!;
        doc["pages"]![1]!["items"]![0]!["status"] = new string('x', MenuSocket.MaxBytes);
        Assert.Throws<InvalidDataException>(() => MenuSocket.ValidateWireSize(Load(doc.ToJsonString())));
    }

    [Theory]
    [InlineData("ws://localhost:9000/menu", true)]
    [InlineData("ws://127.0.0.1:9000/menu", true)]
    [InlineData("ws://[::1]:9000/menu", true)]
    [InlineData("ws://example.org/menu", false)]
    [InlineData("ws://192.0.2.1/menu", false)]
    [InlineData("ws://localhost@example.org/menu", false)]
    [InlineData("http://127.0.0.1/menu", false)]
    public void RestrictsEndpointToLoopback(string endpoint, bool allowed)
    {
        if (allowed) Assert.True(MenuSocket.LoopbackUri(endpoint).IsLoopback);
        else Assert.Throws<InvalidDataException>(() => MenuSocket.LoopbackUri(endpoint));
    }
}
