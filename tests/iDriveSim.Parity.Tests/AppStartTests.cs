using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Time;
using iDriveSim.Hosting;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

public class AppStartTests
{
    internal static readonly AmIdentity LabConsole =
        new("lab.idrive.console.am", "lab.idrive.console", "Lab Console", "app.lab-console");

    private static Step Call(string method, int? handle = null) => new(method, "PHONE_TO_HU", handle);

    internal static readonly Step[] Registration =
        [Call("sas_certificate"), Call("sas_login"), Call("am_create"),
         Call("am_addAppEventHandler", 1), Call("am_registerApp", 1)];

    internal static EtchSasStub FieldStub() =>
        StubFactory.Create(HuProfile.Field with { CertPolicy = F20SasCertPolicyOptions.Policy.Off });

    [Fact]
    public void Field_am_onAppEvent_matches_recorded_fields()
    {
        var phone = new PhoneRequestDriver(FieldStub(), LabConsole);
        phone.Run([.. Registration, new("am_onAppEvent")]);
        Assert.NotNull(phone.LastAppEvent);
        AssertMatchesRecording(phone.LastAppEvent);
    }

    [Fact]
    public async Task Web_selection_sends_am_onAppEvent_on_the_tunnel_stream()
    {
        var control = new TunnelPhoneControl();
        var initial = HuRuntime.CreateDefaultState(DateTimeOffset.UtcNow);
        var runtime = new HuRuntime(new SystemClock(), new DiagnosticEventCollector(), phoneAv: control,
            initial: initial with { Navigation = new(ScreenIds.MediaSources, null, [], "media") });
        await using var tunnel = await TunnelHarness.StartAsync(FieldStub(), runtime, control);

        await tunnel.RegisterAsync(LabConsole);
        await tunnel.WaitUntilAsync(() => runtime.State.Media.Sources.Any(s => s.Id == LabConsole.PreviewId));
        for (var i = 0; i < 40 && runtime.State.Navigation.SelectedItemId != LabConsole.PreviewId; i++)
            runtime.Apply(ControllerAction.RotateClockwise);
        Assert.Equal(LabConsole.PreviewId, runtime.State.Navigation.SelectedItemId);

        runtime.Apply(ControllerAction.Press);

        AssertMatchesRecording(await tunnel.ReadUntilAsync(AmOnAppEvent));
    }

    private static void AssertMatchesRecording(byte[] packet)
    {
        using var fixture = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(AppContext.BaseDirectory, "golden", "f20-am-onappevent-075256.json")));
        var root = fixture.RootElement;
        Assert.Equal("manual-only", root.GetProperty("reviewPolicy").GetString());
        var (type, fields) = EtchFieldReader.ReadTop(packet);
        Assert.Equal(Hex(root.GetProperty("typeHash")), type);

        var expected = root.GetProperty("fields").EnumerateArray().ToDictionary(f => Hex(f.GetProperty("hash")));
        Assert.Equal(expected.Keys.Order(), fields.Keys.Order());
        foreach (var (hash, spec) in expected)
        {
            var actual = fields[hash];
            var name = spec.GetProperty("name").GetString();
            Assert.True(spec.GetProperty("typeCode").GetString() == actual.TypeCode, $"{name}: type {actual.TypeCode}");
            if (spec.TryGetProperty("variable", out var variable) && variable.GetBoolean()) continue;
            if (spec.TryGetProperty("enum", out var member))
                Assert.Equal(new EtchEnum(Hex(member.GetProperty("typeHash")), Hex(member.GetProperty("memberHash"))),
                    actual.Value);
            else if (spec.GetProperty("value").ValueKind == JsonValueKind.Number)
                Assert.Equal(spec.GetProperty("value").GetInt64(), actual.Value);
            else
                Assert.Equal(spec.GetProperty("value").GetString(), actual.Value);
            Assert.Equal(spec.GetProperty("wireHex").GetString(), Convert.ToHexString(actual.Wire).ToLowerInvariant());
        }
    }

    private static uint Hex(JsonElement value) =>
        uint.Parse(value.GetString()!.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}

/// <summary>Loopback TCP pair around <see cref="TcpEtchTunnelConnection"/> with a projecting runtime.</summary>
internal sealed class TunnelHarness : IAsyncDisposable
{
    public const ushort Source = 10;
    private readonly TcpClient _phone;
    private readonly TcpClient _hu;
    private readonly CancellationTokenSource _cts = new(TimeSpan.FromSeconds(20));
    private Task<SessionDiagnostics> _run = Task.FromResult<SessionDiagnostics>(null!);

    private TunnelHarness(TcpClient phone, TcpClient hu)
    {
        _phone = phone;
        _hu = hu;
    }

    public EtchSasStub Stub { get; private set; } = null!;

    public static async Task<TunnelHarness> StartAsync(EtchSasStub stub, HuRuntime runtime, TunnelPhoneControl control)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var phone = new TcpClient();
        var accept = listener.AcceptTcpClientAsync();
        await phone.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        var hu = await accept;
        listener.Stop();
        var harness = new TunnelHarness(phone, hu) { Stub = stub };
        harness._run = TcpEtchTunnelConnection.RunAsync(hu, Source, stub, cancellationToken: harness._cts.Token,
            projection: new PhoneMenuProjection(runtime, TcpEtchTunnelConnection.TransportLabel), control: control);
        return harness;
    }

    public async Task RegisterAsync(AmIdentity am, byte[]? icon = null)
    {
        var phone = new PhoneRequestDriver(Stub, am, icon);
        foreach (var step in AppStartTests.Registration)
        {
            await _phone.GetStream().WriteAsync(phone.Encode(step, step.Handle), _cts.Token);
            await ReadFrameAsync();
        }
    }

    public async Task WaitUntilAsync(Func<bool> condition)
    {
        while (!condition()) await Task.Delay(10, _cts.Token);
    }

    public async Task<byte[]> ReadUntilAsync(uint typeHash)
    {
        while (true)
        {
            var frame = await ReadFrameAsync();
            if (TryExtractTypeHash(frame) == typeHash) return frame;
        }
    }

    public async Task<byte[]> ReadFrameAsync()
    {
        var header = new byte[8];
        await _phone.GetStream().ReadExactlyAsync(header, _cts.Token);
        var frame = new byte[8 + BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4))];
        header.CopyTo(frame, 0);
        await _phone.GetStream().ReadExactlyAsync(frame.AsMemory(8), _cts.Token);
        return frame;
    }

    /// <summary>Close the phone side and wait for the tunnel to clean up.</summary>
    public async Task<SessionDiagnostics> CloseAsync()
    {
        _phone.Client.Shutdown(SocketShutdown.Send);
        return await _run;
    }

    public async ValueTask DisposeAsync()
    {
        _phone.Dispose();
        try { await _run; } catch (Exception) { /* connection torn down by the test */ }
        _hu.Dispose();
        _cts.Dispose();
    }
}
