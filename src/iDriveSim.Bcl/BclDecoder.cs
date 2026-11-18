using System.Buffers.Binary;
using iDriveSim.Core.Evidence;
using iDriveSim.Protocols.Framing;
using iDriveSim.Protocols.Messages;

namespace iDriveSim.Bcl;

public sealed class BclFeedResult
{
    public List<BclFrame> Frames { get; } = new();
    public int SessionInits { get; set; }
    public int KnockEnvelopes { get; set; }
    public bool Incomplete { get; set; }
    public ProtocolParseError? Error { get; set; }
    public List<UnknownProtocolMessage> Unknowns { get; } = new();
}

/// <summary>
/// Streaming BCL decoder (clean-room C# from documented framer mechanics).
/// Evidence: FACT for parser mechanics; wire behaviour tagged per profile.
/// </summary>
public sealed class BclDecoder : IFrameDecoder<BclFrame>
{
    private readonly List<byte> _buffer = new();
    private readonly int _maxPayload;
    private readonly bool _strictMaxPayload;
    private ProtocolParseError? _stickyError;

    public BclDecoder(int maxPayload = BclConstants.MaxPayloadDesk, bool strictMaxPayload = true)
    {
        _maxPayload = maxPayload;
        _strictMaxPayload = strictMaxPayload;
    }

    public BclFeedResult LastResult { get; private set; } = new();

    public void Reset()
    {
        _buffer.Clear();
        _stickyError = null;
        LastResult = new BclFeedResult();
    }

    public IReadOnlyList<BclFrame> Feed(ReadOnlyMemory<byte> data)
    {
        var result = FeedDetailed(data.Span);
        return result.Frames;
    }

    public BclFeedResult FeedDetailed(ReadOnlySpan<byte> data)
    {
        var result = new BclFeedResult();
        if (_stickyError is not null)
        {
            result.Error = _stickyError;
            LastResult = result;
            return result;
        }

        for (var i = 0; i < data.Length; i++)
        {
            _buffer.Add(data[i]);
        }

        while (true)
        {
            if (_buffer.Count >= BclConstants.InitMagic.Length &&
                _buffer[0] == BclConstants.InitMagic[0] &&
                _buffer[1] == BclConstants.InitMagic[1] &&
                _buffer[2] == BclConstants.InitMagic[2] &&
                _buffer[3] == BclConstants.InitMagic[3])
            {
                _buffer.RemoveRange(0, BclConstants.InitMagic.Length);
                result.SessionInits++;
                continue;
            }

            // Consume Silent-HU 56-B knock envelope before BCL header parse —
            // otherwise DEADBEEF is misread as cmd/src/dest/len and poisons the buffer.
            if (LooksLikeKnockEnvelopePrefix(_buffer))
            {
                if (_buffer.Count < BclConstants.KnockEnvelopeSize)
                {
                    result.Incomplete = true;
                    break;
                }

                if (TryConsumeKnockEnvelope(_buffer, out var envelopeLen))
                {
                    _buffer.RemoveRange(0, envelopeLen);
                    result.KnockEnvelopes++;
                    continue;
                }
            }

            if (_buffer.Count < BclConstants.HeaderSize)
            {
                result.Incomplete = _buffer.Count > 0;
                break;
            }

            var header = _buffer.GetRange(0, BclConstants.HeaderSize).ToArray();
            var cmdVal = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(0));
            var src = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(2));
            var dest = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(4));
            var length = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(6));

            if (_strictMaxPayload && length > _maxPayload)
            {
                _stickyError = new ProtocolParseError(
                    ProtocolParseErrorKind.PayloadTooLarge,
                    $"payload length {length} > max {_maxPayload}",
                    header);
                result.Error = _stickyError;
                break;
            }

            var total = BclConstants.HeaderSize + length;
            if (_buffer.Count < total)
            {
                result.Incomplete = true;
                break;
            }

            var raw = _buffer.GetRange(0, total).ToArray();
            _buffer.RemoveRange(0, total);
            var payload = raw.AsSpan(BclConstants.HeaderSize).ToArray();

            var known = Enum.IsDefined(typeof(BclCommand), cmdVal) && cmdVal != (ushort)BclCommand.Unknown;
            var command = known ? (BclCommand)cmdVal : BclCommand.Unknown;

            EvidenceMetadata evidence;
            if (!known)
            {
                evidence = EvidenceMetadata.Unknown($"unknown BCL cmd 0x{cmdVal:X4}", ImplementationStatus.Implemented);
                result.Unknowns.Add(new UnknownProtocolMessage
                {
                    Protocol = "BCL",
                    Raw = raw,
                    Reason = $"unknown command 0x{cmdVal:X4}"
                });
            }
            else
            {
                evidence = EvidenceMetadata.Fact("bcl-decoder", "parsed frame");
            }

            result.Frames.Add(new BclFrame(command, src, dest, length, payload, raw, evidence, cmdVal));
        }

        LastResult = result;
        return result;
    }

    internal static bool LooksLikeKnockEnvelopePrefix(List<byte> buffer) =>
        buffer.Count >= 6 &&
        buffer[0] == BclConstants.KnockEnvelopeMagic[0] &&
        buffer[1] == BclConstants.KnockEnvelopeMagic[1] &&
        buffer[2] == BclConstants.KnockEnvelopeMagic[2] &&
        buffer[3] == BclConstants.KnockEnvelopeMagic[3] &&
        buffer[4] == BclConstants.KnockEnvelopeTag[0] &&
        buffer[5] == BclConstants.KnockEnvelopeTag[1];

    /// <summary>
    /// LAB_SILENT_HU_INIT_KNOCK layout:
    /// deadbeef | dead | u32LE(1) | 2c 01 01 | UUID-ascii | 00 | deadbeefbeef
    /// </summary>
    internal static bool TryConsumeKnockEnvelope(List<byte> buffer, out int length)
    {
        length = 0;
        if (buffer.Count < BclConstants.KnockEnvelopeSize || !LooksLikeKnockEnvelopePrefix(buffer))
        {
            return false;
        }

        var slice = buffer.GetRange(0, BclConstants.KnockEnvelopeSize);
        var hasUuid = ContainsSequence(slice, BclConstants.KnockUuidSerial);
        var hasTrailer = ContainsSequence(slice, BclConstants.KnockEnvelopeTrailer);
        if (!hasUuid || !hasTrailer)
        {
            return false;
        }

        length = BclConstants.KnockEnvelopeSize;
        return true;
    }

    private static bool ContainsSequence(List<byte> haystack, ReadOnlySpan<byte> needle)
    {
        if (needle.Length == 0 || haystack.Count < needle.Length)
        {
            return false;
        }

        for (var i = 0; i <= haystack.Count - needle.Length; i++)
        {
            var ok = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    ok = false;
                    break;
                }
            }

            if (ok)
            {
                return true;
            }
        }

        return false;
    }
}
