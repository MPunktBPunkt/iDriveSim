using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;

namespace iDriveSim.Web.Tests;

public class CaptureApiTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> factory;
    public CaptureApiTests(WebApplicationFactory<Program> factory) => this.factory = factory;

    // Set the actual socket peer in TestServer; never emulate a local peer with a client header.
    private Task<HttpContext> Send(string route, string? peer = "127.0.0.1",
        string host = "localhost:48304", Action<HttpRequest>? configure = null)
    {
        return factory.Server.SendAsync(ctx =>
        {
            ctx.Connection.RemoteIpAddress = peer is null ? null : IPAddress.Parse(peer);
            var req = ctx.Request;
            req.Method = route is "start" or "stop" or "marker" ? "POST" : "GET";
            req.Scheme = "http";
            req.Host = new HostString(host);
            req.Path = "/api/capture/" + route;
            if (req.Method == "POST") req.Headers["X-iDriveSim-Capture"] = "1";
            configure?.Invoke(req);
        });
    }

    [Theory]
    [InlineData("status")]
    [InlineData("events")]
    [InlineData("report")]
    [InlineData("start")]
    [InlineData("stop")]
    [InlineData("marker")]
    public async Task Private_routes_reject_remote_peers_even_with_a_local_host_header(string route)
    {
        var ctx = await Send(route, peer: "192.0.2.10");
        Assert.Equal(403, ctx.Response.StatusCode);
        Assert.Equal("no-store", ctx.Response.Headers.CacheControl.ToString());
    }

    [Theory]
    [InlineData(null, "localhost", null, null)]
    [InlineData("127.0.0.1", "other.invalid", null, null)]
    [InlineData("127.0.0.1", "localhost", "Origin", "http://other.invalid")]
    [InlineData("127.0.0.1", "localhost", "Origin", "http://localhost:9000")]
    [InlineData("127.0.0.1", "localhost", "Origin", "null")]
    [InlineData("127.0.0.1", "localhost", "Sec-Fetch-Site", "cross-site")]
    [InlineData("::1", "localhost", "Forwarded", "for=127.0.0.1")]
    [InlineData("::1", "localhost", "X-Forwarded-For", "127.0.0.1")]
    [InlineData("::1", "localhost", "X-Original-For", "127.0.0.1")]
    public async Task Reads_fail_closed_for_ambiguous_origins_and_proxy_requests(string? peer,
        string host, string? header, string? value)
    {
        var ctx = await Send("status", peer, host, req =>
        {
            if (header != null) req.Headers[header] = value;
        });
        Assert.Equal(403, ctx.Response.StatusCode);
    }

    [Theory]
    [InlineData("127.0.0.1", "127.0.0.1:38304")]
    [InlineData("::1", "[::1]:48304")]
    [InlineData("::ffff:127.0.0.1", "localhost:48304")]
    public async Task Local_browser_can_use_the_tunnel_port_and_read_idle_status(string peer, string host)
    {
        var ctx = await Send("status", peer, host, req =>
        {
            req.Headers.Origin = "http://" + host;
            req.Headers["Sec-Fetch-Site"] = "same-origin";
        });
        Assert.Equal(200, ctx.Response.StatusCode);
        using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
        Assert.Equal("idle", doc.RootElement.GetProperty("state").GetString());
    }

    [Theory]
    [InlineData("start")]
    [InlineData("stop")]
    [InlineData("marker")]
    public async Task Local_mutations_require_the_explicit_capture_header(string route)
    {
        var ctx = await Send(route, configure: req => req.Headers.Remove("X-iDriveSim-Capture"));
        Assert.Equal(403, ctx.Response.StatusCode);
    }

    [Fact]
    public async Task Empty_run_can_be_observed_and_stopped_repeatedly_without_starting_hardware()
    {
        var states = await Task.WhenAll(Send("stop"), Send("stop"));
        foreach (var ctx in states)
        {
            Assert.Equal(200, ctx.Response.StatusCode);
            using var doc = await JsonDocument.ParseAsync(ctx.Response.Body);
            Assert.Equal("idle", doc.RootElement.GetProperty("state").GetString());
        }
        var events = await Send("events");
        using var list = await JsonDocument.ParseAsync(events.Response.Body);
        Assert.Equal(0, list.RootElement.GetArrayLength());
        Assert.Equal(204, (await Send("report")).Response.StatusCode);
    }

    [Theory]
    [InlineData("{", 400)]
    [InlineData("null", 400)]
    [InlineData("{\"label\":\"  \"}", 400)]
    [InlineData("{\"label\":\"bad\\nline\"}", 400)]
    [InlineData("{\"label\":\"\\uD800\"}", 400)]
    [InlineData("{\"label\":\"real marker\"}", 409)]
    public async Task Marker_is_validated_and_requires_a_running_capture(string body, int expected)
    {
        Assert.Equal(expected, (await Marker(body)).Response.StatusCode);
    }

    [Fact]
    public async Task Marker_caps_decoded_text_and_body_bytes_even_without_content_length()
    {
        Assert.Equal(400, (await Marker(JsonSerializer.Serialize(new { label = new string('a', 81) }))).Response.StatusCode);
        Assert.Equal(413, (await Marker(new string(' ', 1025))).Response.StatusCode);
        Assert.Equal(415, (await Send("marker")).Response.StatusCode);
    }

    private Task<HttpContext> Marker(string body) => Send("marker", configure: req =>
    {
        req.ContentType = "application/json";
        req.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
    });
}
