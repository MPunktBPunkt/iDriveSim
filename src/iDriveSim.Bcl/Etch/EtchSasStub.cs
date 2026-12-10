using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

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
    private byte[]? _lastCertBlob;
    private byte[]? _lastLoginSig;
    private int _msgSeq = 200;
    private int _nextHandle = 10;

    public EtchSasStub(
        byte[]? challenge = null,
        string? vin = null,
        SasVerifyMode verifyMode = SasVerifyMode.AcceptAny,
        uint padU32 = SasPad.AppAuthPadU32,
        SimulatorMode simulatorMode = SimulatorMode.LabStub,
        RhmiBehavioralSimulator? behavioral = null,
        RhmiCapabilitiesSource capabilitiesSource = RhmiCapabilitiesSource.FieldB3)
    {
        _challenge = challenge ?? FreshChallenge();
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

        Vin = vin ?? "WBA1S51080V838304";
        CdsValues = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vehicle.VIN"] = JsonSerializer.Serialize(new { VIN = Vin }),
            ["vehicle.language"] = """{"language":1}""",
            ["vehicle.country"] = """{"country":4}""",
            ["vehicle.type"] = """{"type":15}""",
            ["hmi.iDrive"] = """{"iDrive":5}""",
        };
    }

    public string Vin { get; }
    public IDictionary<string, string> CdsValues { get; }
    public SasVerifyMode VerifyMode { get; }
    public uint PadU32 { get; }
    public SimulatorMode Mode { get; }
    public RhmiCapabilitiesSource CapabilitiesSource { get; }
    public IReadOnlyDictionary<string, string> ActiveCapabilities => _capabilities;
    /// <summary>RHMI/AM/Music behavioural model (Handle 23 spine + resource cache).</summary>
    public RhmiBehavioralSimulator Behavioral { get; }
    public SasAuthState AuthState { get; private set; } = SasAuthState.AuthIdle;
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
    public int RhmiSetPropertySeen { get; private set; }
    public int RhmiInitializeSeen { get; private set; }
    public int AmAddAppEventHandlerSeen { get; private set; }
    /// <summary>Best-effort ASCII tokens from last registerApp/setData payloads.</summary>
    public IReadOnlyList<string> LastAppHintStrings { get; private set; } = Array.Empty<string>();
    public int AmCreateSeen { get; private set; }
    public int RhmiCreateSeen { get; private set; }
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

        OpensSeen++;
        LastEvent = $"etch_open_silent src={phoneSrc}";
        return Array.Empty<byte[]>();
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
            replies.AddRange(HandleMessage(msg));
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
    public static byte[] BuildVersionInfoResult(uint resultTypeHash, long inReplyTo, long msgId) =>
        EtchCodec.EncodeTopStruct(
            resultTypeHash,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(inReplyTo, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Result, EtchCodec.EncodeNestedStruct(
                    EtchHashes.VersionInfo,
                    [
                        (EtchHashes.Major, EtchCodec.EncodeIntValue(4)),
                        (EtchHashes.Minor, EtchCodec.EncodeIntValue(0)),
                        (EtchHashes.Revision, EtchCodec.EncodeIntValue(0)),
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

    private IEnumerable<byte[]> HandleMessage(byte[] msg)
    {
        var typeHash = EtchCodec.TryExtractTypeHash(msg);
        var replyTo = EtchCodec.TryExtractMessageId(msg) ?? 1;
        if (typeHash is null)
        {
            LastEvent = "etch_no_type";
            yield break;
        }

        if (typeHash == EtchHashes.SasCertificate)
        {
            CertsSeen++;
            AuthState = SasAuthState.CertificateReceived;
            _lastCertBlob = EtchCodec.TryExtractBytesField(msg, EtchHashes.Data);
            ChallengesSent++;
            AuthState = SasAuthState.ChallengeSent;
            LastEvent = "sas_challenge_tx";
            yield return BuildSasChallengePayload(_challenge, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.SasLogin)
        {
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
            LastEvent = CapabilitiesSource == RhmiCapabilitiesSource.FieldB3
                ? $"rhmi_capabilities_tx field_n={_capabilities.Count}"
                : $"rhmi_capabilities_tx lab_n={_capabilities.Count}";
            yield return BuildRhmiCapabilitiesPayload(_capabilities, replyTo, NextMsgId());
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
            var handle = _nextHandle++;
            HandlesCreated++;
            switch (createKind)
            {
                case "am":
                    AmCreateSeen++;
                    break;
                case "rhmi":
                    RhmiCreateSeen++;
                    break;
                case "av":
                    Behavioral.OnAvCreate(handle);
                    break;
            }

            if (createKind == "rhmi")
            {
                var appId = EtchCodec.TryExtractStringField(msg, EtchSdbm.Hash("id"));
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
            }

            LastEvent = $"handle_created {handle} kind={createKind}";
            yield return BuildCreateHandlePayload(createResult, handle, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.RhmiCheckResource)
        {
            var digest = TryExtractResourceDigest(msg);
            // AAIdrive registers Spotify/YouTube only after checkResource returns.
            // A miss starts a DESCRIPTION/TEXTDB/IMAGEDB upload and never reaches
            // am_registerApp. The field car answered every probe as a cache hit.
            if (digest is not null && CapabilitiesSource != RhmiCapabilitiesSource.LabStub)
            {
                Behavioral.Resources.SeedAvailable(digest);
            }

            // No digest: seeded Music DESCRIPTION when available.
            // LabStub without seed stays false.
            string? probe = digest;
            if (probe is null
                && Behavioral.Resources.Lookup(MusicRhmiSpine.DescriptionMd5Hex)
                   == RhmiResourceStatus.Available)
            {
                probe = MusicRhmiSpine.DescriptionMd5Hex;
            }

            var hit = Behavioral.Resources.Check(probe);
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
            VoidAcksSent++;
            RhmiSetResourceSeen++;
            var digest = TryExtractResourceDigest(msg) ?? MusicRhmiSpine.DescriptionMd5Hex;
            Behavioral.Resources.MarkUploaded(digest);
            Behavioral.NoteImages(msg, "Ressource", "resource");
            LastEvent = "rhmi_set_resource_ok";
            yield return BuildVoidResult(EtchHashes.ResultRhmiSetResource, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.CdsGetPropertyAsync
            || typeHash == EtchHashes.CdsAddPropertyChangedEventHandler)
        {
            foreach (var pkt in HandleCds(msg, typeHash.Value, replyTo))
            {
                yield return pkt;
            }

            yield break;
        }

        if (TryMapVoid(typeHash, out var voidResult, out var voidName))
        {
            VoidAcksSent++;
            NoteVoidMethod(voidName, msg);
            yield return BuildVoidResult(voidResult, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.RhmiGetState)
        {
            LastEvent = "rhmi_get_state";
            yield return BuildIntResult(EtchHashes.ResultRhmiGetState, 0, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.VerGetVersion || typeHash == EtchHashes.CdsGetVersion)
        {
            var cds = typeHash == EtchHashes.CdsGetVersion;
            LastEvent = cds ? "cds_getVersion VersionInfo 4.0.0" : "ver_getVersion VersionInfo 4.0.0";
            yield return BuildVersionInfoResult(
                cds ? EtchHashes.ResultCdsGetVersion : EtchHashes.ResultVerGetVersion,
                replyTo,
                NextMsgId());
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

    private IEnumerable<byte[]> HandleCds(byte[] msg, uint typeHash, long replyTo)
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
            var leaf = prop.Contains('.') ? prop[(prop.LastIndexOf('.') + 1)..] : prop;
            valueJson = JsonSerializer.Serialize(new Dictionary<string, int> { [leaf] = 0 });
        }

        // AAIdrive resolves cds_onPropertyChangedEvent by ident, not by propertyName.
        // ident "0" is dropped, so vehicle.language never arrives and the default
        // "prefer car language" setting never starts Music/AM registration.
        var ident = EtchCodec.TryExtractStringField(msg, EtchHashes.Ident);
        if (string.IsNullOrEmpty(ident))
        {
            ident = KnownCdsIdent(prop);
        }

        var handle = (int)(EtchCodec.TryExtractHandle(msg) ?? 10);
        CdsEventsSent++;
        LastEvent = $"cds_property_tx {prop} ident={ident}";
        yield return BuildCdsPropertyEvent(handle, prop, valueJson, ident, NextMsgId());
    }

    /// <summary>IDriveConnectKit CDSProperty idents, used when a request omits the field.</summary>
    private static string KnownCdsIdent(string propertyName) => propertyName switch
    {
        "vehicle.country" => "82",
        "vehicle.language" => "83",
        "vehicle.type" => "84",
        "vehicle.unitSpeed" => "85",
        "vehicle.units" => "86",
        "vehicle.VIN" => "87",
        "hmi.iDrive" => "95",
        _ => "0",
    };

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

    private void NoteVoidMethod(string voidName, byte[] msg)
    {
        switch (voidName)
        {
            case "am_registerApp":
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
                }
                else
                {
                    Behavioral.NoteImages(msg, "App", "icon");
                }

                break;
            case "rhmi_setData":
                RhmiSetDataSeen++;
                var decoded = RhmiSetDataDecoder.TryDecode(msg);
                var graphicKind = decoded?.ModelId == MusicRhmiSpine.ModelCover ? "cover" : "graphic";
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
                    Behavioral.ApplySetData(decoded);
                    if (graphicKind == "cover" && graphicId is not null && Behavioral.Music.CoverPresent)
                    {
                        Behavioral.Music.CoverImageId = graphicId;
                    }
                }

                break;
            case "rhmi_setProperty":
                RhmiSetPropertySeen++;
                break;
            case "rhmi_initialize":
                RhmiInitializeSeen++;
                var initHandle = EtchCodec.TryExtractHandle(msg);
                if (initHandle is long ih && Behavioral.Apps.IsMusicHandle((int)ih))
                {
                    Behavioral.NoteMusicInitialize();
                }
                else if (initHandle is null && Behavioral.MusicHandleCreated)
                {
                    Behavioral.NoteMusicInitialize();
                }

                break;
            case "am_addAppEventHandler":
                AmAddAppEventHandlerSeen++;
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

    private static string? TryExtractResourceDigest(byte[] msg)
    {
        // Wire carries MD5 as TC_BYTES or hex/ascii in printable tokens.
        var bytes = EtchCodec.TryExtractBytesField(msg, EtchHashes.Hash)
                    ?? EtchCodec.TryExtractBytesField(msg, EtchHashes.Data);
        if (bytes is { Length: 16 })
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

    private int NextMsgId() => ++_msgSeq;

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
