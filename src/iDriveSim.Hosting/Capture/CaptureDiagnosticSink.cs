using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Hosting.Capture;

/// <summary>Preserves the normal HU diagnostics; capture sees only explicitly selected metadata.</summary>
public sealed class CaptureDiagnosticSink : IDiagnosticEventSink
{
    private const string Local = "hu-runtime/local";
    private const string Lab = "hu-runtime/lab";
    private readonly DiagnosticEventCollector _collector;
    private readonly Action<CaptureEvent> _observe;

    public CaptureDiagnosticSink(DiagnosticEventCollector collector, BluetoothCapture capture)
        : this(collector, e => capture.Observe(e)) { }

    internal CaptureDiagnosticSink(DiagnosticEventCollector collector, Action<CaptureEvent> observe)
    {
        _collector = collector;
        _observe = observe;
    }

    public void Publish(DiagnosticEvent diagnosticEvent)
    {
        _collector.Publish(diagnosticEvent);
        try
        {
            if (Project(diagnosticEvent) is { } e) _observe(e);
        }
        catch (Exception) { /* Observability must not interrupt a runtime action or Bluetooth callback. */ }
    }

    private static CaptureEvent? Project(DiagnosticEvent d)
    {
        // All of these are local observations, not packets. A diagnostic ID, menu
        // request ID or projection session ID is not a transport connection or byte reference.
        CaptureEvent Entry(string layer, string name, string detail, string origin = Local) =>
            new(d.Timestamp, "internal", layer, name, detail, Origin: origin);

        return (d.Source, d.EventType) switch
        {
            ("runtime", "controller-action") when d.Trigger is nameof(ControllerAction.BluetoothPairingContinue)
                or nameof(ControllerAction.BluetoothPairingFailed) =>
                Entry("runtime", "runtime_control", $"action={d.Trigger} scope=dialog"),
            ("runtime", "controller-action") when d.Trigger is nameof(ControllerAction.AaidriveConnected)
                or nameof(ControllerAction.AaidriveDisconnected) =>
                Entry("runtime", "runtime_control", $"action={d.Trigger} scope=catalog", Lab),
            ("runtime", "controller-action") when d.Trigger is nameof(ControllerAction.RotateClockwise)
                or nameof(ControllerAction.RotateCounterClockwise) or nameof(ControllerAction.Press)
                or nameof(ControllerAction.Back) or nameof(ControllerAction.Menu) or nameof(ControllerAction.Media)
                or nameof(ControllerAction.Com) or nameof(ControllerAction.Option) or nameof(ControllerAction.Left)
                or nameof(ControllerAction.Right) => Entry("ui", "ui_input", $"action={d.Trigger}"),

            ("runtime", "navigation-transition") when KnownScreen(d.StateBefore) && KnownScreen(d.StateAfter)
                && d.StateBefore != d.StateAfter =>
                Entry("runtime", "screen_changed", $"from={d.StateBefore} to={d.StateAfter}"),
            ("runtime", "selection-changed") => Entry("runtime", "selection_changed", "scope=screen"),
            ("runtime", "bt-pairing-started") => Entry("runtime", "bt_dialog_started", "scope=dialog"),
            ("runtime", "bt-paired") => Entry("runtime", "bt_dialog_completed", "scope=dialog"),
            ("runtime", "bt-pairing-failed") => Entry("runtime", "bt_dialog_failed", "scope=dialog"),
            ("runtime", "bt-pairing-cancelled") => Entry("runtime", "bt_dialog_cancelled", "scope=dialog"),
            ("runtime", "aaidrive-catalog") when d.StateAfter is "lab" or "aaidrive" =>
                Entry("runtime", "lab_catalog_changed", $"catalog={d.StateAfter}", Lab),
            ("runtime", "phone-am-catalog") when d.Trigger == "fixture/projection" =>
                Entry("runtime", "catalog_projected", "source=fixture", Lab),
            ("runtime", "music-now-playing") when d.Trigger == "local/projection" =>
                Entry("runtime", "music_projected", "source=local", Local),

            // Only acl-connected originates in a positive bluetoothctl info poll.
            // No Device1 change signal, pairing/trust confirmation or device identity is conveyed.
            ("bluetooth", "bt-connect-step") when d.StateAfter == "acl-connected" =>
                Entry("bluez", "device_connected_observed", "Connected=yes method=poll", "bluez-host/bluetoothctl"),
            ("bluetooth", "bt-connect-step") when d.StateAfter == "lab-tcp" =>
                Entry("runtime", "lab_tcp_started", "source=lab-tcp", Lab),

            // The relay does not identify the physical bearer. A projection update
            // can be caused by session progress alone, not necessarily new menu or music data.
            ("runtime", "phone-menu-input" or "phone-menu-idle" or "phone-menu-disconnected")
                when d.Trigger is "lab-tcp" or "bluez-bridge" =>
                Entry("runtime", "session_projection", d.EventType switch
                {
                    "phone-menu-input" => "state=updated",
                    "phone-menu-idle" => "state=cleared-idle",
                    _ => "state=cleared-session-ended"
                }, d.Trigger == "lab-tcp" ? "projection/lab-tcp" : "projection/remote-bridge"),
            ("lab-menu", "lab-menu-registered" or "lab-menu-disconnected" or "lab-menu-input-sent"
                or "lab-menu-input-answered" or "lab-menu-reply-timeout" or "lab-menu-screen") =>
                Entry("lab-menu", d.EventType, "scope=lab-websocket", Lab),
            _ => null
        };
    }

    private static bool KnownScreen(string? id) => id is "lab.menu" or ScreenIds.HomeTiles or ScreenIds.MediaSources
        or ScreenIds.MediaNowPlaying or ScreenIds.MediaFmStations or ScreenIds.MediaDevices or ScreenIds.Communication
        or ScreenIds.SpotifyRoot or ScreenIds.SpotifyNowPlaying or ScreenIds.SpotifyApps or ScreenIds.SpotifyBrowse
        or ScreenIds.SpotifyActions or ScreenIds.SpotifyShuffle or ScreenIds.YoutubeNowPlaying or ScreenIds.YoutubeBrowse
        or ScreenIds.BluetoothMedia or ScreenIds.BluetoothMediaDevices or ScreenIds.BluetoothConnecting
        or ScreenIds.BluetoothNewDeviceHint or ScreenIds.PhoneApp;
}
