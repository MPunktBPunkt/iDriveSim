using iDriveSim.Bcl;
using iDriveSim.Core.Events;
using iDriveSim.Core.Session;
using iDriveSim.Core.State;
using iDriveSim.Transport.InMemory;

namespace iDriveSim.Hosting;

public sealed class BclInMemoryScenarioResult
{
    public required string SessionId { get; init; }
    public required HuState FinalHuState { get; init; }
    public required BclSessionState BclState { get; init; }
    public required int HuFrames { get; init; }
    public required int OutboundChunks { get; init; }
    public BclHandshakePayload? PeerHandshake { get; init; }
}

/// <summary>
/// Phone-like peer sends INIT + HANDSHAKE over in-memory duplex; HU answers.
/// </summary>
public sealed class BclInMemoryScenario
{
    public async Task<BclInMemoryScenarioResult> RunAsync(CancellationToken cancellationToken = default)
    {
        var sessions = new SessionManager();
        var session = sessions.Create();
        session.MarkConnecting("inmemory");

        var sm = new HuStateMachine();
        sm.Reset("scenario");
        sm.Publish(new BluetoothBecameDiscoverable(DateTimeOffset.UtcNow, session.Id, "scenario"));
        sm.Publish(new BluetoothPeerConnected(DateTimeOffset.UtcNow, session.Id, "scenario"));
        sm.Publish(new SessionNegotiationStarted(DateTimeOffset.UtcNow, session.Id, "scenario"));

        var (huConn, phoneConn) = InMemoryTransportConnection.CreatePair(session.Id);
        await using var _hu = huConn;
        await using var _phone = phoneConn;

        var hu = new BclSessionHandler(BclHandshakePayload.F20Measured());
        var encoder = new BclEncoder();

        session.MarkNegotiating();

        // Phone → HU: INIT magic
        await phoneConn.WriteAsync(encoder.EncodeInitMagic(), cancellationToken).ConfigureAwait(false);

        // Drain HU inbound once
        var buffer = new byte[4096];
        var n = await huConn.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (n > 0)
        {
            hu.Ingest(buffer.AsSpan(0, n));
        }

        // Flush HU handshake to phone
        var outbound = 0;
        foreach (var chunk in hu.DrainOutbound())
        {
            outbound++;
            await huConn.WriteAsync(chunk, cancellationToken).ConfigureAwait(false);
        }

        // Phone reads HU handshake and sends its own HANDSHAKE (lab phone behaviour)
        n = await phoneConn.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        _ = n;
        var phoneHs = new BclHandshakePayload(5, 1, 0x4000,
            iDriveSim.Core.Evidence.EvidenceMetadata.Hypothesis("lab-phone", 0.5, "synthetic phone HS"));
        await phoneConn.WriteAsync(encoder.EncodeHandshake(phoneHs), cancellationToken).ConfigureAwait(false);

        n = await huConn.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
        if (n > 0)
        {
            hu.Ingest(buffer.AsSpan(0, n));
        }

        if (hu.State == BclSessionState.Active)
        {
            session.MarkReady();
            sm.Publish(new BclSessionReady(DateTimeOffset.UtcNow, session.Id, "scenario"));
        }

        return new BclInMemoryScenarioResult
        {
            SessionId = session.Id,
            FinalHuState = sm.Current,
            BclState = hu.State,
            HuFrames = hu.FramesReceived,
            OutboundChunks = outbound,
            PeerHandshake = hu.PeerHandshake
        };
    }
}
