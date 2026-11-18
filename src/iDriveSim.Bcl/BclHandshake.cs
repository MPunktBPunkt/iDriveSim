using iDriveSim.Core.Evidence;
using System.Buffers.Binary;

namespace iDriveSim.Bcl;

/// <summary>
/// HANDSHAKE payload: version u16 | instanceId u16 | bufferSize u32 BE.
/// F20 MEASURED: v=5, instanceId=14, bufferSize=0x4000.
/// </summary>
public sealed record BclHandshakePayload(
    ushort Version,
    ushort InstanceId,
    uint BufferSize,
    EvidenceMetadata Evidence)
{
    public static BclHandshakePayload F20Measured() =>
        new(5, 14, 0x4000,
            EvidenceMetadata.Measured(
                "bt-analyzer FIELD_DUMP / technology-audit bmw-nbt-evo",
                0.95,
                "F20 HU→Phone handshake fingerprint"));

    public static bool TryParse(ReadOnlySpan<byte> payload, out BclHandshakePayload? result, out string? error)
    {
        result = null;
        error = null;
        if (payload.Length < 8)
        {
            error = "handshake payload truncated";
            return false;
        }

        var version = BinaryPrimitives.ReadUInt16BigEndian(payload);
        var instanceId = BinaryPrimitives.ReadUInt16BigEndian(payload[2..]);
        var bufferSize = BinaryPrimitives.ReadUInt32BigEndian(payload[4..]);
        result = new BclHandshakePayload(version, instanceId, bufferSize,
            EvidenceMetadata.Inference("parsed handshake payload", 0.8));
        return true;
    }

    public byte[] ToBytes()
    {
        var buf = new byte[8];
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(0), Version);
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(2), InstanceId);
        BinaryPrimitives.WriteUInt32BigEndian(buf.AsSpan(4), BufferSize);
        return buf;
    }
}
