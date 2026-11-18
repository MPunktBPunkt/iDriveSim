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
/// HU-side BCL transport (DummyHuSession f20 subset):
/// INIT → HANDSHAKE; DATAACK; watchdog DATA echo dest=5001.
/// Silent-HU knock envelope is consumed/logged only — never triggers HS
/// (LAB_SILENT_HU_INIT_KNOCK / DummyHuSession._note_knock_envelope).
/// Etch/SAS beyond stubs are NOT implemented.
/// </summary>
public sealed class BclSessionHandler
{
    private readonly BclDecoder _decoder = new();
    private readonly BclEncoder _encoder = new();
    private readonly BclHandshakePayload _huProfile;
    private readonly List<byte[]> _outbound = new();
    private readonly bool _echoWatchdog;
    private readonly bool _sendDataAck;

    public BclSessionHandler(
        BclHandshakePayload? huProfile = null,
        bool echoWatchdog = true,
        bool sendDataAck = true)
    {
        _huProfile = huProfile ?? BclHandshakePayload.F20Measured();
        _echoWatchdog = echoWatchdog;
        _sendDataAck = sendDataAck;
        State = BclSessionState.WaitInit;
        Evidence = _huProfile.Evidence;
    }

    public BclSessionState State { get; private set; }
    public EvidenceMetadata Evidence { get; }
    public BclHandshakePayload? PeerHandshake { get; private set; }
    public IReadOnlyList<byte[]> Outbound => _outbound;
    public int FramesReceived { get; private set; }
    public int KnockEnvelopesSeen { get; private set; }
    public int SessionInitsSeen { get; private set; }
    public int WatchdogEchoes { get; private set; }
    public string LastTransportEvent { get; private set; } = "rfcomm_waiting";

    public IReadOnlyList<BclFrame> Ingest(ReadOnlySpan<byte> data)
    {
        var feed = _decoder.FeedDetailed(data);
        if (feed.Error is not null)
        {
            State = BclSessionState.Faulted;
            LastTransportEvent = "framer_error";
        }

        if (feed.KnockEnvelopes > 0)
        {
            KnockEnvelopesSeen += feed.KnockEnvelopes;
            LastTransportEvent = "knock_envelope_rx";
            // Dummy semantics: note only — do NOT send HANDSHAKE.
        }

        if (feed.SessionInits > 0 && State == BclSessionState.WaitInit)
        {
            SessionInitsSeen += feed.SessionInits;
            _outbound.Add(_encoder.EncodeHandshake(_huProfile));
            State = BclSessionState.WaitHandshake;
            LastTransportEvent = "handshake_sent";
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
                        LastTransportEvent = "peer_handshake";
                    }
                }
                break;
            case BclCommand.SelectProto:
                State = BclSessionState.Active;
                LastTransportEvent = "selectproto_rx";
                MaybeDataAck(frame);
                break;
            case BclCommand.Knock:
                State = BclSessionState.Active;
                LastTransportEvent = "knock_rx";
                MaybeDataAck(frame);
                break;
            case BclCommand.Open:
                State = BclSessionState.Active;
                LastTransportEvent = frame.Dest == BclDestinations.Watchdog
                    ? "open_watchdog_rx"
                    : frame.Dest == BclDestinations.Etch
                        ? "open_etch_rx"
                        : "open_rx";
                MaybeDataAck(frame);
                break;
            case BclCommand.Data:
                if (State != BclSessionState.Faulted)
                {
                    State = BclSessionState.Active;
                }

                MaybeDataAck(frame);
                if (_echoWatchdog && frame.Dest == BclDestinations.Watchdog)
                {
                    // F20 Dummy: echo DATA with swapped src/dest, same payload (ping/pong).
                    _outbound.Add(_encoder.Encode(
                        BclCommand.Data,
                        frame.Dest,
                        frame.Src,
                        frame.Payload));
                    WatchdogEchoes++;
                    LastTransportEvent = "watchdog_echo";
                }
                else
                {
                    LastTransportEvent = "data_rx";
                }

                break;
            case BclCommand.DataAck:
            case BclCommand.Ack:
            case BclCommand.Close:
            case BclCommand.Hangup:
            case BclCommand.Launch:
            case BclCommand.Broadcast:
            case BclCommand.Register:
            case BclCommand.Unknown:
                break;
        }
    }

    private void MaybeDataAck(BclFrame frame)
    {
        if (!_sendDataAck || frame.Command == BclCommand.DataAck)
        {
            return;
        }

        _outbound.Add(_encoder.EncodeDataAck(8 + frame.Payload.Length));
    }
}
