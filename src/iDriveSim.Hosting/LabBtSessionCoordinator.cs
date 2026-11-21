using System.Net.Sockets;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Transport.Abstractions;
using iDriveSim.Transport.BlueZ;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace iDriveSim.Hosting;

/// <summary>
/// Real BT path: ensure RFCOMM bridge + BCL listen in-process, ACL-connect peer, wait for BCL Active,
/// then complete HuRuntime pairing and project AM/RHMI into the preview.
/// </summary>
public sealed class LabBtSessionCoordinator : IBluetoothPairingBackend, IAsyncDisposable
{
    private readonly IServiceProvider _services;
    private readonly LabPeerCatalog _peers;
    private readonly BlueZHostOptions _blueZOptions;
    private readonly ILogger _log;
    private readonly object _gate = new();

    private int _generation;
    private CancellationTokenSource? _connectCts;
    private CancellationTokenSource? _listenCts;
    private Task? _listenTask;
    private BlueZHostBridgeController? _controller;
    private volatile bool _bclActive;
    private volatile int _amRegisterAppSeen;
    private volatile int _rhmiSetDataSeen;
    private EtchSasStub? _latestEtch;

    public LabBtSessionCoordinator(
        IServiceProvider services,
        LabPeerCatalog? peers = null,
        BlueZHostOptions? blueZOptions = null,
        ILogger<LabBtSessionCoordinator>? logger = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _peers = peers ?? new LabPeerCatalog();
        _blueZOptions = blueZOptions ?? new BlueZHostOptions();
        _log = logger ?? NullLogger<LabBtSessionCoordinator>.Instance;
    }

    public bool IsEnabled => LabBtOptions.IsRealBtEnabled;

    private HuRuntime Runtime =>
        (HuRuntime)(_services.GetService(typeof(HuRuntime))
                    ?? throw new InvalidOperationException("HuRuntime not registered"));

    public void BeginConnect(string peerId, string peerLabel)
    {
        if (!IsEnabled)
        {
            return;
        }

        CancelConnect();
        var gen = Interlocked.Increment(ref _generation);
        var cts = new CancellationTokenSource();
        lock (_gate)
        {
            _connectCts = cts;
        }

        _ = Task.Run(() => RunConnectAsync(gen, peerId, peerLabel, cts.Token), cts.Token);
    }

    /// <summary>
    /// Keep BCL listen armed so phone SPP can complete without an HU→phone ACL Press first.
    /// </summary>
    public Task EnsureListeningAsync(CancellationToken cancellationToken = default) =>
        EnsureListenAsync(cancellationToken);

    public void CancelConnect()
    {
        Interlocked.Increment(ref _generation);
        CancellationTokenSource? cts;
        lock (_gate)
        {
            cts = _connectCts;
            _connectCts = null;
        }

        try
        {
            cts?.Cancel();
        }
        catch
        {
            // ignore
        }

        cts?.Dispose();
    }

