using System.Buffers.Binary;
using System.Text;
using static iDriveSim.Bcl.Etch.EtchCodec;

namespace iDriveSim.Parity.Tests;

/// <summary>Field-wise view of one Etch struct: tag per field, decoded value and the exact value bytes.</summary>
internal sealed record EtchField(string TypeCode, object? Value, byte[] Wire);

internal sealed record EtchEnum(uint TypeHash, uint MemberHash);

internal static class EtchFieldReader
{
    public static (uint TypeHash, Dictionary<uint, EtchField> Fields) ReadTop(byte[] packet)
    {
        Assert.True(TryUnwrap(packet, out var span));
        var body = span.ToArray();
        var pos = 0;
        Assert.Equal(iDriveSim.Bcl.Etch.EtchCodec.Version, body[pos++]);
        var (type, fields) = ReadStruct(body, ref pos);
        Assert.Equal(body.Length, pos);
        return (type, fields);
    }

    private static (uint, Dictionary<uint, EtchField>) ReadStruct(byte[] b, ref int pos)
    {
        var type = (uint)(long)Read(b, ref pos).Value!;
        var count = (long)Read(b, ref pos).Value!;
        var fields = new Dictionary<uint, EtchField>();
        for (var i = 0; i < count; i++)
        {
            var key = (uint)(long)Read(b, ref pos).Value!;
            Assert.True(fields.TryAdd(key, Read(b, ref pos)), $"duplicate field 0x{key:x8}");
        }
        Assert.Equal(TcNone, b[pos++]);
        return (type, fields);
    }

    private static EtchField Read(byte[] b, ref int pos)
    {
        var start = pos;
        var tag = b[pos++];
        object? value;
        string code = $"0x{tag:x2}";
        switch (tag)
        {
            case < 0x80 or >= 0xC0:
                code = "tiny";
                value = (long)(sbyte)tag;
                break;
            case TcBoolFalse or TcBoolTrue:
                value = tag == TcBoolTrue;
                break;
            case TcByte:
                value = (long)(sbyte)b[pos++];
                break;
            case TcShort:
                value = (long)BinaryPrimitives.ReadInt16BigEndian(b.AsSpan(pos));
                pos += 2;
                break;
            case TcInt:
                value = (long)BinaryPrimitives.ReadInt32BigEndian(b.AsSpan(pos));
                pos += 4;
                break;
            case TcLong:
                value = BinaryPrimitives.ReadInt64BigEndian(b.AsSpan(pos));
                pos += 8;
                break;
            case TcEmptyString:
                value = "";
                break;
            case TcString:
                var length = (int)(long)Read(b, ref pos).Value!;
                value = Encoding.UTF8.GetString(b, pos, length);
                pos += length;
                break;
            case TcCustom or TcStruct:
                var (type, fields) = ReadStruct(b, ref pos);
                var member = Assert.Single(fields);
                Assert.Equal(true, member.Value.Value);
                value = new EtchEnum(type, member.Key);
                break;
            default:
                throw new InvalidDataException($"Unsupported Etch tag {code}");
        }
        return new EtchField(code, value, b[start..pos]);
    }
}
