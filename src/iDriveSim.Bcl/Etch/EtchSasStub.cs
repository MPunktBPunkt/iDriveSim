using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using iDriveSim.Bcl.Etch.Cds;
using iDriveSim.Core.Media;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Lab HU Etch/SAS/CDS responder — port of bt-analyzer <c>bcl_etch_stub.EtchSasCdsStub</c>
/// stage <c>f20_full</c>. Default <see cref="SasVerifyMode.AcceptAny"/> (no crypto).
/// Optional Observe/Strict modes run RSA-VERIFY against the wire cert (no private key).
/// </summary>
public sealed class EtchSasStub
{
    private readonly Dictionary<int, EtchChannelReassembler> _channels = new();
    private readonly byte[] _challenge;
    private readonly IReadOnlyDictionary<string, string> _capabilities;
    private readonly IReadOnlyDictionary<string, string> _cdsIdents;
    private readonly RhmiResourcePolicy _resources;
    private readonly HashSet<(ushort Source, int Handle)> _failedUploads = [];
    private readonly HashSet<(ushort Source, int Handle, string Property, string Ident)> _subscriptions = [];
    private byte[]? _lastCertBlob;
    private byte[]? _lastLoginSig;
    private long _msgSeq;
    private readonly HandleAllocator _handles;
    private readonly SessionProgress _progress = new();
    private readonly CdsReplay? _replay;
    private volatile AvClient? _avClient;
    private readonly object _amGate = new();
    private readonly Dictionary<ushort, AmEndpoint> _amEndpoints = new();
    private readonly List<AmRegistration> _amApps = [];
    private readonly Dictionary<int, ushort> _rhmiPhoneSrcByHandle = [];
    private readonly Dictionary<int, string> _rhmiActionIdents = [];
    private readonly HashSet<int> _rhmiHmiEventHandles = [];
    private ushort? _defaultRhmiPhoneSrc;

    public EtchSasStub(
        byte[]? challenge = null,
        string? vin = null,
        SasVerifyMode verifyMode = SasVerifyMode.AcceptAny,
        uint padU32 = SasPad.AppAuthPadU32,
        SimulatorMode simulatorMode = SimulatorMode.LabStub,
        RhmiBehavioralSimulator? behavioral = null,
        RhmiCapabilitiesSource capabilitiesSource = RhmiCapabilitiesSource.FieldB3,
        string? cdsProfilePath = null,
        bool loadDefaultCdsProfile = true,
        bool? f20MusicSpine = null,
        F20SasCertPolicyOptions.Policy? f20SasCertPolicy = null,
        bool? f20SasRateLimit = null,
        bool? requireAuthenticatedEtch = null,
        bool? blockSasRelogin = null,
        bool fieldProfile = false,
        LatencyModel? timing = null,
        string? replaySession = null,
        TimeProvider? replayClock = null,
        FieldSequenceStarts? sequenceStarts = null)
    {
        Timing = timing ?? new LatencyModel();
        if (replaySession != null)
        {
            if (!fieldProfile || Timing.CdsPushMs != 0)
                throw new ArgumentException("CDS replay requires f20-field without synthetic CDS push.");
            _replay = new CdsReplay(replaySession, replayClock ?? TimeProvider.System);
        }
        FieldProfile = fieldProfile;
        var starts = sequenceStarts ?? FieldSequenceStarts.ObservedProfile;
        if (fieldProfile && (starts.Am is <= 0 or int.MaxValue || starts.Rhmi is <= 0 or int.MaxValue ||
            starts.Cds is <= 0 or int.MaxValue || starts.MessageId is <= 0 or long.MaxValue))
            throw new ArgumentOutOfRangeException(nameof(sequenceStarts));
        _handles = new HandleAllocator(fieldProfile, starts);
        // NextMsgId increments before returning the first value. No epoch assumption.
        _msgSeq = fieldProfile ? starts.MessageId - 1 : 200;
        if (fieldProfile) vin = "REDACTED";
        var spine = f20MusicSpine ?? false;
        F20MusicSpine = spine;
        F20SasCertPolicy = f20SasCertPolicy ?? F20SasCertPolicyOptions.Policy.Off;
        F20SasRateLimit = f20SasRateLimit ?? F20SasRateLimitOptions.Active;
        RequireAuthenticatedEtch = requireAuthenticatedEtch ?? EtchRequireSasOptions.Active;
        BlockSasRelogin = blockSasRelogin ?? F20SasReloginOptions.Active;
        if (spine && simulatorMode == SimulatorMode.LabStub)
        {
            simulatorMode = SimulatorMode.BehavioralSim;
        }
        _challenge = challenge ?? SasChallengeOptions.TryResolve() ?? FreshChallenge();
        if (_challenge.Length != 16)
        {
            throw new ArgumentException("SAS challenge must be 16 bytes", nameof(challenge));
        }

        if (_challenge.All(b => b == 0))
        {
            throw new ArgumentException("SAS challenge must be non-zero (phone ignores zeros)", nameof(challenge));
        }

        VerifyMode = verifyMode;
        PadU32 = padU32;
        Mode = simulatorMode;
        CapabilitiesSource = capabilitiesSource;
        _capabilities = ResolveCapabilities(capabilitiesSource);
        // Field caps (default) stop AAIdrive re-login storm. Seed Music DESCRIPTION MD5 so
        // checkResource hits (B3/lab Dual-ESP) instead of 92 KB setResource RFCOMM timeout.
        // Explicit LabStub caps keep empty cache for legacy unit tests.
        var seedResources = capabilitiesSource == RhmiCapabilitiesSource.FieldB3
            || simulatorMode != SimulatorMode.LabStub;
        Behavioral = behavioral ?? new RhmiBehavioralSimulator(
            mode: simulatorMode == SimulatorMode.LabStub ? SimulatorMode.BehavioralSim : simulatorMode,
            seedB3: seedResources);
        Behavioral.StrictModels = RhmiStrictModelsOptions.Active;
        Behavioral.StrictState = RhmiStrictStateOptions.Resolve(fieldProfile);
        StrictActionHandlers = fieldProfile || RhmiStrictHandlersOptions.Active;
        SasLeaf = RhmiSasLeafOptions.Resolve(fieldProfile);
        if (fieldProfile && SasLeaf == RhmiSasLeafMode.Spotify)
        {
            Behavioral.Resources.SeedId5SpotifyCacheHits();
        }

        _resources = new RhmiResourcePolicy(fieldProfile ? RhmiResourceMode.F20Field
            : capabilitiesSource == RhmiCapabilitiesSource.LabStub ? RhmiResourceMode.AcceptAll
            : RhmiResourceMode.B3CacheHit, Behavioral.Resources, SasLeaf);

        Vin = vin ?? SyntheticVehicleFixtures.TestVin;
        _cdsIdents = CdsPropertyIdents.TryLoad(out var idents)
            ? idents
            : new Dictionary<string, string>(StringComparer.Ordinal);
        CdsValues = fieldProfile ? CdsFieldProfile.CreateSnapshot()
            : BuildCdsValues(Vin, cdsProfilePath, loadDefaultCdsProfile);
        if (!fieldProfile && _replay == null && CdsValues is Dictionary<string, string> labDict)
        {
            Lab = new CdsLabRuntime(labDict, replayClock ?? TimeProvider.System);
            if (Timing.CdsPushMs > 0) Lab.EnableLabPushMode();
        }
    }

