using iDriveSim.Core.Evidence;

namespace iDriveSim.Bcl;

public enum BclSessionState
{
    WaitInit,
    WaitHandshake,
    Active,
    Faulted
}

/// <summary>
/// Minimal HU-side BCL session logic for MVP (INIT → HS response).
/// Etch/SAS beyond DATAACK/OPEN stubs are NOT fully implemented.
/// </summary>
public sealed class BclSessionHandler
{
    private readonly BclDecoder _decoder = new();
    private readonly BclEncoder _encoder = new();
    private readonly BclHandshakePayload _huProfile;
    private readonly List<byte[]> _outbound = new();

    public BclSessionHandler(BclHandshakePayload? huProfile = null)
    {
        _huProfile = huProfile ?? BclHandshakePayload.F20Measured();
        State = BclSessionState.WaitInit;
        Evidence = _huProfile.Evidence;
    }

    public BclSessionState State { get; private set; }
    public EvidenceMetadata Evidence { get; }
    public BclHandshakePayload? PeerHandshake { get; private set; }
    public IReadOnlyList<byte[]> Outbound => _outbound;
    public int FramesReceived { get; private set; }

    public IReadOnlyList<BclFrame> Ingest(ReadOnlySpan<byte> data)
    {
        var feed = _decoder.FeedDetailed(data);
        if (feed.Error is not null)
        {
            State = BclSessionState.Faulted;
        }

        if (feed.SessionInits > 0 && State == BclSessionState.WaitInit)
        {
            // Phone INIT observed → HU answers with HANDSHAKE (MEASURED field behaviour).
            _outbound.Add(_encoder.EncodeHandshake(_huProfile));
            State = BclSessionState.WaitHandshake;
        }

        foreach (var frame in feed.Frames)
        {
            FramesReceived++;
            HandleFrame(frame);
        }

        return feed.Frames;
    }

    public byte[]? DequeueOutbound()
    {
        if (_outbound.Count == 0)
        {
            return null;
        }

        var bytes = _outbound[0];
        _outbound.RemoveAt(0);
        return bytes;
    }

    public IReadOnlyList<byte[]> DrainOutbound()
    {
        var copy = _outbound.ToList();
        _outbound.Clear();
        return copy;
    }

    private void HandleFrame(BclFrame frame)
    {
        switch (frame.Command)
        {
            case BclCommand.Handshake:
                if (BclHandshakePayload.TryParse(frame.Payload, out var hs, out _))
                {
                    PeerHandshake = hs;
                    if (State == BclSessionState.WaitHandshake)
                    {
                        State = BclSessionState.Active;
                    }
                }
                break;
            case BclCommand.SelectProto:
            case BclCommand.Knock:
            case BclCommand.Open:
                State = BclSessionState.Active;
                _outbound.Add(_encoder.EncodeDataAck(8 + frame.Payload.Length));
                break;
            case BclCommand.Data:
                if (State != BclSessionState.Faulted)
                {
                    State = BclSessionState.Active;
                }
                _outbound.Add(_encoder.EncodeDataAck(8 + frame.Payload.Length));
                break;
            case BclCommand.DataAck:
            case BclCommand.Ack:
            case BclCommand.Close:
            case BclCommand.Hangup:
            case BclCommand.Launch:
            case BclCommand.Broadcast:
            case BclCommand.Register:
                break;
            case BclCommand.Unknown:
                break;
        }
    }
}
