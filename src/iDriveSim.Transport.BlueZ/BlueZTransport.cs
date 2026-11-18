using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;
using iDriveSim.Transport.Abstractions;

namespace iDriveSim.Transport.BlueZ;

/// <summary>
/// BlueZ RFCOMM/SDP transport scaffold. Live sockets require bluez userspace + capabilities.
/// </summary>
public sealed class BlueZTransportFactory : ITransportFactory
{
    public TransportKind Kind => TransportKind.BlueZRfcomm;

    public ITransportListener CreateListener(TransportEndpoint endpoint) =>
        new BlueZRfcommListener(endpoint);

    public Task<ITransportConnection> ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException(
            "BlueZ RFCOMM client connect is not implemented yet. Install bluez and use doctor to verify HCI.");
}

public sealed class BlueZRfcommListener : ITransportListener
{
    public BlueZRfcommListener(TransportEndpoint endpoint)
    {
        Endpoint = endpoint.Kind == TransportKind.BlueZRfcomm
            ? endpoint
            : endpoint with { Kind = TransportKind.BlueZRfcomm };
    }

    public TransportEndpoint Endpoint { get; }
    public bool IsListening { get; private set; }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        IsListening = true;
        // Actual bind deferred until BlueZ userspace is available.
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        IsListening = false;
        return Task.CompletedTask;
    }

    public Task<ITransportConnection> AcceptAsync(CancellationToken cancellationToken = default) =>
        throw new NotImplementedException(
            "BlueZ RFCOMM AcceptAsync requires bluez + RFCOMM listen implementation (pending).");

    public ValueTask DisposeAsync() => new(StopAsync());
}

public sealed class BlueZTransportDoctor : ITransportDoctor
{
    public TransportKind Kind => TransportKind.BlueZRfcomm;

    public Task ProbeAsync(DoctorReport report, CancellationToken cancellationToken = default)
    {
        var sysBt = "/sys/class/bluetooth";
        if (Directory.Exists(sysBt))
        {
            var hcis = Directory.GetDirectories(sysBt).Select(Path.GetFileName).Where(x => x is not null).ToList();
            report.Add(new DoctorFinding(
                "bt.hci.sysfs",
                hcis.Count > 0 ? DoctorSeverity.Ok : DoctorSeverity.Warning,
                "HCI adapters (sysfs)",
                hcis.Count > 0 ? string.Join(", ", hcis) : "no hci* under /sys/class/bluetooth",
                hcis.Count == 0 ? "Pass through a BT adapter or load hci_vhci" : null));
        }
        else
        {
            report.Add(new DoctorFinding(
                "bt.hci.sysfs",
                DoctorSeverity.Error,
                "Bluetooth sysfs missing",
                "/sys/class/bluetooth not present",
                "Enable Bluetooth in the container/VM"));
        }

        var bluetoothctl = FindOnPath("bluetoothctl");
        var btmgmt = FindOnPath("btmgmt");
        if (bluetoothctl is null && btmgmt is null)
        {
            report.Add(new DoctorFinding(
                "bt.bluez.userspace",
                DoctorSeverity.Warning,
                "BlueZ userspace missing",
                "bluetoothctl/btmgmt not found — kernel HCI may still be visible",
                "sudo apt install bluez bluez-tools libbluetooth-dev (when sudo available)"));
        }
        else
        {
            report.Add(new DoctorFinding(
                "bt.bluez.userspace",
                DoctorSeverity.Ok,
                "BlueZ userspace present",
                $"bluetoothctl={bluetoothctl ?? "no"} btmgmt={btmgmt ?? "no"}"));
        }

        report.Add(new DoctorFinding(
            "bt.rfcomm.impl",
            DoctorSeverity.Info,
            "RFCOMM transport implementation",
            "Scaffold only — Accept/Connect not live yet",
            "Complete BlueZ RFCOMM listener after bluez install"));

        report.Add(new DoctorFinding(
            "bt.adapter.shared",
            DoctorSeverity.Warning,
            "Shared host adapter risk",
            "Intel 9260 HCI may be shared with bt-analyzer lab sessions",
            "Prefer a dedicated USB BT dongle for iDriveSim"));

        _ = EvidenceMetadata.Measured("environment-inventory", 0.9, "HCI sysfs probe");
        return Task.CompletedTask;
    }

    private static string? FindOnPath(string name)
    {
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries);
        foreach (var dir in paths)
        {
            var candidate = Path.Combine(dir, name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }
}