    public CdsLabRuntime? Lab { get; }
    public bool FieldProfile { get; }
    public RhmiSasLeafMode SasLeaf { get; }
    public LatencyModel Timing { get; }
    public string Vin { get; }
    public IDictionary<string, string> CdsValues { get; }
    public SasVerifyMode VerifyMode { get; }
    public uint PadU32 { get; }
    public SimulatorMode Mode { get; }
    public RhmiCapabilitiesSource CapabilitiesSource { get; }
    public bool F20MusicSpine { get; }
    public F20SasCertPolicyOptions.Policy F20SasCertPolicy { get; }
    public bool F20SasRateLimit { get; }
    public bool RequireAuthenticatedEtch { get; }
    public bool BlockSasRelogin { get; }
    public SasCertificateEvaluator.Evaluation? LastCertEvaluation { get; private set; }
    private readonly HashSet<string> _rejectedCertSha256 = new(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, string> ActiveCapabilities => _capabilities;
    /// <summary>RHMI/AM/Music behavioural model (Handle 23 spine + resource cache).</summary>
    public RhmiBehavioralSimulator Behavioral { get; }
    public SasAuthState AuthState { get; private set; } = SasAuthState.AuthIdle;
    public SessionDiagnostics TunnelDiagnostics() => Diagnostics(null, null);
    internal SessionDiagnostics Diagnostics(BclSessionState? bcl, WatchdogPhase? watchdog)
    {
        lock (_amGate) return _progress.Snapshot(AuthState, bcl, watchdog);
    }
    public int RhmiCheckResourceTrue { get; private set; }
    public int RhmiCheckResourceFalse { get; private set; }
    public int RhmiSetResourceSeen { get; private set; }

    public bool Enabled { get; set; } = true;
    public int OpensSeen { get; private set; }
    public int CertsSeen { get; private set; }
    public int ChallengesSent { get; private set; }
    public int LoginsSeen { get; private set; }
    public int CapsSent { get; private set; }
    public int HandlesCreated { get; private set; }
    public int VoidAcksSent { get; private set; }
    public int CdsEventsSent { get; private set; }
    /// <summary>Phone <c>am_registerApp</c> void-acks (media apps list carrier — parse Partial).</summary>
    public int AmRegisterAppSeen { get; private set; }
    /// <summary>Phone <c>rhmi_setData</c> void-acks (RHMI model updates — parse Partial).</summary>
    public int RhmiSetDataSeen { get; private set; }
    public int RhmiSetDataRejected { get; private set; }
    public int RhmiSetDataMissing { get; private set; }
    public int RhmiAddActionEventHandlerRejected { get; private set; }
    /// <summary>F20-field default; lab optional via <see cref="RhmiStrictHandlersOptions.Env"/>.</summary>
    public bool StrictActionHandlers { get; }
    public string? LastRhmiError { get; private set; }
    public int RhmiSetPropertySeen { get; private set; }
    public int RhmiInitializeSeen { get; private set; }
    public int AmAddAppEventHandlerSeen { get; private set; }
    /// <summary>Best-effort ASCII tokens from last registerApp/setData payloads.</summary>
    public IReadOnlyList<string> LastAppHintStrings { get; private set; } = Array.Empty<string>();
    public int AmCreateSeen { get; private set; }
    public int RhmiCreateSeen { get; private set; }
    public int MultimediaButtonsSent { get; private set; }
    public int RhmiOnActionEventsSent { get; private set; }
    public int AvConnectionGrantsSent { get; private set; }
    public int MultimediaButtonResults { get; private set; }
    public int AppEventsSent { get; private set; }
    public int AppEventResults { get; private set; }
    public int UnhandledSeen { get; private set; }
    /// <summary>Histogram of unhandled Etch type hashes (hex → count).</summary>
    public IReadOnlyDictionary<string, int> UnhandledTypeHashes => _unhandledTypeHashes;
    public string LastEvent { get; private set; } = "idle";

    private readonly Dictionary<string, int> _unhandledTypeHashes = new(StringComparer.Ordinal);

    /// <summary>Last RSA-VERIFY outcome (Observe/Strict); null in AcceptAny until login.</summary>
    public SasVerifyResult? LastVerify { get; private set; }

    public string ChallengeHex => Convert.ToHexString(_challenge).ToLowerInvariant();
    public string? LoginSigHex =>
        _lastLoginSig is null ? null : Convert.ToHexString(_lastLoginSig).ToLowerInvariant();
    public int? LoginSigLen => _lastLoginSig?.Length;

    public SasEvidenceSnapshot EvidenceSnapshot() =>
        new(
            AuthState: AuthState,
            ChallengeHex: ChallengesSent > 0 ? ChallengeHex : null,
            LoginSigHex: LoginSigHex,
            LoginSigLen: LoginSigLen,
            EffectiveSerialU32: PadU32,
            PadU32Source: PadU32 == SasPad.AppAuthPadU32 ? "APP_AUTH_CertificateType" : "custom",
            DigestMd5Hex: LastVerify?.Transform.DigestMd5Hex
                ?? (ChallengesSent > 0
                    ? SasPad.ChallengeTransform(_challenge, PadU32).DigestMd5Hex
                    : null),
            VerifyVerdict: LastVerify?.Verdict,
            RsaVerifyOk: LastVerify?.RsaVerifyOk,
            SignerSubject: LastVerify?.SignerSubject,
            LastEvent: LastEvent);

    public static readonly IReadOnlyDictionary<string, string> LabCapabilities =
        new Dictionary<string, string>
        {
            ["hmi.type"] = "BMW ID5",
            ["hmi.version"] = "NBTevo_S_F20_LabSim",
            ["hmi.display-width"] = "1280",
            ["hmi.display-height"] = "480",
            ["hmi.role"] = "HU",
            ["vehicle.type"] = "F20",
            ["vehicle.country"] = "DE",
            ["_ENT_MTP_OFF"] = "false",
            ["iva_ENT_USB_COVER_ART_IPOD"] = "true",
            ["a4axl"] = "true",
            ["tts"] = "true",
            ["navi"] = "true",
        };

    public IReadOnlyList<byte[]> OnEtchOpen(ushort phoneSrc)
    {
        if (!Enabled)
        {
            return Array.Empty<byte[]>();
        }

        _progress.Open(phoneSrc);
        OpensSeen++;
        LastEvent = $"etch_open_silent src={phoneSrc}";
        return Array.Empty<byte[]>();
    }

    public void OnEtchClose(ushort phoneSrc)
    {
        _channels.Remove(phoneSrc);
        _handles.Close(phoneSrc);
        _failedUploads.RemoveWhere(entry => entry.Source == phoneSrc);
        _subscriptions.RemoveWhere(entry => entry.Source == phoneSrc);
        _replay?.Close(phoneSrc);
        lock (_amGate)
        {
            _progress.Close(phoneSrc);
            _amEndpoints.Remove(phoneSrc);
            _amApps.RemoveAll(app => app.Src == phoneSrc);
        }
    }

    public IReadOnlyList<byte[]> OnEtchData(ushort phoneSrc, ReadOnlySpan<byte> payload)
    {
        if (!Enabled)
        {
            return Array.Empty<byte[]>();
        }

        if (!_channels.TryGetValue(phoneSrc, out var ch))
        {
            ch = new EtchChannelReassembler();
            _channels[phoneSrc] = ch;
        }

        var replies = new List<byte[]>();
        foreach (var msg in ch.Feed(payload))
        {
            _progress.Ready(phoneSrc);
            replies.AddRange(HandleMessage(msg, phoneSrc));
        }

        return replies;
    }

    public static byte[] BuildSasChallengePayload(ReadOnlySpan<byte> challenge, long inReplyTo, long msgId)
    {
        if (challenge.Length != 16)
        {
            throw new ArgumentException("challenge must be 16 bytes");
        }

        var body = new List<byte> { EtchCodec.Version, EtchCodec.TcInt };
        AppendU32(body, EtchHashes.ResultSasCertificate);
        body.Add(0x03);
        body.Add(EtchCodec.TcInt);
        AppendU32(body, EtchHashes.Result);
        body.Add(EtchCodec.TcBytes);
        body.Add(0x10);
        body.AddRange(challenge.ToArray());
        body.Add(EtchCodec.TcInt);
        AppendU32(body, EtchHashes.InReplyTo);
        body.Add(EtchCodec.TcLong);
        AppendI64(body, inReplyTo);
        body.Add(EtchCodec.TcInt);
        AppendU32(body, EtchHashes.MessageId);
        body.Add(EtchCodec.TcLong);
        AppendI64(body, msgId);
        body.Add(EtchCodec.TcNone);
        return EtchCodec.Wrap(body.ToArray());
    }

    public static byte[] BuildSasLoginOkPayload(long inReplyTo, long msgId) =>
        BuildVoidResult(EtchHashes.ResultSasLogin, inReplyTo, msgId);

    /// <summary>F20 MEASURED rejection (ServiceException text, not a 16-B challenge).</summary>
    public static byte[] BuildSasCertificateRejectedPayload(long inReplyTo, long msgId) =>
        F20SasFixtures.CertificateRejectedEtchBody(inReplyTo, msgId);

    /// <summary>F20 MEASURED rate-limit rejection after repeated identical cert.</summary>
    public static byte[] BuildSasCertificateRateLimitPayload(long inReplyTo, long msgId) =>
        F20SasFixtures.RateLimitRejectedEtchBody(inReplyTo, msgId);

    private static string CertSha256Hex(ReadOnlySpan<byte> certBlob) =>
        Convert.ToHexString(SHA256.HashData(certBlob)).ToLowerInvariant();

    public static byte[] BuildServiceExceptionResult(
        uint resultTypeHash,
        long inReplyTo,
        long msgId,
        int errorCode = 213,
        string detail = "SetData was not successful.") =>
        EtchCodec.EncodeTopStruct(
            resultTypeHash,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(inReplyTo, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Result, EtchCodec.EncodeCustomStruct(
                    EtchHashes.ServiceException,
                    [
                        (EtchHashes.ErrorCode, EtchCodec.EncodeIntValue(errorCode)),
                        (EtchHashes.DetailMessage, EtchCodec.EncodeString(detail)),
                    ])),
            ]);

    public static byte[] BuildVoidResult(uint resultTypeHash, long inReplyTo, long msgId) =>
        EtchCodec.EncodeTopStruct(
            resultTypeHash,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(inReplyTo, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
            ]);

