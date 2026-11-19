using System.Buffers.Binary;
using System.Security.Cryptography;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Lab HU Etch/SAS responder — port of bt-analyzer <c>bcl_etch_stub.EtchSasCdsStub</c>
/// stage <c>f20_full</c>: silent on OPEN; challenge/login/caps/create on DATA.
/// No crypto verification.
/// </summary>
public sealed class EtchSasStub
{
    private readonly Dictionary<int, EtchChannelReassembler> _channels = new();
    private readonly byte[] _challenge;
    private int _msgSeq = 200;
    private int _nextHandle = 10;

    public EtchSasStub(byte[]? challenge = null)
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
    }

    public bool Enabled { get; set; } = true;
    public int OpensSeen { get; private set; }
    public int CertsSeen { get; private set; }
    public int ChallengesSent { get; private set; }
    public int LoginsSeen { get; private set; }
    public int CapsSent { get; private set; }
    public int HandlesCreated { get; private set; }
    public string LastEvent { get; private set; } = "idle";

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

    /// <summary>Real F20: only outer DATAACK on OPEN — stub returns no Etch body.</summary>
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

        // Wire-exact F20 _result_sas_certificate (59 B Etch / 67 B wrapped).
        var body = new List<byte> { EtchCodec.Version, EtchCodec.TcInt };
        AppendU32(body, EtchHashes.ResultSasCertificate);
        body.Add(0x03); // nfields
        body.Add(EtchCodec.TcInt);
        AppendU32(body, EtchHashes.Result);
        body.Add(EtchCodec.TcBytes);
        body.Add(0x10); // tiny length 16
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

    public static byte[] BuildSasLoginOkPayload(long inReplyTo, long msgId)
    {
        // Wire-exact F20 _result_sas_login VOID (36 B Etch / 44 B wrapped).
        var body = new List<byte> { EtchCodec.Version, EtchCodec.TcInt };
        AppendU32(body, EtchHashes.ResultSasLogin);
        body.Add(0x02);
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
        EtchCodec.EncodeTopStruct(
            resultTypeHash,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(inReplyTo, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Result, EtchCodec.EncodeIntValue(handle)),
            ]);

    private IEnumerable<byte[]> HandleMessage(byte[] msg)
    {
        var typeHash = EtchCodec.TryExtractTypeHash(msg);
        var replyTo = EtchCodec.TryExtractMessageId(msg) ?? 1;

        if (typeHash == EtchHashes.SasCertificate)
        {
            CertsSeen++;
            ChallengesSent++;
            LastEvent = "sas_challenge_tx";
            yield return BuildSasChallengePayload(_challenge, replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.SasLogin)
        {
            LoginsSeen++;
            LastEvent = "sas_login_ok_tx";
            yield return BuildSasLoginOkPayload(replyTo, NextMsgId());
            yield break;
        }

        if (typeHash == EtchHashes.RhmiGetCapabilities)
        {
            CapsSent++;
            LastEvent = "rhmi_capabilities_tx";
            yield return BuildRhmiCapabilitiesPayload(LabCapabilities, replyTo, NextMsgId());
            yield break;
        }

        if (TryMapCreate(typeHash, out var resultHash))
        {
            var handle = _nextHandle++;
            HandlesCreated++;
            LastEvent = $"handle_created {handle}";
            yield return BuildCreateHandlePayload(resultHash, handle, replyTo, NextMsgId());
            yield break;
        }

        LastEvent = $"etch_unhandled 0x{typeHash:X8}";
    }

    private static bool TryMapCreate(uint? typeHash, out uint resultHash)
    {
        resultHash = 0;
        if (typeHash is null)
        {
            return false;
        }

        if (typeHash == EtchHashes.CdsCreate)
        {
            resultHash = EtchHashes.ResultCdsCreate;
            return true;
        }

        if (typeHash == EtchHashes.AmCreate)
        {
            resultHash = EtchHashes.ResultAmCreate;
            return true;
        }

        if (typeHash == EtchHashes.RhmiCreate)
        {
            resultHash = EtchHashes.ResultRhmiCreate;
            return true;
        }

        if (typeHash == EtchHashes.AvCreate)
        {
            resultHash = EtchHashes.ResultAvCreate;
            return true;
        }

        return false;
    }

    private int NextMsgId() => ++_msgSeq;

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
