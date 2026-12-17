using System.Buffers.Binary;
using System.Text;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Time;
using iDriveSim.Hosting;
using Microsoft.Extensions.DependencyInjection;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

[Collection("profile environment")]
public class TunnelProjectionTests
{
    private const string Description =
        """<pluginApps><pluginApp id="lab.console" applicationType="OnlineServices"><hmiStates>""" +
        """<hmiState id="5" textModel="7"><components><label id="10" model="7"/><button id="11" model="8" action="3"/>""" +
        """<list id="12" model="9"/></components><toolbarComponents><button id="13" tooltipModel="14"/></toolbarComponents>""" +
        """</hmiState></hmiStates></pluginApp></pluginApps>""";

    private static HuRuntime Runtime(IPhoneAvControl? control = null) =>
        new(new SystemClock(), new DiagnosticEventCollector(), phoneAv: control,
            initial: HuRuntime.CreateDefaultState(DateTimeOffset.UtcNow) with
            {
                Navigation = new(ScreenIds.MediaSources, null, [], "media")
            });

    /// <summary>Structurally valid 48x48 PNG header (scanner and size probe only, never decoded).</summary>
    private static byte[] Icon48()
    {
        var png = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        void Chunk(string type, byte[] data)
        {
            var length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
            png.AddRange(length);
            png.AddRange(Encoding.ASCII.GetBytes(type));
            png.AddRange(data);
            png.AddRange(new byte[4]);
        }
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, 48);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), 48);
        header[8] = 8;
        header[9] = 6;
        Chunk("IHDR", header);
        Chunk("IEND", []);
        return [.. png];
    }

    [Fact]
    public async Task Registered_app_with_icon_appears_and_disappears_with_the_tunnel()
    {
        var runtime = Runtime();
        await using var tunnel = await TunnelHarness.StartAsync(AppStartTests.FieldStub(), runtime, new TunnelPhoneControl());
        await tunnel.RegisterAsync(AppStartTests.LabConsole, Icon48());
        await tunnel.WaitUntilAsync(() => runtime.State.Media.Sources.Any(s => s.Id == AppStartTests.LabConsole.PreviewId));

        var app = Assert.Single(runtime.State.Media.PhoneSession!.Apps);
        Assert.Equal("tcp-etch-tunnel", runtime.State.Media.PhoneSession.Origin);
        Assert.Equal("AM am_registerApp", app.Evidence!.Source);
        Assert.StartsWith("/api/phone-graphics/", app.Icon);
        var icon = Assert.Single(runtime.Graphics.List(), g => app.Icon.EndsWith(g.Id));
        Assert.Equal((48, 48), (icon.Width, icon.Height));

        await tunnel.CloseAsync();

        Assert.Null(runtime.State.Media.PhoneSession);
        Assert.DoesNotContain(runtime.State.Media.Sources, s => s.Id == AppStartTests.LabConsole.PreviewId);
    }

    [Fact]
    public void Return_path_follows_the_newest_connection_and_never_reuses_an_old_writer()
    {
        var control = new TunnelPhoneControl();
        var (older, newer) = (Registered(), Registered());
        using var first = control.Attach(older, 10);
        var second = control.Attach(newer, 10);

        Assert.True(control.StartApp(AppStartTests.LabConsole.PreviewId));
        Assert.False(first.Outbox.TryRead(out _));
        Assert.True(second.Outbox.TryRead(out var body));
        Assert.Equal(AmOnAppEvent, TryExtractTypeHash(body));

        second.Dispose();
        Assert.False(control.StartApp(AppStartTests.LabConsole.PreviewId));
        Assert.False(first.Outbox.TryRead(out _));
        Assert.False(control.StartApp("app.unknown"));

        using var third = control.Attach(Registered(), 10);
        Assert.True(control.StartApp(AppStartTests.LabConsole.PreviewId));
        Assert.True(third.Outbox.TryRead(out _));
        Assert.False(first.Outbox.TryRead(out _));

        first.Dispose();
        Assert.True(control.IsAttached);
        Assert.True(control.StartApp(AppStartTests.LabConsole.PreviewId));
        Assert.True(third.Outbox.TryRead(out _));
    }

    [Fact]
    public void Return_path_refuses_a_source_other_than_the_connection()
    {
        var control = new TunnelPhoneControl();
        using var link = control.Attach(Registered(), 11);
        Assert.False(control.StartApp(AppStartTests.LabConsole.PreviewId));
        Assert.False(link.Outbox.TryRead(out _));
    }

    [Fact]
    public void Lab_profile_without_tunnel_does_not_wire_the_tunnel_return_path()
    {
        var previous = Environment.GetEnvironmentVariable(TcpEtchTunnelOptions.EnableEnv);
        try
        {
            Environment.SetEnvironmentVariable(TcpEtchTunnelOptions.EnableEnv, null);
            Assert.False(SelectSendsAppStart());
            Environment.SetEnvironmentVariable(TcpEtchTunnelOptions.EnableEnv, "1");
            Assert.True(SelectSendsAppStart());
        }
        finally
        {
            Environment.SetEnvironmentVariable(TcpEtchTunnelOptions.EnableEnv, previous);
        }
    }

    [Fact]
    public void Rejected_description_reaches_only_the_preview_model()
    {
        var stub = new EtchSasStub(fieldProfile: true, requireAuthenticatedEtch: false);
        var runtime = Runtime();
        using var projection = new PhoneMenuProjection(runtime, TcpEtchTunnelConnection.TransportLabel);
        var reply = Assert.Single(stub.OnEtchData(10, EncodeTopStruct(RhmiSetResource,
        [
            (MessageId, EncodeIntValue(1, forceI64: true)), (Handle, EncodeIntValue(21)),
            (Data, EncodeBytes(Encoding.UTF8.GetBytes(Description)))
        ])));
        Assert.Equal("setResource failed.", stub.LastRhmiError);
        Assert.NotNull(TryExtractStringField(reply, DetailMessage));

        projection.OnProgress(stub);

        Assert.Empty(stub.Behavioral.Layouts.Render(_ => null));
        Assert.Empty(runtime.State.Media.PhoneSession!.Menus!);
        var app = Assert.Single(runtime.RhmiPreview.Apps);
        Assert.Equal(RhmiPreviewStore.Rejected, app.Status);
        Assert.Equal("lab.console", app.AppId);
        var state = Assert.Single(app.States);
        Assert.Equal(7, state.TextModel);
        Assert.Null(state.Title);
        Assert.Equal(new[] { 10, 11, 12, 13 }, state.Components.Select(c => c.Id));
        Assert.Equal(14, state.Components.Single(c => c.Toolbar).TextModel);

        projection.Dispose();
        Assert.Empty(runtime.RhmiPreview.Apps);
    }

    private static EtchSasStub Registered()
    {
        var stub = AppStartTests.FieldStub();
        new PhoneRequestDriver(stub, AppStartTests.LabConsole).Run(AppStartTests.Registration);
        return stub;
    }

    private static bool SelectSendsAppStart()
    {
        using var services = new ServiceCollection().AddIDriveSimCore().BuildServiceProvider();
        var runtime = services.GetRequiredService<HuRuntime>();
        using var link = services.GetRequiredService<TunnelPhoneControl>().Attach(Registered(), 10);
        runtime.ApplyPhoneSession(new("s", "test", "Authenticated", null, 1,
            [FakeMediaSourceProvider.FromConnectedApp(AppStartTests.LabConsole.Name, null, null)], 1, 0, null, 0, null, null));
        for (var i = 0; i < 40 && runtime.State.Navigation.SelectedItemId != AppStartTests.LabConsole.PreviewId; i++)
            runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.Press);
        return link.Outbox.TryRead(out _);
    }
}