    public static byte[] BuildBoolResult(uint resultTypeHash, bool value, long inReplyTo, long msgId) =>
        EtchCodec.EncodeTopStruct(
            resultTypeHash,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(inReplyTo, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Result, EtchCodec.EncodeBool(value)),
            ]);

    public static byte[] BuildIntResult(uint resultTypeHash, int value, long inReplyTo, long msgId) =>
        EtchCodec.EncodeTopStruct(
            resultTypeHash,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(inReplyTo, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Result, EtchCodec.EncodeIntValue(value)),
            ]);

    /// <summary>
    /// <c>_result_ver_getVersion</c> / <c>_result_cds_getVersion</c> as VersionInfo 4.0.0.
    /// A bare int fails AAIdrive's Etch decode and the keepalive drops the session.
    /// </summary>
    public static byte[] BuildVersionInfoResult(
        uint resultTypeHash,
        long inReplyTo,
        long msgId,
        int major = 4,
        int minor = 0,
        int revision = 0) =>
        EtchCodec.EncodeTopStruct(
            resultTypeHash,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(inReplyTo, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Result, EtchCodec.EncodeNestedStruct(
                    EtchHashes.VersionInfo,
                    [
                        (EtchHashes.Major, EtchCodec.EncodeIntValue(major)),
                        (EtchHashes.Minor, EtchCodec.EncodeIntValue(minor)),
                        (EtchHashes.Revision, EtchCodec.EncodeIntValue(revision)),
                    ])),
            ]);

    public static byte[] BuildStringResult(uint resultTypeHash, string value, long inReplyTo, long msgId) =>
        EtchCodec.EncodeTopStruct(
            resultTypeHash,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(inReplyTo, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Result, EtchCodec.EncodeString(value)),
            ]);

    public static byte[] BuildRhmiCapabilitiesPayload(
        IReadOnlyDictionary<string, string> caps,
        long inReplyTo,
        long msgId) =>
        EtchCodec.EncodeTopStruct(
            EtchHashes.ResultRhmiGetCapabilities,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(inReplyTo, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Result, EtchCodec.EncodeStringMap(caps)),
            ]);

    public static byte[] BuildCreateHandlePayload(uint resultTypeHash, int handle, long inReplyTo, long msgId) =>
        BuildIntResult(resultTypeHash, handle, inReplyTo, msgId);

    /// <summary>
    /// HU → phone <c>av_multimediaButtonEvent</c>. SKIP_UP is the next track,
    /// SKIP_DOWN the previous one. The event value is the enumerator name set to true.
    /// </summary>
    public static byte[] BuildMultimediaButtonEvent(int handle, uint eventMemberHash, long msgId) =>
        EtchCodec.EncodeTopStruct(
            EtchHashes.AvMultimediaButtonEvent,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
                (EtchHashes.Event, EtchCodec.EncodeEnum(EtchHashes.AvButtonEvent, eventMemberHash)),
            ]);

    /// <summary>HU → phone <c>rhmi_onActionEvent</c> (B3 Field: toolbar / entry paths).</summary>
    public static byte[] BuildRhmiOnActionEvent(
        int handle,
        int actionId,
        long msgId,
        int? componentId = null,
        string? ident = null,
        IReadOnlyDictionary<int, object>? args = null,
        bool fieldWireShape = false)
    {
        var fields = new List<(uint Hash, byte[] Value)>
        {
            (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
            (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
            (EtchHashes.ActionId, EtchCodec.EncodeIntValue(actionId)),
        };
        if (!string.IsNullOrEmpty(ident))
        {
            fields.Add((EtchHashes.Ident, EtchCodec.EncodeString(ident)));
        }

        if (args is { Count: > 0 })
        {
            fields.Add((EtchHashes.Args, EtchCodec.EncodeArgMap(args)));
        }

        if (!fieldWireShape && componentId is int cid)
        {
            fields.Add((EtchHashes.ComponentId, EtchCodec.EncodeIntValue(cid)));
        }

        return EtchCodec.EncodeTopStruct(EtchHashes.RhmiOnActionEvent, fields);
    }

    public static byte[] BuildAvConnectionGrantedEvent(int handle, long msgId) =>
        EtchCodec.EncodeTopStruct(
            EtchHashes.AvConnectionGranted,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
            ]);

    /// <summary>
    /// Build a skip for the AV client that called <c>av_create</c>.
    /// False until that client exists.
    /// </summary>
    public bool TryCreateMultimediaButton(bool next, out ushort phoneSrc, out byte[] etchBody)
    {
        var av = _avClient;
        if (av is null)
        {
            phoneSrc = 0;
            etchBody = [];
            return false;
        }

        phoneSrc = av.Src;
        var member = next ? EtchHashes.AvEventSkipUp : EtchHashes.AvEventSkipDown;
        etchBody = BuildMultimediaButtonEvent(av.Handle, member, NextMsgId());
        MultimediaButtonsSent++;
        LastEvent = next
            ? "av_multimediaButtonEvent SKIP_UP"
            : "av_multimediaButtonEvent SKIP_DOWN";
        return true;
    }

    /// <summary>
    /// HU → phone <c>rhmi_onActionEvent</c>. False until RHMI traffic from the phone set a BCL source.
    /// </summary>
    public bool TryCreateRhmiOnActionEvent(
        int handle,
        int actionId,
        int? componentId,
        out ushort phoneSrc,
        out byte[] etchBody)
    {
        if (_rhmiPhoneSrcByHandle.TryGetValue(handle, out phoneSrc))
        {
            // handle-specific BCL source
        }
        else if (_defaultRhmiPhoneSrc is ushort fallback)
        {
            phoneSrc = fallback;
        }
        else
        {
            phoneSrc = 0;
            etchBody = [];
            return false;
        }

        _rhmiActionIdents.TryGetValue(handle, out var ident);
        IReadOnlyDictionary<int, object>? args = null;
        if (FieldProfile)
        {
            args = DefaultActionArgs(actionId);
        }

        etchBody = BuildRhmiOnActionEvent(
            handle,
            actionId,
            NextMsgId(),
            componentId,
            ident,
            args,
            fieldWireShape: FieldProfile);
        RhmiOnActionEventsSent++;
        LastEvent = $"rhmi_onActionEvent actionId={actionId} handle={handle}";
        return true;
    }

    /// <summary>
    /// HU → phone <c>am_onAppEvent</c> with <c>AM_APP_START</c>.
    /// The phone looks the app id up on the client that registered it.
    /// </summary>
    public static byte[] BuildAppEvent(int handle, string ident, string appId, long msgId) =>
        EtchCodec.EncodeTopStruct(
            EtchHashes.AmOnAppEvent,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
                (EtchHashes.Ident, EtchCodec.EncodeString(ident)),
                (EtchHashes.AppId, EtchCodec.EncodeString(appId)),
                (EtchHashes.Event, EtchCodec.EncodeEnum(EtchHashes.AmEvent, EtchHashes.AmAppStart)),
            ]);

    /// <summary>
    /// Build AM_APP_START for the preview id (<c>app.youtube</c>).
    /// False until that app's AM client has a handle, an ident, and a wire app id.
    /// </summary>
    public bool TryCreateAppStart(string previewId, out ushort phoneSrc, out byte[] etchBody)
    {
        string ident;
        int handle;
        string wireAppId;
        lock (_amGate)
        {
            var app = _amApps.LastOrDefault(a =>
                string.Equals(a.PreviewId, previewId, StringComparison.OrdinalIgnoreCase));
            if (app is null
                || !_amEndpoints.TryGetValue(app.Src, out var endpoint)
                || string.IsNullOrEmpty(endpoint.Ident))
            {
                phoneSrc = 0;
                etchBody = [];
                return false;
            }

            phoneSrc = endpoint.Src;
            handle = endpoint.Handle;
            ident = endpoint.Ident;
            wireAppId = app.WireAppId;
            _progress.Am(phoneSrc, AmPhase.START_SENT);
        }

        etchBody = BuildAppEvent(handle, ident, wireAppId, NextMsgId());
        AppEventsSent++;
        LastEvent = $"am_onAppEvent AM_APP_START {previewId}";
        return true;
    }

    public static byte[] BuildCdsPropertyEvent(
        int handle,
        string propertyName,
        string valueJson,
        string ident,
        long msgId) =>
        EtchCodec.EncodeTopStruct(
            EtchHashes.CdsOnPropertyChangedEvent,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
                (EtchHashes.Ident, EtchCodec.EncodeString(ident)),
                (EtchHashes.PropertyName, EtchCodec.EncodeString(propertyName)),
                (EtchHashes.PropertyValue, EtchCodec.EncodeString(valueJson)),
            ]);

    private IEnumerable<byte[]> HandleMessage(byte[] msg, ushort phoneSrc)
    {
        var typeHash = EtchCodec.TryExtractTypeHash(msg);
        var replyTo = EtchCodec.TryExtractMessageId(msg) ?? 1;
        if (typeHash is null)
        {
            LastEvent = "etch_no_type";
            yield break;
        }

        if (RequireAuthenticatedEtch
            && AuthState != SasAuthState.Authenticated
            && !IsSasControlPlane(typeHash.Value)
            && TryResolveEtchResultHash(typeHash.Value, out var gatedResult))
        {
            LastEvent = "etch_auth_gate";
            yield return BuildServiceExceptionResult(
                gatedResult,
                replyTo,
                NextMsgId(),
                detail: "param handle is invalid.");
            yield break;
        }

        if (typeHash == EtchHashes.SasCertificate)
        {
            if (BlockSasRelogin && AuthState == SasAuthState.Authenticated)
            {
                CertsSeen++;
                LastEvent = "sas_certificate_relogin_blocked";
                yield return BuildSasCertificateRateLimitPayload(replyTo, NextMsgId());
                yield break;
            }

            CertsSeen++;
            AuthState = SasAuthState.CertificateReceived;
            _lastCertBlob = EtchCodec.TryExtractBytesField(msg, EtchHashes.Data);
            if (_lastCertBlob is { Length: > 0 } blobForSha
                && F20SasRateLimit
                && _rejectedCertSha256.Contains(CertSha256Hex(blobForSha)))
            {
                AuthState = SasAuthState.CertificateRejected;
                LastEvent = "sas_certificate_rate_limited";
                yield return BuildSasCertificateRateLimitPayload(replyTo, NextMsgId());
                yield break;
            }

            if (F20SasCertPolicy == F20SasCertPolicyOptions.Policy.AuthorizedWire)
            {
                if (_lastCertBlob is not { Length: > 0 } wire || !SasAuthorizedWire.Matches(wire))
                {
                    AuthState = SasAuthState.CertificateRejected;
                    LastCertEvaluation = _lastCertBlob is { Length: > 0 } cert
                        ? SasCertificateEvaluator.Evaluate(cert)
                        : new SasCertificateEvaluator.Evaluation("UNAUTHORIZED_WIRE", null, "not_field_merge_class");
                    LastEvent = "sas_certificate_rejected unauthorized_wire";
                    if (_lastCertBlob is { Length: > 0 } rejectedBlob && F20SasRateLimit)
                    {
                        _rejectedCertSha256.Add(CertSha256Hex(rejectedBlob));
                    }

                    yield return BuildSasCertificateRejectedPayload(replyTo, NextMsgId());
                    yield break;
                }

                LastCertEvaluation = new SasCertificateEvaluator.Evaluation("ACCEPT", null, "authorized_wire_class");
            }
            else
            {
                LastCertEvaluation = _lastCertBlob is { Length: > 0 } cert
                    ? SasCertificateEvaluator.Evaluate(cert)
                    : null;
                if (LastCertEvaluation != null
                    && SasCertificateEvaluator.ShouldReject(LastCertEvaluation, F20SasCertPolicy, VerifyMode))
                {
                    AuthState = SasAuthState.CertificateRejected;
                    LastEvent = $"sas_certificate_rejected verdict={LastCertEvaluation.Verdict}";
                    if (_lastCertBlob is { Length: > 0 } rejectedBlob && F20SasRateLimit)
                    {
                        _rejectedCertSha256.Add(CertSha256Hex(rejectedBlob));
                    }

                    yield return BuildSasCertificateRejectedPayload(replyTo, NextMsgId());
                    yield break;
                }
            }

            ChallengesSent++;
            AuthState = SasAuthState.ChallengeSent;
            LastEvent = "sas_challenge_tx";
            yield return BuildSasChallengePayload(_challenge, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.SasLogin)
        {
            if (BlockSasRelogin && AuthState == SasAuthState.Authenticated)
            {
                LoginsSeen++;
                AuthState = SasAuthState.LoginRejected;
                LastEvent = "sas_login_relogin_blocked";
                yield return BuildServiceExceptionResult(
                    EtchHashes.ResultSasLogin,
                    replyTo,
                    NextMsgId(),
                    detail: "Too many login attempts.");
                yield break;
            }

            LoginsSeen++;
            AuthState = SasAuthState.LoginReceived;
            _lastLoginSig = EtchCodec.TryExtractBytesField(msg, EtchHashes.Data);
            var accept = TryVerifyLogin();
            if (!accept)
            {
                AuthState = SasAuthState.LoginRejected;
                // Preserve TryVerifyLogin's MISSING reason; else generic reject.
                if (LastEvent != "sas_login_missing_cert_or_sig")
                {
                    LastEvent = "sas_login_rejected";
                }

                yield break;
            }

            AuthState = SasAuthState.Authenticated;
            Behavioral.AcceptSasLogin();
            LastEvent = "sas_login_ok_tx";
            yield return BuildSasLoginOkPayload(replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.SasPermission)
        {
            VoidAcksSent++;
            LastEvent = "sas_permission_ok";
            yield return BuildStringResult(EtchHashes.ResultSasPermission, "true", replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.RhmiGetCapabilities)
        {
            CapsSent++;
            Behavioral.NoteRhmiCapabilities();
            var msgId = NextMsgId();
            if (CapabilitiesSource == RhmiCapabilitiesSource.FieldB3
                && FieldCapabilities.TryBuildWireReply(replyTo, msgId, out var wire))
            {
                LastEvent = $"rhmi_capabilities_tx field_wire_n={_capabilities.Count} bytes={wire.Length}";
                yield return wire;
            }
            else
            {
                LastEvent = CapabilitiesSource == RhmiCapabilitiesSource.FieldB3
                    ? $"rhmi_capabilities_tx field_n={_capabilities.Count}"
                    : $"rhmi_capabilities_tx lab_n={_capabilities.Count}";
                yield return BuildRhmiCapabilitiesPayload(_capabilities, replyTo, msgId);
            }

            yield break;
        }

        // Control-plane notify: observe only — no invented audio, no fake _result hash.
        if (typeHash == EtchHashes.AvPlayerStateChanged)
        {
            Behavioral.OnAvPlayerStateChanged("PLAY");
            LastEvent = "av_playerStateChanged_observed";
            yield break;
        }

        if (TryMapCreate(typeHash, out var createResult, out var createKind))
        {
            var appId = createKind == "rhmi" ? EtchCodec.TryExtractStringField(msg, EtchHashes.FieldId) : null;
            if (!_handles.TryAllocate(createKind, phoneSrc, appId, out var handle))
            {
                _progress.Rhmi(phoneSrc, RhmiPhase.ALREADY_CONNECTED);
                LastEvent = "rhmi_already_connected";
                LastRhmiError = "RHMI application was already connected.";
                yield return BuildServiceExceptionResult(createResult, replyTo, NextMsgId(), 0, LastRhmiError);
                yield break;
            }
            HandlesCreated++;
            switch (createKind)
            {
                case "am":
                    lock (_amGate) _progress.Am(phoneSrc, AmPhase.CREATED);
                    AmCreateSeen++;
                    RememberAmCreate(phoneSrc, handle);
                    break;
                case "rhmi":
                    _progress.Rhmi(phoneSrc, RhmiPhase.CREATED);
                    RhmiCreateSeen++;
                    break;
                case "cds":
                    _progress.Cds(phoneSrc, CdsPhase.CREATED);
                    break;
                case "av":
                    Behavioral.OnAvCreate(handle);
                    _avClient = new AvClient(phoneSrc, handle);
                    break;
            }

            if (createKind == "rhmi")
            {
                if (string.IsNullOrEmpty(appId)
                    || !appId.Contains("androidautoidrive", StringComparison.Ordinal))
                {
                    var hinted = ExtractPrintableTokens(msg, minLen: 12, maxKeep: 16)
                        .FirstOrDefault(t => t.Contains(MusicRhmiSpine.MusicAppId, StringComparison.Ordinal));
                    if (!string.IsNullOrEmpty(hinted))
                    {
                        appId = MusicRhmiSpine.MusicAppId;
                    }
                }

                if (!string.IsNullOrEmpty(appId))
                {
                    Behavioral.Apps.Register(handle, appId);
                }

                if (string.Equals(appId, MusicRhmiSpine.MusicAppId, StringComparison.Ordinal))
                {
                    Behavioral.NoteMusicRegistration(handle);
                }

                if (createKind == "rhmi")
                {
                    RememberRhmiPhoneSrc(handle, phoneSrc);
                    if (F20MusicSpine)
                    {
                        MaybeBootstrapMusicHandle(handle, phoneSrc);
                    }
                }
            }

            LastEvent = $"handle_created {handle} kind={createKind}";
            yield return BuildCreateHandlePayload(createResult, handle, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.RhmiCheckResource)
        {
            var digest = TryExtractResourceDigest(msg);
            var asksForDescription = ContainsHash(msg, EtchHashes.RhmiResourceType)
                && ContainsHash(msg, EtchHashes.ResourceDescription);
            var hit = _resources.Check(digest, asksForDescription);
            _progress.Rhmi(phoneSrc, hit ? RhmiPhase.CACHE_HIT : RhmiPhase.CACHE_MISS,
                FieldProfile && hit ? "F20-RHMI-002" : null);
            if (hit)
            {
                RhmiCheckResourceTrue++;
                LastEvent = "rhmi_check_resource_true";
            }
            else
            {
                RhmiCheckResourceFalse++;
                LastEvent = "rhmi_check_resource_false";
            }

            yield return BuildBoolResult(EtchHashes.ResultRhmiCheckResource, hit, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.RhmiSetResource)
        {
            RhmiSetResourceSeen++;
            var digest = TryExtractResourceDigest(msg);
            if ((FieldProfile || digest is null)
                && EtchCodec.TryExtractBytesField(msg, EtchHashes.Data) is { Length: > 0 } payload)
            {
                digest = Convert.ToHexString(MD5.HashData(payload)).ToLowerInvariant();
            }

            var target = (phoneSrc, (int)(EtchCodec.TryExtractHandle(msg) ?? -1));
            if (!_resources.AcceptUpload(digest))
            {
                _progress.Rhmi(phoneSrc, RhmiPhase.RESOURCE_REJECTED, FieldProfile ? "F20-RHMI-003" : null);
                _failedUploads.Add(target);
                if (target.Item2 >= 0
                    && RhmiDescription.TryExtractXml(msg, out var rejectedXml)
                    && RhmiDescription.TryParse(rejectedXml, out var rejectedApps))
                {
                    Behavioral.Layouts.RememberRejected(target.Item2, rejectedApps);
                }
                LastEvent = "rhmi_set_resource_rejected";
                LastRhmiError = "setResource failed.";
                yield return BuildServiceExceptionResult(EtchHashes.ResultRhmiSetResource,
                    replyTo, NextMsgId(), errorCode: 0, detail: LastRhmiError);
                yield break;
            }
            _failedUploads.Remove(target);
            _progress.Rhmi(phoneSrc, RhmiPhase.RESOURCE_ACCEPTED);
            VoidAcksSent++;
            var cached = digest is not null && Behavioral.Resources.NoteSetResourceCached(digest);
            if (!cached)
            {
                Behavioral.NoteImages(msg, "Ressource", "resource");
            }
            var layout = false;
            if (EtchCodec.TryExtractHandle(msg) is long resourceHandle
                && RhmiDescription.TryExtractXml(msg, out var xml)
                && RhmiDescription.TryParse(xml, out var apps))
            {
                Behavioral.Layouts.Remember((int)resourceHandle, apps);
                layout = true;
            }

            LastEvent = cached
                ? "rhmi_set_resource_cached_hit"
                : layout ? "rhmi_set_resource_ok layout" : "rhmi_set_resource_ok";
            yield return BuildVoidResult(EtchHashes.ResultRhmiSetResource, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.RhmiSetData)
        {
            var decoded = RhmiSetDataDecoder.TryDecode(msg);
            if (decoded is not null && Behavioral.ShouldRejectSetData(decoded))
            {
                RhmiSetDataRejected++;
                LastRhmiError = decoded.IsImageIdZero
                    ? "RHMIResourceIdentifier IMAGEID id=0"
                    : MusicRhmiSpine.IsToolbarImageIdModel(decoded.ModelId)
                        && decoded.Kind == RhmiSetDataValueKind.ImageData
                        ? "MALFORMED"
                        : $"modelId {decoded.ModelId} not in DESCRIPTION";
                LastEvent = "rhmi_setdata_reject";
                yield return BuildServiceExceptionResult(
                    EtchHashes.ResultRhmiSetData,
                    replyTo,
                    NextMsgId(),
                    detail: LastRhmiError);
                yield break;
            }
        }

        if (typeHash == EtchHashes.RhmiAddActionEventHandler
            && StrictActionHandlers
            && !EtchCodec.ContainsIntField(msg, EtchHashes.ActionId))
        {
            RhmiAddActionEventHandlerRejected++;
            LastRhmiError = "HU_EXCEPTION";
            LastEvent = "rhmi_add_action_handler_reject";
            yield return BuildServiceExceptionResult(
                EtchHashes.ResultRhmiAddActionEventHandler,
                replyTo,
                NextMsgId(),
                detail: LastRhmiError);
            yield break;
        }

        if (typeHash == EtchHashes.CdsGetPropertyAsync
            || typeHash == EtchHashes.CdsAddPropertyChangedEventHandler)
        {
            foreach (var pkt in HandleCds(msg, typeHash.Value, replyTo, phoneSrc))
            {
                yield return pkt;
            }

            yield break;
        }

        // Session 174135: initialize after a failed upload. The precise HU trigger is unknown.
        if (FieldProfile && typeHash == EtchHashes.RhmiInitialize
            && EtchCodec.TryExtractHandle(msg) is long initHandle
            && _failedUploads.Contains((phoneSrc, (int)initHandle)))
        {
            RhmiInitializeSeen++;
            _progress.Rhmi(phoneSrc, RhmiPhase.INITIALIZE_ERROR_204);
            LastEvent = "rhmi_initialize_rejected";
            LastRhmiError = "Could not initialize application. Error: 204";
            yield return BuildServiceExceptionResult(EtchHashes.ResultRhmiInitialize,
                replyTo, NextMsgId(), 204, LastRhmiError);
            yield break;
        }

        if (TryMapVoid(typeHash, out var voidResult, out var voidName))
        {
            if (FieldProfile && typeHash == EtchHashes.SasLogout)
            {
                _subscriptions.Clear();
                _replay?.Close();
                lock (_amGate) _progress.Logout();
                AuthState = SasAuthState.AuthIdle;
            }
            VoidAcksSent++;
            NoteVoidMethod(voidName, msg, phoneSrc);
            yield return BuildVoidResult(voidResult, replyTo, NextMsgId());
            foreach (var extra in SpineOutboundAfterVoid(voidName, msg, phoneSrc))
            {
                yield return extra;
            }

            yield break;
        }

        if (typeHash == EtchHashes.RhmiSetState)
        {
            var stateHandle = EtchCodec.TryExtractHandle(msg);
            var stateId = EtchCodec.TryExtractIntFieldPublic(msg, EtchHashes.State);
            if (stateHandle is long sh && stateId is long sid)
            {
                Behavioral.Layouts.SetAudioHmiState((int)sh, (int)sid);
                LastEvent = $"rhmi_set_state {sid}";
            }

            yield return BuildVoidResult(EtchHashes.ResultRhmiSetState, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.RhmiGetState)
        {
            var stateHandle = (int)(EtchCodec.TryExtractHandle(msg) ?? 0);
            var current = Behavioral.Layouts.GetAudioHmiState(stateHandle);
            LastEvent = $"rhmi_get_state {current}";
            yield return BuildIntResult(EtchHashes.ResultRhmiGetState, current, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.VerGetVersion || typeHash == EtchHashes.CdsGetVersion)
        {
            var cds = typeHash == EtchHashes.CdsGetVersion;
            (int major, int minor, int revision) = cds || !FieldProfile ? (4, 0, 0) : (5, 3, 0);
            LastEvent = cds
                ? "cds_getVersion VersionInfo 4.0.0"
                : FieldProfile
                    ? "ver_getVersion VersionInfo 5.3.0"
                    : "ver_getVersion VersionInfo 4.0.0";
            yield return BuildVersionInfoResult(
                cds ? EtchHashes.ResultCdsGetVersion : EtchHashes.ResultVerGetVersion,
                replyTo,
                NextMsgId(),
                major,
                minor,
                revision);
            yield break;
        }

        if (typeHash == EtchHashes.InfoGetSystemInfo)
        {
            LastEvent = "info_getSystemInfo";
            yield return EtchCodec.EncodeTopStruct(
                EtchHashes.ResultInfoGetSystemInfo,
                [
                    (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(replyTo, forceI64: true)),
                    (EtchHashes.MessageId, EtchCodec.EncodeIntValue(NextMsgId(), forceI64: true)),
                    (EtchHashes.Result, EtchCodec.EncodeStringMap(
                        new Dictionary<string, string> { ["build"] = "F20_LabSim" })),
                ]);
            yield break;
        }

        if (typeHash == EtchHashes.ResultAvMultimediaButtonEvent)
        {
            MultimediaButtonResults++;
            LastEvent = "av_multimediaButtonEvent_result";
            yield break;
        }

        if (typeHash == EtchHashes.ResultAmOnAppEvent)
        {
            AppEventResults++;
            LastEvent = "am_onAppEvent_result";
            yield break;
        }

        UnhandledSeen++;
        var key = $"0x{typeHash:X8}";
        _unhandledTypeHashes[key] = _unhandledTypeHashes.TryGetValue(key, out var n) ? n + 1 : 1;
        var hints = ExtractPrintableTokens(msg, minLen: 4, maxKeep: 8);
        if (hints.Count > 0)
        {
            LastAppHintStrings = hints;
            LastEvent = $"etch_unhandled {key} hints={string.Join(',', hints)}";
        }
        else
        {
            LastEvent = $"etch_unhandled {key}";
        }
    }

    // The timer only wakes the writer; sample times come from the monotonic replay clock.
    public PeriodicTimer? CreateCdsTimer()
    {
        if (_replay != null) return new PeriodicTimer(TimeSpan.FromMilliseconds(10));
        var ms = Timing.CdsPushMs;
        if (Lab?.RequiresPeriodicTick == true && ms <= 0) ms = CdsPushCadence.FastMs;
        return ms > 0 ? new PeriodicTimer(TimeSpan.FromMilliseconds(ms)) : null;
    }

    // Called by the connection's single writer, never concurrently with OnEtchData.
    public IEnumerable<(ushort Source, byte[] Body)> CdsTick()
    {
        if (RequireAuthenticatedEtch && AuthState != SasAuthState.Authenticated) yield break;
        if (_replay != null)
        {
            foreach (var (target, json) in _replay.Due())
            {
                CdsEventsSent++;
                yield return (target.Source, BuildCdsPropertyEvent(target.Handle, target.Property, json,
                    target.Ident, NextMsgId()));
            }
            yield break;
        }
        Lab?.BeginTick();
        var nowTicks = Lab?.NowTicks() ?? 0;
        var labPush = Lab is not null && (Lab.RequiresPeriodicTick || Timing.CdsPushMs > 0);
        foreach (var (src, handle, property, ident) in _subscriptions)
        {
            if (labPush && Lab!.ShouldPush(property, nowTicks) == false) continue;
            if (!CdsValues.TryGetValue(property, out var value)) continue;
            CdsEventsSent++;
            Lab?.MarkPushed(property, nowTicks);
            yield return (src, BuildCdsPropertyEvent(handle, property, value, ident, NextMsgId()));
        }
        Lab?.ClearForcePush();
    }

    public IReadOnlyDictionary<string, int> SubscriptionCounts()
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (_, _, property, _) in _subscriptions)
            map[property] = map.TryGetValue(property, out var n) ? n + 1 : 1;
        return map;
    }

    private IEnumerable<byte[]> HandleCds(byte[] msg, uint typeHash, long replyTo, ushort phoneSrc)
    {
        var resultHash = typeHash == EtchHashes.CdsGetPropertyAsync
            ? EtchHashes.ResultCdsGetPropertyAsync
            : EtchHashes.ResultCdsAddPropertyChangedEventHandler;
        VoidAcksSent++;
        yield return BuildVoidResult(resultHash, replyTo, NextMsgId());

        var prop = EtchCodec.TryExtractStringField(msg, EtchHashes.PropertyName);
        if (string.IsNullOrEmpty(prop))
        {
            LastEvent = "cds_void_no_property";
            yield break;
        }

        if (!CdsValues.TryGetValue(prop, out var valueJson))
        {
            if (FieldProfile)
            {
                LastEvent = "cds_outside_field_catalog";
                yield break;
            }
            var leaf = prop.Contains('.') ? prop[(prop.LastIndexOf('.') + 1)..] : prop;
            valueJson = JsonSerializer.Serialize(new Dictionary<string, int> { [leaf] = 0 });
        }

        // AAIdrive resolves cds_onPropertyChangedEvent by ident, not by propertyName.
        // ident "0" is dropped, so vehicle.language never arrives and the default
        // "prefer car language" setting never starts Music/AM registration.
        var ident = EtchCodec.TryExtractStringField(msg, EtchHashes.Ident);
        if (string.IsNullOrEmpty(ident))
        {
            ident = ResolveCdsIdent(prop);
        }

        var handle = (int)(EtchCodec.TryExtractHandle(msg) ?? 10);
        _progress.Cds(phoneSrc, CdsPhase.ACTIVE);
        if (_replay?.Contains(prop) == true)
        {
            if (typeHash == EtchHashes.CdsAddPropertyChangedEventHandler)
            {
                _replay.Subscribe(new(phoneSrc, handle, prop, ident));
                LastEvent = "cds_replay_subscribed";
                yield break;
            }
            if (_replay.Read(prop) is not { } sample)
            {
                LastEvent = "cds_replay_no_sample_yet";
                yield break;
            }
            valueJson = sample;
        }
        if (Timing.CdsPushMs > 0 && typeHash == EtchHashes.CdsAddPropertyChangedEventHandler)
            _subscriptions.Add((phoneSrc, handle, prop, ident));
        CdsEventsSent++;
        LastEvent = $"cds_property_tx {prop} ident={ident}";
        yield return BuildCdsPropertyEvent(handle, prop, valueJson, ident, NextMsgId());
    }

    private string ResolveCdsIdent(string propertyName)
    {
        if (FieldProfile)
            return CdsFieldProfile.TryGet(propertyName, out var fieldIdent, out _) ? fieldIdent : "0";
        if (FieldCdsProfile.TryLoadActive(out var profile)
            && profile.TryGetValue(propertyName, out var entry)
            && !string.IsNullOrEmpty(entry.Ident))
        {
            return entry.Ident;
        }

        return _cdsIdents.TryGetValue(propertyName, out var ident) ? ident : "0";
    }

    private static Dictionary<string, string> BuildCdsValues(
        string vin,
        string? cdsProfilePath,
        bool loadDefaultCdsProfile)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vehicle.VIN"] = JsonSerializer.Serialize(new { VIN = vin }),
            ["vehicle.language"] = """{"language":1}""",
            ["vehicle.country"] = """{"country":4}""",
            ["vehicle.type"] = """{"type":15}""",
            ["hmi.iDrive"] = """{"iDrive":5}""",
        };

        if (!loadDefaultCdsProfile)
        {
            return map;
        }

        try
        {
            IReadOnlyDictionary<string, FieldCdsProperty> profile;
            if (!string.IsNullOrWhiteSpace(cdsProfilePath))
            {
                profile = FieldCdsProfile.LoadFile(Path.GetFullPath(cdsProfilePath));
            }
            else if (FieldCdsProfile.ResolveActivePath() is { } overridePath)
            {
                profile = FieldCdsProfile.LoadFile(overridePath);
            }
            else
            {
                profile = FieldCdsProfile.LoadDefaultEmbedded();
            }

            foreach (var (name, entry) in profile)
            {
                if (name == "vehicle.VIN")
                {
                    map[name] = JsonSerializer.Serialize(new { VIN = vin });
                }
                else
                {
                    map[name] = entry.PropertyValue;
                }
            }
        }
        catch
        {
            // Keep the minimal boot values when the profile cannot be loaded.
        }

        return map;
    }

    private static bool IsSasControlPlane(uint typeHash) =>
        typeHash == EtchHashes.SasCertificate
        || typeHash == EtchHashes.SasLogin
        || typeHash == EtchHashes.SasLogout
        || typeHash == EtchHashes.SasPermission;

    private static bool TryResolveEtchResultHash(uint typeHash, out uint resultHash)
    {
        if (typeHash == EtchHashes.RhmiGetCapabilities)
        {
            resultHash = EtchHashes.ResultRhmiGetCapabilities;
            return true;
        }

        if (typeHash == EtchHashes.RhmiCheckResource)
        {
            resultHash = EtchHashes.ResultRhmiCheckResource;
            return true;
        }

        if (typeHash == EtchHashes.RhmiSetResource)
        {
            resultHash = EtchHashes.ResultRhmiSetResource;
            return true;
        }

        if (typeHash == EtchHashes.RhmiGetState)
        {
            resultHash = EtchHashes.ResultRhmiGetState;
            return true;
        }

        if (typeHash == EtchHashes.CdsGetPropertyAsync)
        {
            resultHash = EtchHashes.ResultCdsGetPropertyAsync;
            return true;
        }

        if (typeHash == EtchHashes.CdsAddPropertyChangedEventHandler)
        {
            resultHash = EtchHashes.ResultCdsAddPropertyChangedEventHandler;
            return true;
        }

        if (typeHash == EtchHashes.VerGetVersion)
        {
            resultHash = EtchHashes.ResultVerGetVersion;
            return true;
        }

        if (typeHash == EtchHashes.CdsGetVersion)
        {
            resultHash = EtchHashes.ResultCdsGetVersion;
            return true;
        }

        if (TryMapCreate(typeHash, out resultHash, out _))
        {
            return true;
        }

        if (TryMapVoid(typeHash, out resultHash, out _))
        {
            return true;
        }

        resultHash = 0;
        return false;
    }

    private static bool TryMapCreate(uint? typeHash, out uint resultHash, out string kind)
    {
        resultHash = 0;
        kind = "";
        if (typeHash is null)
        {
            return false;
        }

        if (typeHash == EtchHashes.CdsCreate) { resultHash = EtchHashes.ResultCdsCreate; kind = "cds"; return true; }
        if (typeHash == EtchHashes.AmCreate) { resultHash = EtchHashes.ResultAmCreate; kind = "am"; return true; }
        if (typeHash == EtchHashes.RhmiCreate) { resultHash = EtchHashes.ResultRhmiCreate; kind = "rhmi"; return true; }
        if (typeHash == EtchHashes.AvCreate) { resultHash = EtchHashes.ResultAvCreate; kind = "av"; return true; }
        if (typeHash == EtchHashes.MapCreate) { resultHash = EtchHashes.ResultMapCreate; kind = "map"; return true; }
        if (typeHash == EtchHashes.RhmiCreateVersion) { resultHash = EtchHashes.ResultRhmiCreateVersion; kind = "rhmi_ver"; return true; }
        return false;
    }

    private void NoteVoidMethod(string voidName, byte[] msg, ushort phoneSrc)
    {
        switch (voidName)
        {
            case "am_registerApp":
                lock (_amGate) _progress.Am(phoneSrc, AmPhase.REGISTERED);
                AmRegisterAppSeen++;
                var app = AmRegisterAppDecoder.TryDecode(msg);
                if (app is not null)
                {
                    var iconId = Behavioral.NoteImages(msg, app.Name, "icon");
                    if (iconId is not null)
                    {
                        app = app with { IconId = iconId };
                    }

                    Behavioral.AmApps.Register(app);
                    var wireAppId = EtchCodec.TryExtractStringField(msg, EtchHashes.AppId);
                    if (!string.IsNullOrEmpty(wireAppId))
                    {
                        var preview = FakeMediaSourceProvider.FromConnectedApp(
                            app.Name, app.Package, app.Category);
                        RememberAmApp(phoneSrc, preview.Id, wireAppId);
                    }
                }
                else
                {
                    Behavioral.NoteImages(msg, "App", "icon");
                }

                break;
            case "rhmi_setData":
                RhmiSetDataSeen++;
                var decoded = RhmiSetDataDecoder.TryDecode(msg);
                var graphicKind = decoded?.ModelId is MusicRhmiSpine.ModelCover or MusicRhmiSpine.ModelAlbumArtSmall
                    ? "cover"
                    : "graphic";
                var graphicLabel = decoded?.StringValue;
                if (string.IsNullOrWhiteSpace(graphicLabel))
                {
                    graphicLabel = decoded is null
                        ? "Grafik"
                        : graphicKind == "cover" ? "Cover" : $"Modell {decoded.ModelId}";
                }

                var graphicId = Behavioral.NoteImages(msg, graphicLabel, graphicKind);
                if (decoded is not null)
                {
                    if (Behavioral.ShouldTreatSetDataAsMissing(decoded))
                    {
                        RhmiSetDataMissing++;
                        break;
                    }

                    Behavioral.ApplySetData(decoded);
                    if (graphicKind == "cover" && graphicId is not null && Behavioral.Music.CoverPresent)
                    {
                        Behavioral.Music.CoverImageId = graphicId;
                    }

                    RememberRhmiPhoneSrc(decoded.Handle, phoneSrc);
                    if (F20MusicSpine)
                    {
                        MaybeBootstrapMusicHandle(decoded.Handle, phoneSrc);
                    }
                }
                else if (EtchCodec.TryExtractHandle(msg) is long rawHandle)
                {
                    RememberRhmiPhoneSrc((int)rawHandle, phoneSrc);
                    if (F20MusicSpine)
                    {
                        MaybeBootstrapMusicHandle((int)rawHandle, phoneSrc);
                    }
                }

                break;
            case "rhmi_setProperty":
                RhmiSetPropertySeen++;
                NoteLayoutProperty(msg);
                Behavioral.NoteSetProperty();
                break;
            case "rhmi_initialize":
                _progress.Rhmi(phoneSrc, RhmiPhase.INITIALIZED);
                RhmiInitializeSeen++;
                var initHandle = EtchCodec.TryExtractHandle(msg);
                if (initHandle is long ih)
                {
                    Behavioral.NoteRhmiInitialize((int)ih);
                    Behavioral.Layouts.EnsureDefaultAudioState((int)ih);
                }
                else if (Behavioral.MusicHandleCreated)
                {
                    Behavioral.NoteMusicInitialize();
                }

                break;
            case "am_addAppEventHandler":
                lock (_amGate) _progress.Am(phoneSrc, AmPhase.HANDLER_ADDED);
                AmAddAppEventHandlerSeen++;
                RememberAmIdent(phoneSrc, EtchCodec.TryExtractStringField(msg, EtchHashes.Ident));
                break;
            case "rhmi_addActionEventHandler":
                RememberRhmiActionIdent(msg);
                break;
            case "rhmi_addHmiEventHandler":
                if (EtchCodec.TryExtractHandle(msg) is long hmiHandle)
                {
                    _rhmiHmiEventHandles.Add((int)hmiHandle);
                }

                break;
            case "rhmi_ackActionEvent":
                var actionId = EtchCodec.TryExtractIntFieldPublic(msg, EtchHashes.ActionId);
                if (actionId is not null)
                {
                    Behavioral.ApplyAction((int)actionId.Value);
                }

                break;
            case "rhmi_triggerEvent":
                var eventId = EtchCodec.TryExtractIntFieldPublic(msg, EtchHashes.EventId);
                if (eventId is not null)
                {
                    Behavioral.ApplySemantic(new RhmiSemanticEvent
                    {
                        Layer = "rhmi",
                        Event = "triggerEvent",
                        EventId = (int)eventId.Value,
                    });
                }

                break;
            case "av_requestConnection":
                Behavioral.OnAvRequestConnection(deny: false);
                break;
            case "av_requestPlayerState":
                break;
        }

        // Best-effort: surface printable tokens so lab logs show whether AAIdrive
        // media-app names ride these voids (full Etch struct parse still Partial).
        if (voidName is "am_registerApp" or "rhmi_setData" or "rhmi_setProperty")
        {
            var hints = ExtractPrintableTokens(msg, minLen: 4, maxKeep: 12);
            if (hints.Count > 0)
            {
                LastAppHintStrings = hints;
            }

            LastEvent = hints.Count > 0
                ? $"{voidName}_void_ok hints={string.Join(',', hints)}"
                : $"{voidName}_void_ok";
        }
        else
        {
            LastEvent = $"{voidName}_void_ok";
        }
    }

    private void RememberRhmiPhoneSrc(int handle, ushort phoneSrc)
    {
        _defaultRhmiPhoneSrc = phoneSrc;
        _rhmiPhoneSrcByHandle[handle] = phoneSrc;
    }

    private void MaybeBootstrapMusicHandle(int handle, ushort phoneSrc)
    {
        if (handle is not (MusicRhmiSpine.MusicHandle or >= 10 and <= 40))
        {
            return;
        }

        Behavioral.Apps.Register(handle, MusicRhmiSpine.MusicAppId);
        Behavioral.NoteMusicRegistration(handle);
        Behavioral.Layouts.EnsureMusicLayout(handle);
        _rhmiPhoneSrcByHandle[handle] = phoneSrc;
    }

    private IEnumerable<byte[]> SpineOutboundAfterVoid(string voidName, byte[] msg, ushort phoneSrc)
    {
        if (!F20MusicSpine)
        {
            yield break;
        }

        if (voidName == "av_requestConnection")
        {
            var handle = (int)(EtchCodec.TryExtractHandle(msg)
                ?? Behavioral.AvHandle
                ?? _avClient?.Handle
                ?? 1);
            Behavioral.OnAvRequestConnection(deny: false);
            AvConnectionGrantsSent++;
            LastEvent = $"av_connectionGranted handle={handle}";
            yield return BuildAvConnectionGrantedEvent(handle, NextMsgId());
        }
    }

    private void NoteLayoutProperty(byte[] msg)
    {
        var handle = EtchCodec.TryExtractHandle(msg);
        var target = EtchCodec.TryExtractIntFieldPublic(msg, EtchHashes.ComponentId);
        var property = EtchCodec.TryExtractIntFieldPublic(msg, EtchHashes.PropertyId);
        if (handle is null || target is null || property is null)
        {
            return;
        }

        var prop = (int)property.Value;
        var h = (int)handle.Value;
        var component = (int)target.Value;
        if (prop == 6)
        {
            var width = EtchCodec.TryExtractStringField(msg, EtchHashes.Value)
                ?? EtchCodec.TryExtractStringField(msg, EtchHashes.PropertyValue);
            if (width is { Length: > 0 })
            {
                Behavioral.Layouts.NoteListColumnWidth(h, component, width);
            }

            return;
        }

        var value = EtchCodec.TryExtractBoolField(msg, EtchHashes.Value)
            ?? EtchCodec.TryExtractBoolField(msg, EtchSdbm.Hash("propertyValue"));
        if (value is null)
        {
            return;
        }

        Behavioral.Layouts.NoteProperty(h, component, prop, value.Value);
    }

    private static bool ContainsHash(ReadOnlySpan<byte> msg, uint hash)
    {
        Span<byte> needle = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(needle, hash);
        return msg.IndexOf(needle) >= 0;
    }

    private static string? TryExtractResourceDigest(byte[] msg)
    {
        // Wire carries MD5 as TC_BYTES or hex/ascii in printable tokens.
        var bytes = EtchCodec.TryExtractBytesField(msg, EtchHashes.Hash)
                    ?? EtchCodec.TryExtractBytesField(msg, EtchHashes.Data);
        if (bytes is { Length: 16 or 32 })
        {
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        var hints = ExtractPrintableTokens(msg, minLen: 32, maxKeep: 4);
        foreach (var h in hints)
        {
            if (h.Length is 32 or 64 && h.All(Uri.IsHexDigit))
            {
                return h.ToLowerInvariant();
            }
        }

        return null;
    }

    private static List<string> ExtractPrintableTokens(byte[] msg, int minLen, int maxKeep)
    {
        var tokens = new List<string>();
        var cur = new System.Text.StringBuilder();
        foreach (var b in msg)
        {
            if (b is >= 32 and < 127)
            {
                cur.Append((char)b);
                continue;
            }

            if (cur.Length >= minLen)
            {
                tokens.Add(cur.ToString());
                if (tokens.Count >= maxKeep)
                {
                    return tokens;
                }
            }

            cur.Clear();
        }

        if (cur.Length >= minLen && tokens.Count < maxKeep)
        {
            tokens.Add(cur.ToString());
        }

        return tokens;
    }

    private static bool TryMapVoid(uint? typeHash, out uint resultHash, out string name)
    {
        resultHash = 0;
        name = "";
        if (typeHash is null)
        {
            return false;
        }

        if (typeHash == EtchHashes.RhmiSetData) { resultHash = EtchHashes.ResultRhmiSetData; name = "rhmi_setData"; return true; }
        if (typeHash == EtchHashes.RhmiSetProperty) { resultHash = EtchHashes.ResultRhmiSetProperty; name = "rhmi_setProperty"; return true; }
        if (typeHash == EtchHashes.RhmiInitialize) { resultHash = EtchHashes.ResultRhmiInitialize; name = "rhmi_initialize"; return true; }
        if (typeHash == EtchHashes.AmRegisterApp) { resultHash = EtchHashes.ResultAmRegisterApp; name = "am_registerApp"; return true; }
        if (typeHash == EtchHashes.AmAddAppEventHandler) { resultHash = EtchHashes.ResultAmAddAppEventHandler; name = "am_addAppEventHandler"; return true; }
        if (typeHash == EtchHashes.AmShowLoadingHint) { resultHash = EtchHashes.ResultAmShowLoadingHint; name = "am_showLoadingHint"; return true; }
        if (typeHash == EtchHashes.AmShowLoadedSuccessHint) { resultHash = EtchHashes.ResultAmShowLoadedSuccessHint; name = "am_showLoadedSuccessHint"; return true; }
        if (typeHash == EtchHashes.AmShowLoadedFailHint) { resultHash = EtchHashes.ResultAmShowLoadedFailHint; name = "am_showLoadedFailHint"; return true; }
        if (typeHash == EtchHashes.SasLogout) { resultHash = EtchHashes.ResultSasLogout; name = "sas_logout"; return true; }
        if (typeHash == EtchHashes.AvRequestConnection) { resultHash = EtchHashes.ResultAvRequestConnection; name = "av_requestConnection"; return true; }
        if (typeHash == EtchHashes.AvRequestPlayerState)
        {
            resultHash = EtchHashes.ResultAvRequestPlayerState;
            name = "av_requestPlayerState";
            return true;
        }

        if (typeHash == EtchHashes.RhmiAckActionEvent) { resultHash = EtchHashes.ResultRhmiAckActionEvent; name = "rhmi_ackActionEvent"; return true; }
        if (typeHash == EtchHashes.RhmiTriggerEvent) { resultHash = EtchHashes.ResultRhmiTriggerEvent; name = "rhmi_triggerEvent"; return true; }
        if (typeHash == EtchHashes.RhmiAddActionEventHandler)
        {
            resultHash = EtchHashes.ResultRhmiAddActionEventHandler;
            name = "rhmi_addActionEventHandler";
            return true;
        }

        if (typeHash == EtchHashes.RhmiAddHmiEventHandler)
        {
            resultHash = EtchHashes.ResultRhmiAddHmiEventHandler;
            name = "rhmi_addHmiEventHandler";
            return true;
        }

        return false;
    }

    private long NextMsgId()
    {
        var id = Interlocked.Increment(ref _msgSeq);
        return id > 0 ? id : throw new OverflowException("Etch message ID sequence exhausted.");
    }

    private void RememberAmCreate(ushort src, int handle)
    {
        lock (_amGate)
        {
            if (_amEndpoints.TryGetValue(src, out var endpoint))
            {
                endpoint.Handle = handle;
                return;
            }

            _amEndpoints[src] = new AmEndpoint(src, handle);
        }
    }

    private void RememberAmIdent(ushort src, string? ident)
    {
        if (string.IsNullOrEmpty(ident))
        {
            return;
        }

        lock (_amGate)
        {
            if (_amEndpoints.TryGetValue(src, out var endpoint))
            {
                endpoint.Ident = ident;
            }
        }
    }

    private void RememberAmApp(ushort src, string previewId, string wireAppId)
    {
        lock (_amGate)
        {
            var index = _amApps.FindIndex(app =>
                app.Src == src && string.Equals(app.PreviewId, previewId, StringComparison.Ordinal));
            var entry = new AmRegistration(src, previewId, wireAppId);
            if (index >= 0)
            {
                _amApps[index] = entry;
            }
            else
            {
                _amApps.Add(entry);
            }
        }
    }

    private sealed record AvClient(ushort Src, int Handle);

    private sealed class AmEndpoint(ushort src, int handle)
    {
        public ushort Src { get; } = src;
        public int Handle { get; set; } = handle;
        public string? Ident { get; set; }
    }

    private sealed record AmRegistration(ushort Src, string PreviewId, string WireAppId);

    /// <summary>
    /// AcceptAny → true. Observe → always true (logs verify). Strict → true only if VALID.
    /// </summary>
    private bool TryVerifyLogin()
    {
        if (VerifyMode == SasVerifyMode.AcceptAny)
        {
            LastVerify = null;
            return true;
        }

        if (_lastCertBlob is null || _lastLoginSig is null)
        {
            LastVerify = new SasVerifyResult(
                Verdict: "MISSING_CERT_OR_SIG",
                RsaVerifyOk: false,
                DigestMatch: false,
                Transform: SasPad.ChallengeTransform(_challenge, PadU32),
                SignatureLength: _lastLoginSig?.Length ?? 0,
                CertCount: 0,
                SignerSubject: null,
                Pkcs1: null);
            if (VerifyMode == SasVerifyMode.Strict)
            {
                LastEvent = "sas_login_missing_cert_or_sig";
                return false;
            }

            // Observe: still accept, but verdict is logged for lab evidence.
            return true;
        }

        LastVerify = SasVerify.VerifySession(_lastCertBlob, _challenge, _lastLoginSig, PadU32);
        if (VerifyMode == SasVerifyMode.Observe)
        {
            return true;
        }

        return LastVerify.RsaVerifyOk && LastVerify.Verdict == "VALID";
    }

    private static IReadOnlyDictionary<string, string> ResolveCapabilities(RhmiCapabilitiesSource source)
    {
        if (source == RhmiCapabilitiesSource.LabStub)
        {
            return LabCapabilities;
        }

        if (FieldCapabilities.TryLoad(out var field))
        {
            return field;
        }

        // Fixture missing (unusual) — keep lab map rather than crashing listen.
        return LabCapabilities;
    }

    private void RememberRhmiActionIdent(byte[] msg)
    {
        if (EtchCodec.TryExtractHandle(msg) is not long handle)
        {
            return;
        }

        var ident = EtchCodec.TryExtractStringField(msg, EtchHashes.Ident);
        if (!string.IsNullOrEmpty(ident))
        {
            _rhmiActionIdents[(int)handle] = ident;
        }
    }

    private static IReadOnlyDictionary<int, object>? DefaultActionArgs(int actionId)
    {
        // F20-MEASURED / DESCRIPTION-FACT: args[99] on toolbar press vs mark.
        if (actionId is >= 198 and <= 207)
        {
            return new Dictionary<int, object> { [99] = true };
        }

        if (actionId is >= 238 and <= 243)
        {
            return new Dictionary<int, object> { [99] = false };
        }

        return null;
    }

    private static byte[] FreshChallenge()
    {
        while (true)
        {
            var ch = RandomNumberGenerator.GetBytes(16);
            if (ch.Any(b => b != 0))
            {
                return ch;
            }
        }
    }

    private static void AppendU32(List<byte> body, uint v)
    {
        var buf = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buf, v);
        body.AddRange(buf);
    }

    private static void AppendI64(List<byte> body, long v)
    {
        var buf = new byte[8];
        BinaryPrimitives.WriteInt64BigEndian(buf, v);
        body.AddRange(buf);
    }
}
