using System.Net.Sockets;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Evidence;
using iDriveSim.Hosting.Tracing;
using iDriveSim.Transport.Abstractions;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.Hosting;

public enum RfcommScenarioMode
{
    Loopback,
    BlueZHost
}

public sealed class RfcommSessionScenario
{
    public async Task<BclSessionRunnerResult> RunLoopbackAsync(
        CancellationToken cancellationToken = default,
        bool consoleTrace = false,
        SasVerifyMode sasVerifyMode = SasVerifyMode.AcceptAny,
        SessionEventLog? eventLog = null,
        RhmiCapabilitiesSource capabilitiesSource = RhmiCapabilitiesSource.FieldB3,
        string? cdsProfilePath = null,
        bool requirePeerBclEtch = false,
        bool? f20MusicSpine = null,
        byte[]? sasChallenge = null)
    {
        await using var bridge = new LoopbackTcpBridge();
        bridge.Start();

        var runnerTask = Task.Run(async () =>
        {
            await using var hu = await bridge.AcceptHuConnectionAsync(cancellationToken).ConfigureAwait(false);
            var sink = consoleTrace
                ? (ITraceSink)new CompositeTraceSink(new ConsoleTraceSink(), new InMemoryTraceSink())
                : new InMemoryTraceSink();
            var runner = new BclSessionRunner(new BclSessionRunnerOptions
            {
                ReadyTimeout = TimeSpan.FromSeconds(10),
                StopWhenActive = true,
                SasVerifyMode = sasVerifyMode,
                CapabilitiesSource = capabilitiesSource,
                CdsProfilePath = cdsProfilePath,
                RequirePeerBclEtch = requirePeerBclEtch,
                F20MusicSpine = f20MusicSpine,
                EventLog = eventLog,
                SasChallenge = sasChallenge,
            }, sink);
            return await runner.RunAsync(hu, "loopback-tcp", cancellationToken).ConfigureAwait(false);
        }, cancellationToken);

        // Synthetic phone over the phone side of the bridge
        using var phone = await bridge.AcceptPhoneClientAsync(cancellationToken).ConfigureAwait(false);
        await using var stream = phone.GetStream();
        var enc = new BclEncoder();
        await stream.WriteAsync(enc.EncodeInitMagic(), cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

        // Read HU handshake
        var buf = new byte[256];
        var n = await stream.ReadAsync(buf, cancellationToken).ConfigureAwait(false);
        if (n <= 0)
        {
            throw new InvalidOperationException("phone got no HU handshake");
        }

        var phoneHs = new BclHandshakePayload(5, 1, 0x4000,
            EvidenceMetadata.Hypothesis("loopback-phone", 0.5, "synthetic"));
        await stream.WriteAsync(enc.EncodeHandshake(phoneHs), cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);

        return await runnerTask.ConfigureAwait(false);
    }

    public async Task<BclSessionRunnerResult> RunBlueZHostAsync(
        BlueZHostOptions? options = null,
        TimeSpan? timeout = null,
        bool consoleTrace = true,
        SasVerifyMode sasVerifyMode = SasVerifyMode.AcceptAny,
        SessionEventLog? eventLog = null,
        RhmiCapabilitiesSource capabilitiesSource = RhmiCapabilitiesSource.FieldB3,
        string? cdsProfilePath = null,
        bool requirePeerBclEtch = false,
        bool? f20MusicSpine = null,
        byte[]? sasChallenge = null,
        CancellationToken cancellationToken = default)
    {
        options ??= new BlueZHostOptions();
        await using var controller = new BlueZHostBridgeController(options);
        await controller.EnsureForwardAsync(cancellationToken).ConfigureAwait(false);

        var tcp = await controller.ConnectLocalAsync(cancellationToken).ConfigureAwait(false);
        await using var conn = new TcpBridgeConnection(
            tcp,
            new TransportEndpoint(TransportKind.BlueZRfcomm, "bluez-ssh-bridge", "127.0.0.1", options.TcpPort),
            new TransportEndpoint(TransportKind.BlueZRfcomm, "host-rfcomm", options.AdapterAddress, options.RfcommChannel));

        ITraceSink sink = consoleTrace
            ? new CompositeTraceSink(new ConsoleTraceSink(), new InMemoryTraceSink())
            : new InMemoryTraceSink();

        var runner = new BclSessionRunner(new BclSessionRunnerOptions
        {
            ReadyTimeout = timeout ?? TimeSpan.FromSeconds(60),
            // Stay up after Active so MyBMW WD/SP/KNOCK/OPEN can continue (Dummy f20).
            // Lab TCP smoke sets StopWhenActive via loopback path / short timeout kill.
            StopWhenActive = false,
            SasVerifyMode = sasVerifyMode,
            CapabilitiesSource = capabilitiesSource,
            CdsProfilePath = cdsProfilePath,
            RequirePeerBclEtch = requirePeerBclEtch,
            F20MusicSpine = f20MusicSpine,
            EventLog = eventLog,
            SasChallenge = sasChallenge,
        }, sink);

        return await runner.RunAsync(conn, "bluez-host-bridge", cancellationToken).ConfigureAwait(false);
    }
}
