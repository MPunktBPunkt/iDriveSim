using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;
using iDriveSim.Transport.Abstractions;

namespace iDriveSim.Transport.BlueZ;

public sealed class BlueZTransportFactory : ITransportFactory
{
    private readonly BlueZHostOptions _options;

    public BlueZTransportFactory(BlueZHostOptions? options = null)
    {
        _options = options ?? new BlueZHostOptions();
    }

    public TransportKind Kind => TransportKind.BlueZRfcomm;

    public ITransportListener CreateListener(TransportEndpoint endpoint) =>
        new BlueZRfcommListener(endpoint, _options);

    public Task<ITransportConnection> ConnectAsync(TransportEndpoint endpoint, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("RFCOMM client connect (phone role) is out of MVP HU path.");
}

public sealed class BlueZRfcommListener : ITransportListener
{
    private readonly BlueZHostOptions _options;
    private BlueZHostBridgeController? _controller;

    public BlueZRfcommListener(TransportEndpoint endpoint, BlueZHostOptions? options = null)
    {
        _options = options ?? new BlueZHostOptions();
        Endpoint = endpoint.Kind == TransportKind.BlueZRfcomm
            ? endpoint
            : endpoint with { Kind = TransportKind.BlueZRfcomm };
    }

    public TransportEndpoint Endpoint { get; }
    public bool IsListening { get; private set; }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        _controller = new BlueZHostBridgeController(_options);
        await _controller.EnsureForwardAsync(cancellationToken).ConfigureAwait(false);
        IsListening = true;
    }

    public Task StopAsync(CancellationToken cancellationToken = default)
    {
        IsListening = false;
        return Task.CompletedTask;
    }

    public async Task<ITransportConnection> AcceptAsync(CancellationToken cancellationToken = default)
    {
        if (_controller is null || !IsListening)
        {
            throw new InvalidOperationException("BlueZ listener not started");
        }

        // Connect as TCP client to host bridge; bridge then accepts RFCOMM from phone.
        var tcp = await _controller.ConnectLocalAsync(cancellationToken).ConfigureAwait(false);
        var local = new TransportEndpoint(TransportKind.BlueZRfcomm, "bluez-ssh-bridge", "127.0.0.1", _options.TcpPort);
        var remote = new TransportEndpoint(TransportKind.BlueZRfcomm, "host-rfcomm", _options.AdapterAddress, _options.RfcommChannel);
        return new TcpBridgeConnection(tcp, local, remote);
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync().ConfigureAwait(false);
        if (_controller is not null)
        {
            await _controller.DisposeAsync().ConfigureAwait(false);
        }
    }
}

public sealed class BlueZTransportDoctor : ITransportDoctor
{
    private readonly BlueZHostOptions _options;

    public BlueZTransportDoctor(BlueZHostOptions? options = null)
    {
        _options = options ?? new BlueZHostOptions();
    }

    public TransportKind Kind => TransportKind.BlueZRfcomm;

    public async Task ProbeAsync(DoctorReport report, CancellationToken cancellationToken = default)
    {
        var native = NativeBluetoothProbe.IsAfBluetoothAvailable(out var nativeDetail);
        report.Add(new DoctorFinding(
            "bt.native.af",
            native ? DoctorSeverity.Ok : DoctorSeverity.Warning,
            "Native AF_BLUETOOTH in this namespace",
            nativeDetail,
            native ? null : "Expected in unprivileged LXC — use SSH BlueZ host bridge (HOST_BT pattern)"));

        var sysBt = "/sys/class/bluetooth";
        if (Directory.Exists(sysBt))
        {
            var hcis = Directory.GetDirectories(sysBt).Select(Path.GetFileName).Where(x => x is not null).ToList();
            report.Add(new DoctorFinding(
                "bt.hci.sysfs",
                hcis.Count > 0 ? DoctorSeverity.Info : DoctorSeverity.Warning,
                "HCI adapters (sysfs, may be non-functional in LXC)",
                hcis.Count > 0 ? string.Join(", ", hcis!) : "none",
                "sysfs visibility ≠ usable AF_BLUETOOTH"));
        }

        var bluetoothctl = FindOnPath("bluetoothctl");
        report.Add(new DoctorFinding(
            "bt.bluez.userspace",
            bluetoothctl is not null ? DoctorSeverity.Ok : DoctorSeverity.Warning,
            "BlueZ userspace on this host",
            bluetoothctl is not null ? bluetoothctl : "bluetoothctl not found",
            null));

        await using var controller = new BlueZHostBridgeController(_options);
        await controller.ProbeAsync(report, cancellationToken).ConfigureAwait(false);

        report.Add(new DoctorFinding(
            "bt.adapter.shared",
            DoctorSeverity.Warning,
            "Shared radio caution",
            $"iDriveSim prefers adapter {_options.AdapterAddress}; other labs may use sibling controllers",
            "Do not stop bt-analyzer phone adapter C0:B8:83:34:F4:62"));

        _ = EvidenceMetadata.Measured("bt-analyzer docs/HOST_BT.md", 1.0, "SSH BlueZ host oracle");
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
