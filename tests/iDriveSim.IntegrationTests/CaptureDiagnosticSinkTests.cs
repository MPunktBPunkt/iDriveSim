using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Hosting;
using iDriveSim.Hosting.Capture;
using Microsoft.Extensions.DependencyInjection;

namespace iDriveSim.IntegrationTests;

public sealed class CaptureDiagnosticSinkTests
{
    [Fact]
    public void Runtime_uses_the_configured_sink_without_replacing_the_diagnostics_collector()
    {
        var observed = new List<CaptureEvent>();
        var services = new ServiceCollection();
        services.AddSingleton<IDiagnosticEventSink>(sp =>
            new CaptureDiagnosticSink(sp.GetRequiredService<DiagnosticEventCollector>(), observed.Add));
        services.AddIDriveSimCore(); // No Bluetooth backend, capture run, host or device.
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<HuRuntime>().Apply(ControllerAction.Menu);

        var originals = provider.GetRequiredService<DiagnosticEventCollector>().Snapshot();
        Assert.Equal(new[] { "controller-action", "navigation-transition" }, originals.Select(e => e.EventType));
        Assert.Equal(new[] { "diag-0001", "diag-0002" }, originals.Select(e => e.Id));
        Assert.Equal(new[]
        {
            new CaptureEvent(originals[0].Timestamp, "internal", "ui", "ui_input", "action=Menu", Origin: "hu-runtime/local"),
            new CaptureEvent(originals[1].Timestamp, "internal", "runtime", "screen_changed",
                "from=media.sources to=home.tiles", Origin: "hu-runtime/local")
        }, observed);
    }

    [Theory]
    [InlineData("bluetooth", "bt-connect-step", "acl-connected", null,
        "bluez", "device_connected_observed", "Connected=yes method=poll", "bluez-host/bluetoothctl")]
    [InlineData("bluetooth", "bt-connect-step", "lab-tcp", null,
        "runtime", "lab_tcp_started", "source=lab-tcp", "hu-runtime/lab")]
    [InlineData("runtime", "bt-paired", null, "BluetoothPairingContinue",
        "runtime", "bt_dialog_completed", "scope=dialog", "hu-runtime/local")]
    [InlineData("runtime", "controller-action", null, "BluetoothPairingContinue",
        "runtime", "runtime_control", "action=BluetoothPairingContinue scope=dialog", "hu-runtime/local")]
    [InlineData("runtime", "controller-action", null, "AaidriveConnected",
        "runtime", "runtime_control", "action=AaidriveConnected scope=catalog", "hu-runtime/lab")]
    [InlineData("runtime", "phone-menu-input", null, "lab-tcp",
        "runtime", "session_projection", "state=updated", "projection/lab-tcp")]
    [InlineData("runtime", "phone-menu-input", null, "bluez-bridge",
        "runtime", "session_projection", "state=updated", "projection/remote-bridge")]
    [InlineData("runtime", "phone-menu-idle", null, "bluez-bridge",
        "runtime", "session_projection", "state=cleared-idle", "projection/remote-bridge")]
    [InlineData("runtime", "phone-menu-disconnected", null, "bluez-bridge",
        "runtime", "session_projection", "state=cleared-session-ended", "projection/remote-bridge")]
    [InlineData("runtime", "phone-am-catalog", null, "fixture/projection",
        "runtime", "catalog_projected", "source=fixture", "hu-runtime/lab")]
    [InlineData("lab-menu", "lab-menu-input-answered", null, null,
        "lab-menu", "lab-menu-input-answered", "scope=lab-websocket", "hu-runtime/lab")]
    public void Only_safe_metadata_is_copied_without_fabricated_wire_references(string source, string type,
        string? after, string? trigger, string layer, string name, string detail, string origin)
    {
        var d = Diagnostic(source, type) with { StateAfter = after, Trigger = trigger };
        var observed = new List<CaptureEvent>();
        var collector = new DiagnosticEventCollector();
        new CaptureDiagnosticSink(collector, observed.Add).Publish(d);

        Assert.Same(d, Assert.Single(collector.Snapshot()));
        Assert.Equal(new CaptureEvent(d.Timestamp, "internal", layer, name, detail,
            Connection: null, Reference: null, Origin: origin), Assert.Single(observed));
    }

    [Theory]
    [InlineData("bluetooth", "bt-connect-step", "passkey=123456", null)]
    [InlineData("bluetooth", "bt-connect-step", "waiting-peer", null)]
    [InlineData("runtime", "bt-connect-step", "acl-connected", null)]
    [InlineData("bluetooth", "controller-action", null, "Press")]
    [InlineData("runtime", "controller-action", null, "42")]
    [InlineData("runtime", "controller-action", null, "Press passkey=123456")]
    [InlineData("runtime", "navigation-transition", "media.sources", "Press")]
    [InlineData("runtime", "phone-menu-input", null, "bluez-bridge passkey=123456")]
    [InlineData("runtime", "packet-dump", null, null)]
    public void Unexpected_source_event_or_value_is_not_captured(string source, string type, string? after, string? trigger)
    {
        var observed = new List<CaptureEvent>();
        var d = Diagnostic(source, type) with { StateAfter = after, Trigger = trigger };
        new CaptureDiagnosticSink(new DiagnosticEventCollector(), observed.Add).Publish(d);
        Assert.Empty(observed);
    }

    [Fact]
    public void A_capture_failure_does_not_change_controller_behavior_or_consume_the_original()
    {
        var collector = new DiagnosticEventCollector();
        int attempts = 0;
        var sink = new CaptureDiagnosticSink(collector, _ => { attempts++; throw new IOException(); });
        var d = Diagnostic("runtime", "controller-action") with { Trigger = "Press" };
        sink.Publish(d);
        Assert.Equal(1, attempts);
        Assert.Same(d, Assert.Single(collector.Snapshot()));
    }

    private static DiagnosticEvent Diagnostic(string source, string type) =>
        new("diag-secret", DateTimeOffset.UnixEpoch, type, source, DiagnosticSeverity.Info,
            SessionId: "private-token", StateBefore: "private-peer", StateAfter: "private-state",
            Trigger: "untrusted", Reason: "Passkey 123456", PayloadSummary: "opaque-dump");
}
