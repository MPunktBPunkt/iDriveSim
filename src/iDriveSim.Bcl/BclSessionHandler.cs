using iDriveSim.Bcl.Etch;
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
/// HU-side BCL transport (DummyHuSession f20_sim subset):
/// INIT → HANDSHAKE; DATAACK; watchdog DATA echo dest=5001;
/// Etch/SAS stub on dest=4004 (f20_full: silent OPEN → challenge → login → caps).
/// Silent-HU knock envelope is consumed/logged only — never triggers HS.
/// Field F20: KNOCK gets no DATAACK(56) (C-BT31 / M48).
/// </summary>
public sealed class BclSessionHandler
{
    private readonly BclDecoder _decoder = new(maxPayload: BclConstants.MaxPayloadField, strictMaxPayload: true);
    private readonly BclEncoder _encoder = new(maxPayload: BclConstants.MaxPayloadField);
    private readonly BclHandshakePayload _huProfile;
    private readonly List<byte[]> _outbound = new();
    private readonly object _outboundGate = new();
    private readonly SemaphoreSlim _outboundReady = new(0);
    private readonly bool _echoWatchdog;
    private readonly bool _sendDataAck;
    private readonly bool _requirePeerBclEtch;
    private readonly EtchSasStub? _etch;
    private bool _peerEtchOpen;
    private WatchdogPhase _watchdog;
    public SessionDiagnostics? Diagnostics => _etch?.Diagnostics(State, _watchdog);
    public SessionDiagnostics? BeforeEtchClose { get; private set; }

    public BclSessionHandler(
        BclHandshakePayload? huProfile = null,
        bool echoWatchdog = true,
        bool sendDataAck = true,
        bool enableEtchStub = true,
        bool requirePeerBclEtch = false,
        EtchSasStub? etchStub = null)
    {
        _huProfile = huProfile ?? BclHandshakePayload.F20Measured();
        _echoWatchdog = echoWatchdog;
        _sendDataAck = sendDataAck;
        _requirePeerBclEtch = requirePeerBclEtch;
        _etch = enableEtchStub ? (etchStub ?? new EtchSasStub()) : null;
        State = BclSessionState.WaitInit;
        Evidence = _huProfile.Evidence;
    }