    private async Task RunConnectAsync(
        int generation,
        string peerId,
        string peerLabel,
        CancellationToken cancellationToken)
    {
        try
        {
            _log.LogInformation("Real BT connect start peer={PeerId} label={Label}", peerId, peerLabel);
            var entry = _peers.FindById(peerId);
            var useLabTcp = LabBtOptions.ForceLabPhoneTcp
                || string.Equals(entry?.ConnectMode, "tcp-fake", StringComparison.OrdinalIgnoreCase)
                || string.Equals(peerId, FakeMediaSourceProvider.BtAnalyzerPhoneId, StringComparison.Ordinal);

            await EnsureListenAsync(cancellationToken).ConfigureAwait(false);
            await Task.Delay(400, cancellationToken).ConfigureAwait(false);

            var controller = await GetControllerAsync(cancellationToken).ConfigureAwait(false);
            var aclUp = false;
            string? bdaddr = null;

            if (useLabTcp)
            {
                _log.LogInformation(
                    "Lab phone TCP: spawning bt_host_fake_phone → :{Port}",
                    _blueZOptions.PhoneTcpPort);
                await SpawnLabFakePhoneAsync(cancellationToken).ConfigureAwait(false);
                aclUp = true; // synthetic peer — no BlueZ ACL required
            }
            else
            {
                bdaddr = await ResolveBdaddrAsync(peerId, cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(bdaddr))
                {
                    throw new InvalidOperationException(
                        $"No BDADDR for {peerLabel}. Set IDRIVESIM_PEER_ONEPLUS=AA:BB:… or use connectMode tcp-fake.");
                }

                aclUp = await controller.IsDeviceConnectedAsync(bdaddr, cancellationToken).ConfigureAwait(false);
                if (aclUp)
                {
                    _log.LogInformation("ACL already up for {Bdaddr}", bdaddr);
                }
                else
                {
                    _log.LogInformation("ACL connect attempt {Bdaddr} via {Adapter}", bdaddr, _blueZOptions.AdapterAddress);
                    try
                    {
                        await controller.ConnectDeviceAsync(bdaddr, cancellationToken).ConfigureAwait(false);
                        aclUp = true;
                        _log.LogInformation("ACL Connected: yes for {Bdaddr}", bdaddr);
                    }
                    catch (Exception ex)
                    {
                        _log.LogWarning(
                            ex,
                            "HU→phone ACL did not complete — waiting for phone to connect to BMW {Adapter}",
                            _blueZOptions.AdapterAddress);
                    }
                }
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(LabBtOptions.ConnectTimeout);
            var lastAm = -1;
            var lastSet = -1;
            var loggedAcl = aclUp;

            while (!timeoutCts.IsCancellationRequested)
            {
                if (generation != Volatile.Read(ref _generation))
                {
                    return;
                }

                if (!useLabTcp && !aclUp && bdaddr is not null)
                {
                    aclUp = await controller.IsDeviceConnectedAsync(bdaddr, cancellationToken)
                        .ConfigureAwait(false);
                    if (aclUp && !loggedAcl)
                    {
                        loggedAcl = true;
                        _log.LogInformation("ACL Connected: yes (phone-initiated) for {Bdaddr}", bdaddr);
                    }
                }

                if (_amRegisterAppSeen != lastAm || _rhmiSetDataSeen != lastSet)
                {
                    lastAm = _amRegisterAppSeen;
                    lastSet = _rhmiSetDataSeen;
                    _log.LogInformation(
                        "Etch progress peer={PeerId} bclActive={Active} am_reg={AmReg} setData={SetData}",
                        peerId,
                        _bclActive,
                        lastAm,
                        lastSet);
                }

                if (_bclActive)
                {
                    _log.LogInformation(
                        "BCL Active for {PeerId} am_reg={AmReg} setData={SetData}",
                        peerId,
                        _amRegisterAppSeen,
                        _rhmiSetDataSeen);
                    ProjectEtchIfPossible();
                    if (generation != Volatile.Read(ref _generation))
                    {
                        return;
                    }

                    Runtime.Apply(ControllerAction.BluetoothPairingContinue);
                    return;
                }

                await Task.Delay(250, timeoutCts.Token).ConfigureAwait(false);
            }

            throw new TimeoutException(
                $"Timeout after {LabBtOptions.ConnectTimeout.TotalSeconds:0}s waiting for BCL Active "
                + $"(labTcp={useLabTcp} aclUp={aclUp}; am_reg={_amRegisterAppSeen}).");
        }
        catch (OperationCanceledException) when (generation != Volatile.Read(ref _generation)
                                                  || cancellationToken.IsCancellationRequested)
        {
            _log.LogInformation("Real BT connect cancelled peer={PeerId}", peerId);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Real BT connect failed peer={PeerId}", peerId);
            if (generation != Volatile.Read(ref _generation))
            {
                return;
            }

            try
            {
                Runtime.Apply(ControllerAction.BluetoothPairingFailed);
            }
            catch (Exception applyEx)
            {
                _log.LogError(applyEx, "Failed to Apply BluetoothPairingFailed");
            }
        }
    }

    private async Task SpawnLabFakePhoneAsync(CancellationToken cancellationToken)
    {
        var controller = await GetControllerAsync(cancellationToken).ConfigureAwait(false);
        // Ensure script on host (deploy copies bridge; fake phone may already be there).
        // Never pgrep/pkill by script path here — the SSH remote cmdline contains the same
        // string and would kill itself (exit 255).
        var remote =
            $"test -f /opt/idrivesim/bt_host_fake_phone.py || exit 9; "
            + $"nohup python3 /opt/idrivesim/bt_host_fake_phone.py --mode tcp --port {_blueZOptions.PhoneTcpPort} "
            + "--profile pidrive --timeout 60 --hold 25 > /tmp/idrivesim-lab-fake-phone.log 2>&1 & echo started";
        var (code, stdout, stderr) = await controller.RunRemoteAsync(remote, cancellationToken, 20_000)
            .ConfigureAwait(false);
        if (code != 0 || !stdout.Contains("started", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"lab fake phone spawn failed (exit={code}): {stderr}\n{stdout}");
        }

        _log.LogInformation("Lab fake phone started on host :{Port}", _blueZOptions.PhoneTcpPort);
    }

    private async Task<string?> ResolveBdaddrAsync(string peerId, CancellationToken cancellationToken)
    {
        var entry = _peers.FindById(peerId);
        if (entry is null)
        {
            return null;
        }

        var configured = _peers.ResolveConfiguredBdaddr(entry);
        if (!string.IsNullOrWhiteSpace(configured))
        {
            return configured;
        }

        var controller = await GetControllerAsync(cancellationToken).ConfigureAwait(false);
        var devices = await controller.ListDevicesAsync(cancellationToken).ConfigureAwait(false);
        return LabPeerCatalog.MatchBdaddrFromDevicesList(devices, entry.NameMatch ?? entry.Label);
    }

    private async Task EnsureListenAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_listenTask is { IsCompleted: false })
            {
                return;
            }
        }

        await GetControllerAsync(cancellationToken).ConfigureAwait(false);

        var listenCts = new CancellationTokenSource();
        Task listenTask;
        lock (_gate)
        {
            _listenCts?.Cancel();
            _listenCts?.Dispose();
            _listenCts = listenCts;
            _bclActive = false;
            _amRegisterAppSeen = 0;
            _rhmiSetDataSeen = 0;
            _latestEtch = null;
            _listenTask = Task.Run(() => RunListenLoopAsync(listenCts.Token), CancellationToken.None);
            listenTask = _listenTask;
        }

        // Wait until TCP attached or failed fast.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        while (DateTime.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
        {
            if (listenTask.IsCompleted)
            {
                // Propagate listen startup failure.
                await listenTask.ConfigureAwait(false);
                throw new InvalidOperationException("BCL listen task exited before connect");
            }

            // Controller forward is up; runner is blocked on Read — good enough.
            if (_controller is not null)
            {
                await Task.Delay(300, cancellationToken).ConfigureAwait(false);
                return;
            }

            await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task RunListenLoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            var controller = await GetControllerAsync(cancellationToken).ConfigureAwait(false);
            await controller.EnsureForwardAsync(cancellationToken).ConfigureAwait(false);

            while (!cancellationToken.IsCancellationRequested)
            {
                _bclActive = false;
                TcpClient? tcp = null;
                try
                {
                    tcp = await controller.ConnectLocalAsync(cancellationToken).ConfigureAwait(false);
                    await using var conn = new TcpBridgeConnection(
                        tcp,
                        new TransportEndpoint(
                            TransportKind.BlueZRfcomm,
                            "bluez-ssh-bridge",
                            "127.0.0.1",
                            _blueZOptions.TcpPort),
                        new TransportEndpoint(
                            TransportKind.BlueZRfcomm,
                            "host-rfcomm",
                            _blueZOptions.AdapterAddress,
                            _blueZOptions.RfcommChannel));
                    tcp = null; // owned by connection

                    var runner = new BclSessionRunner(new BclSessionRunnerOptions
                    {
                        ReadyTimeout = TimeSpan.FromHours(2),
                        StopWhenActive = false,
                        SasVerifyMode = SasVerifyMode.Observe,
                        CapabilitiesSource = RhmiCapabilitiesSource.FieldB3,
                        OnProgress = OnListenProgress,
                        OnBclActive = OnListenBclActive,
                    });

                    _log.LogInformation(
                        "BCL listen waiting on bridge tcp={Port} adapter={Adapter}",
                        _blueZOptions.TcpPort,
                        _blueZOptions.AdapterAddress);
                    var result = await runner.RunAsync(conn, "bluez-host-bridge-web", cancellationToken)
                        .ConfigureAwait(false);
                    _log.LogInformation(
                        "BCL listen ended state={State} err={Error} bytesIn={BytesIn} bytesOut={BytesOut} frames={Frames}",
                        result.BclState,
                        result.Error,
                        result.BytesIn,
                        result.BytesOut,
                        result.FramesReceived);

                    // Knock-only flaps (56 B DEADBEEF, no INIT) close RFCOMM in ~3–10 s.
                    // Re-arming TCP immediately races the phone reconnect storm → AAIdrive flicker.
                    var knockOnly = result.BclState is BclSessionState.WaitInit or BclSessionState.WaitHandshake
                        && result.BytesIn > 0
                        && result.BytesIn <= 64
                        && result.FramesReceived == 0;
                    var briefActive = result.BclState == BclSessionState.Active
                        && result.BytesIn > 0
                        && result.BytesIn < 8_000;
                    var backoffMs = knockOnly ? 4_000 : briefActive ? 2_500 : 750;
                    if (knockOnly)
                    {
                        _log.LogInformation(
                            "Knock-only session — backing off {Ms}ms before re-listen (phone must INIT)",
                            backoffMs);
                    }

                    await Task.Delay(backoffMs, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "BCL listen iteration failed; retrying");
                    await Task.Delay(1500, cancellationToken).ConfigureAwait(false);
                }
                finally
                {
                    tcp?.Dispose();
                    _bclActive = false;
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // shutdown
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "BCL listen loop crashed");
        }
    }

    private void OnListenBclActive(BclSessionHandler hu)
    {
        _latestEtch = hu.Etch;
        _bclActive = true;
        if (hu.Etch is not null)
        {
            _amRegisterAppSeen = hu.Etch.AmRegisterAppSeen;
            _rhmiSetDataSeen = hu.Etch.RhmiSetDataSeen;
        }

        ProjectEtchIfPossible();
    }

    private void OnListenProgress(BclSessionHandler hu)
    {
        _latestEtch = hu.Etch;
        if (hu.State == BclSessionState.Active)
        {
            _bclActive = true;
        }

        if (hu.Etch is not null)
        {
            _amRegisterAppSeen = hu.Etch.AmRegisterAppSeen;
            _rhmiSetDataSeen = hu.Etch.RhmiSetDataSeen;
            if (hu.Etch.AmRegisterAppSeen > 0 || hu.Etch.RhmiSetDataSeen > 0)
            {
                ProjectEtchIfPossible();
            }
        }
    }

    private void ProjectEtchIfPossible()
    {
        var etch = _latestEtch;
        if (etch?.Behavioral is null)
        {
            return;
        }

        try
        {
            RhmiHuProjection.Project(Runtime, etch.Behavioral);
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "RhmiHuProjection skipped");
        }
    }

    private async Task<BlueZHostBridgeController> GetControllerAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_controller is not null)
            {
                return _controller;
            }
        }

        var controller = new BlueZHostBridgeController(_blueZOptions);
        try
        {
            await controller.EnsureForwardAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // Bridge may not be deployed yet.
            await controller.DeployAsync(cancellationToken).ConfigureAwait(false);
            await controller.EnsureForwardAsync(cancellationToken).ConfigureAwait(false);
        }

        lock (_gate)
        {
            _controller ??= controller;
            return _controller;
        }
    }

    public async ValueTask DisposeAsync()
    {
        CancelConnect();
        CancellationTokenSource? listenCts;
        Task? listenTask;
        BlueZHostBridgeController? controller;
        lock (_gate)
        {
            listenCts = _listenCts;
            listenTask = _listenTask;
            controller = _controller;
            _listenCts = null;
            _listenTask = null;
            _controller = null;
        }

        try
        {
            listenCts?.Cancel();
        }
        catch
        {
            // ignore
        }

        if (listenTask is not null)
        {
            try
            {
                await Task.WhenAny(listenTask, Task.Delay(2000)).ConfigureAwait(false);
            }
            catch
            {
                // ignore
            }
        }

        listenCts?.Dispose();
        if (controller is not null)
        {
            await controller.DisposeAsync().ConfigureAwait(false);
        }
    }
}
