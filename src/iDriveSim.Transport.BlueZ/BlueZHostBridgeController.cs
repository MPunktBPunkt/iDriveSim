using System.Diagnostics;
using System.Net.Sockets;
using iDriveSim.Core.Diagnostics;

namespace iDriveSim.Transport.BlueZ;

/// <summary>
/// Deploys/starts the host RFCOMM bridge and opens an SSH local port forward.
/// </summary>
public sealed class BlueZHostBridgeController : IAsyncDisposable
{
    private readonly BlueZHostOptions _options;
    private Process? _forward;
    private bool _disposed;

    public BlueZHostBridgeController(BlueZHostOptions? options = null)
    {
        _options = options ?? new BlueZHostOptions();
    }

    public BlueZHostOptions Options => _options;

    public async Task DeployAsync(CancellationToken cancellationToken = default)
    {
        var localScript = FindBridgeScript();
        var (mkdirCode, _, mkdirErr) = await SshProcess.RunAsync(
            _options.SshTarget,
            $"mkdir -p {_options.RemoteDir}",
            cancellationToken).ConfigureAwait(false);
        if (mkdirCode != 0)
        {
            throw new InvalidOperationException($"ssh mkdir failed: {mkdirErr}");
        }

        await SshProcess.ScpAsync(
            _options.SshTarget,
            localScript,
            $"{_options.RemoteDir}/bt_host_rfcomm_bridge.py",
            cancellationToken).ConfigureAwait(false);

        var unit = $"""
            [Unit]
            Description=iDriveSim RFCOMM TCP bridge
            After=bluetooth.service
            Wants=bluetooth.service

            [Service]
            Type=simple
            ExecStart=/usr/bin/python3 {_options.RemoteDir}/bt_host_rfcomm_bridge.py --adapter {_options.AdapterAddress} --channel {_options.RfcommChannel} --tcp-host 127.0.0.1 --tcp-port {_options.TcpPort} --phone-tcp-port {_options.PhoneTcpPort} --sdp
            Restart=on-failure
            RestartSec=2

            [Install]
            WantedBy=multi-user.target
            """;

        var remote = $"cat > /etc/systemd/system/idrivesim-rfcomm-bridge.service <<'EOF'\n{unit}\nEOF\n"
                     + "systemctl daemon-reload && systemctl enable idrivesim-rfcomm-bridge.service "
                     + "&& systemctl restart idrivesim-rfcomm-bridge.service "
                     + "&& systemctl is-active idrivesim-rfcomm-bridge.service";
        var (code, stdout, stderr) = await SshProcess.RunAsync(_options.SshTarget, remote, cancellationToken, 60_000)
            .ConfigureAwait(false);
        if (code != 0)
        {
            throw new InvalidOperationException($"bridge deploy failed: {stderr}\n{stdout}");
        }
    }

    public async Task EnsureForwardAsync(CancellationToken cancellationToken = default)
    {
        // Ensure remote service is up
        var (code, stdout, stderr) = await SshProcess.RunAsync(
            _options.SshTarget,
            "systemctl is-active idrivesim-rfcomm-bridge.service || systemctl start idrivesim-rfcomm-bridge.service; systemctl is-active idrivesim-rfcomm-bridge.service",
            cancellationToken).ConfigureAwait(false);
        if (code != 0 || !(stdout.Contains("active", StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"bridge service not active: {stdout} {stderr}");
        }

        if (_forward is { HasExited: false })
        {
            return;
        }

        // Reuse an existing local listener (e.g. leftover ssh -L) instead of failing.
        if (await IsLocalPortOpenAsync(_options.TcpPort, cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        _forward?.Dispose();
        _forward = SshProcess.StartLocalForward(_options.SshTarget, _options.TcpPort, _options.TcpPort);
        // Give forward a moment; fail fast if process exits
        await Task.Delay(400, cancellationToken).ConfigureAwait(false);
        if (_forward.HasExited)
        {
            var err = await _forward.StandardError.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException($"ssh port forward exited: {err}");
        }
    }

    private static Task<bool> IsLocalPortOpenAsync(int port, CancellationToken cancellationToken)
    {
        // True when something already listens locally (do not Connect — that would grab a bridge session).
        try
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, port);
            listener.Start();
            listener.Stop();
            return Task.FromResult(false);
        }
        catch (System.Net.Sockets.SocketException)
        {
            return Task.FromResult(true);
        }
    }

    public async Task<TcpClient> ConnectLocalAsync(CancellationToken cancellationToken = default)
    {
        await EnsureForwardAsync(cancellationToken).ConfigureAwait(false);
        var client = new TcpClient();
        await client.ConnectAsync("127.0.0.1", _options.TcpPort, cancellationToken).ConfigureAwait(false);
        return client;
    }

    public async Task ProbeAsync(DoctorReport report, CancellationToken cancellationToken = default)
    {
        var (code, stdout, stderr) = await SshProcess.RunAsync(_options.SshTarget, "true", cancellationToken, 8_000)
            .ConfigureAwait(false);
        report.Add(new DoctorFinding(
            "bt.host.ssh",
            code == 0 ? DoctorSeverity.Ok : DoctorSeverity.Error,
            "BlueZ host SSH",
            code == 0 ? $"reachable {_options.SshTarget}" : $"unreachable {_options.SshTarget}: {stderr}",
            code == 0 ? null : "Check SSH key BatchMode to Proxmox host"));

        if (code != 0)
        {
            return;
        }

        var show = await SshProcess.RunAsync(_options.SshTarget, "bluetoothctl list; bluetoothctl show | head -40", cancellationToken)
            .ConfigureAwait(false);
        report.Add(new DoctorFinding(
            "bt.host.adapters",
            show.ExitCode == 0 ? DoctorSeverity.Ok : DoctorSeverity.Warning,
            "Host BlueZ adapters",
            string.IsNullOrWhiteSpace(show.StdOut) ? show.StdErr : show.StdOut.Trim(),
            null));

        var svc = await SshProcess.RunAsync(
            _options.SshTarget,
            "systemctl is-active idrivesim-rfcomm-bridge.service 2>/dev/null || echo absent",
            cancellationToken).ConfigureAwait(false);
        var state = svc.StdOut.Trim();
        report.Add(new DoctorFinding(
            "bt.host.bridge",
            state == "active" ? DoctorSeverity.Ok : DoctorSeverity.Info,
            "iDriveSim RFCOMM bridge service",
            $"state={state}; adapter={_options.AdapterAddress}; ch={_options.RfcommChannel}; tcp={_options.TcpPort}",
            state == "active" ? null : "Run: idrivesim bluez deploy"));
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_forward is not null)
        {
            try
            {
                if (!_forward.HasExited)
                {
                    _forward.Kill(entireProcessTree: true);
                }
            }
            catch { /* ignore */ }

            _forward.Dispose();
        }

        await Task.CompletedTask;
    }

    private static string FindBridgeScript()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "scripts", "bt_host_rfcomm_bridge.py"),
            Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, "scripts", "bt_host_rfcomm_bridge.py")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "scripts", "bt_host_rfcomm_bridge.py")),
        };
        foreach (var c in candidates)
        {
            if (File.Exists(c))
            {
                return c;
            }
        }

        throw new FileNotFoundException("bt_host_rfcomm_bridge.py not found (run from repo root or deploy scripts/)");
    }
}
