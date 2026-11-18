using System.Buffers.Binary;
using iDriveSim.Core.Evidence;
using iDriveSim.Protocols.Framing;

namespace iDriveSim.Bcl;

public sealed class BclEncoder : IFrameEncoder<BclFrame>
{
    private readonly int _maxPayload;

    public BclEncoder(int maxPayload = BclConstants.MaxPayloadDesk) => _maxPayload = maxPayload;

    public byte[] Encode(BclFrame message) => Encode(message.Command, message.Src, message.Dest, message.Payload);

    public byte[] Encode(BclCommand command, ushort src, ushort dest, ReadOnlySpan<byte> payload)
    {
        if (payload.Length > _maxPayload)
        {
            throw new ArgumentOutOfRangeException(nameof(payload), $"payload {payload.Length} > max {_maxPayload}");
        }

        var raw = new byte[BclConstants.HeaderSize + payload.Length];
        BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(0), (ushort)command);
        BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(2), src);
        BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(4), dest);
        BinaryPrimitives.WriteUInt16BigEndian(raw.AsSpan(6), (ushort)payload.Length);
        payload.CopyTo(raw.AsSpan(BclConstants.HeaderSize));
        return raw;
    }

    public byte[] EncodeHandshake(BclHandshakePayload handshake, ushort src = 0, ushort dest = 0) =>
        Encode(BclCommand.Handshake, src, dest, handshake.ToBytes());

    public byte[] EncodeDataAck(int ackedFrameTotalLength, ushort src = 0, ushort dest = 0)
    {
        // MEASURED: DATAACK payload is u32BE(8 + payload_len) of the received frame.
        var buf = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(buf, (uint)ackedFrameTotalLength);
        return Encode(BclCommand.DataAck, src, dest, buf);
    }

    public byte[] EncodeInitMagic(int repeats = 1)
    {
        var magic = BclConstants.InitMagic;
        var buf = new byte[magic.Length * repeats];
        for (var i = 0; i < repeats; i++)
        {
            magic.CopyTo(buf.AsSpan(i * magic.Length));
        }

        return buf;
    }

    public static BclFrame Wrap(BclCommand command, ushort src, ushort dest, byte[] payload, EvidenceMetadata evidence)
    {
        var enc = new BclEncoder();
        var raw = enc.Encode(command, src, dest, payload);
        return new BclFrame(command, src, dest, (ushort)payload.Length, payload, raw, evidence);
    }
}