    public BclSessionState State { get; private set; }
    public EvidenceMetadata Evidence { get; }
    public BclHandshakePayload? PeerHandshake { get; private set; }
    public EtchSasStub? Etch => _etch;
    public IReadOnlyList<byte[]> Outbound => _outbound;
    public int FramesReceived { get; private set; }
    public int KnockEnvelopesSeen { get; private set; }
    public int SessionInitsSeen { get; private set; }
    public int WatchdogEchoes { get; private set; }
    public int EtchRepliesSent { get; private set; }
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
            EnqueueOutbound(_encoder.EncodeHandshake(_huProfile));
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
        lock (_outboundGate)
        {
            if (_outbound.Count == 0)
            {
                return null;
            }

            var bytes = _outbound[0];
            _outbound.RemoveAt(0);
            return bytes;
        }
    }

    public IReadOnlyList<byte[]> DrainOutbound()
    {
        lock (_outboundGate)
        {
            if (_outbound.Count == 0)
            {
                return [];
            }

            var copy = _outbound.ToList();
            _outbound.Clear();
            return copy;
        }
    }

    /// <summary>Completes when <see cref="TrySendAvSkip"/> has queued a frame.</summary>
    public Task WaitOutboundAsync(CancellationToken cancellationToken) =>
        _outboundReady.WaitAsync(cancellationToken);

    /// <summary>
    /// Queue <c>av_multimediaButtonEvent</c> on the AV client's BCL source.
    /// False until <c>av_create</c> has been seen.
    /// </summary>
    public bool TrySendAvSkip(bool next)
    {
        if (_etch?.TryCreateMultimediaButton(next, out var src, out var body) != true)
        {
            return false;
        }

        EnqueueEtch(src, body);
        _outboundReady.Release();
        return true;
    }

    /// <summary>
    /// Queue <c>am_onAppEvent</c> AM_APP_START on the AM client that registered
    /// <paramref name="previewId"/>. False until that registration is complete.
    /// </summary>
    public bool TryStartApp(string previewId)
    {
        if (_etch?.TryCreateAppStart(previewId, out var src, out var body) != true)
        {
            return false;
        }

        EnqueueEtch(src, body);
        _outboundReady.Release();
        return true;
    }

    /// <summary>
    /// Queue <c>rhmi_onActionEvent</c> on the RHMI client's BCL source (B3 toolbar / entry paths).
    /// </summary>
    public bool TrySendRhmiOnActionEvent(int handle, int actionId, int? componentId = null)
    {
        if (_etch?.TryCreateRhmiOnActionEvent(handle, actionId, componentId, out var src, out var body) != true)
        {
            return false;
        }

        EnqueueEtch(src, body);
        _outboundReady.Release();
        return true;
    }

    // B3's largest observed HU DATA frame is a profile chunk size, not an
    // inbound protocol limit or the RFCOMM MTU. Keep fragments contiguous.
    public const int FieldEtchChunkSize = 5306;

    public void QueueCdsTick()
    {
        if (_etch == null || State != BclSessionState.Active) return;
        foreach (var (source, body) in _etch.CdsTick()) EnqueueEtch(source, body);
    }

    private void EnqueueEtch(ushort src, byte[] body)
    {
        var limit = _etch?.FieldProfile == true ? FieldEtchChunkSize : BclConstants.MaxPayloadField;
        lock (_outboundGate)
        {
            for (var offset = 0; offset < body.Length; offset += limit)
            {
                _outbound.Add(_encoder.Encode(BclCommand.Data, src, BclDestinations.Etch,
                    body.AsSpan(offset, Math.Min(limit, body.Length - offset))));
            }
        }
    }

    private void EnqueueOutbound(byte[] frame)
    {
        lock (_outboundGate)
        {
            _outbound.Add(frame);
        }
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
                // Field F20 (C-BT31): KNOCK has no DATAACK(56).
                break;
            case BclCommand.Open:
                State = BclSessionState.Active;
                if (frame.Dest == BclDestinations.Watchdog) _watchdog = WatchdogPhase.OPEN;
                LastTransportEvent = frame.Dest == BclDestinations.Watchdog
                    ? "open_watchdog_rx"
                    : frame.Dest == BclDestinations.Etch
                        ? "open_etch_rx"
                        : "open_rx";
                MaybeDataAck(frame);
                if (_etch is not null && frame.Dest == BclDestinations.Etch)
                {
                    // f20_full: silent — only outer DATAACK already queued.
                    _peerEtchOpen = true;
                    _ = _etch.OnEtchOpen(frame.Src);
                }
                break;
            case BclCommand.Data:
                if (State != BclSessionState.Faulted)
                {
                    State = BclSessionState.Active;
                }

                MaybeDataAck(frame);
                if (frame.Dest == BclDestinations.Watchdog) _watchdog = WatchdogPhase.ACTIVE;
                if (_echoWatchdog && frame.Dest == BclDestinations.Watchdog)
                {
                    // F20 Dummy: echo DATA with swapped src/dest, same payload (ping/pong).
                    EnqueueOutbound(_encoder.Encode(
                        BclCommand.Data,
                        frame.Dest,
                        frame.Src,
                        frame.Payload));
                    WatchdogEchoes++;
                    LastTransportEvent = "watchdog_echo";
                }
                else if (_etch is not null && frame.Dest == BclDestinations.Etch)
                {
                    if (_requirePeerBclEtch && (PeerHandshake is null || !_peerEtchOpen))
                    {
                        LastTransportEvent = PeerHandshake is null
                            ? "etch_rejected_no_peer_handshake"
                            : "etch_rejected_no_open_4004";
                        break;
                    }

                    var replies = _etch.OnEtchData(frame.Src, frame.Payload);
                    foreach (var etchBody in replies)
                    {
                        // Pair(src,dest) = (phone_src, 4004) — F20 wire / BclMultiplexer.
                        EnqueueEtch(frame.Src, etchBody);
                        EtchRepliesSent++;
                    }

                    LastTransportEvent = replies.Count > 0
                        ? (_etch.LastEvent ?? "etch_reply")
                        : "etch_data_rx";
                }
                else
                {
                    LastTransportEvent = "data_rx";
                }

                break;
            case BclCommand.Close when frame.Dest == BclDestinations.Etch:
                BeforeEtchClose = Diagnostics;
                _etch?.OnEtchClose(frame.Src);
                break;
            case BclCommand.Close when frame.Dest == BclDestinations.Watchdog:
                _watchdog = WatchdogPhase.CLOSED;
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
        if (!_sendDataAck || frame.Command == BclCommand.DataAck || frame.Command == BclCommand.Knock)
        {
            return;
        }

        EnqueueOutbound(_encoder.EncodeDataAck(8 + frame.Payload.Length));
    }
}
