using System.Buffers.Binary;
using System.Text;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Hosting.Capture;

// Unlike the lab stub's hash-search helpers, IDs must come from real top-level fields.
// Binary fields are skipped entirely. UTF-8 is decoded only at explicitly selected paths.
internal sealed record BridgeFields(uint Type, Dictionary<uint, object?> Fields)
{
    public object? Get(string name) => Fields.GetValueOrDefault(EtchSdbm.Hash(name));
    public long? Number(string name) => Get(name) as long?;
    public string? Text(string name) => Get(name) is BridgeText s ? s.Display() : null;
}

internal sealed record BridgeText(ReadOnlyMemory<byte> Utf8)
{
    public string Display()
    {
        var text = Encoding.UTF8.GetString(Utf8.Span[..Math.Min(256, Utf8.Length)]);
        return string.Concat(text.Select(c => char.IsControl(c) ? ' ' : c)) + (Utf8.Length > 256 ? "…" : "");
    }
}

internal sealed record BridgeBytes(int Length);

internal sealed class BridgeEtchFields(byte[] message, int length)
{
    private int _at = 9; // eight-byte envelope + version (validated by EtchCodec)
    private int _values;

    public BridgeFields? Read()
    {
        try
        {
            var value = Struct(0);
            return _at == length ? value : null;
        }
        catch (FormatException) { return null; }
    }

    private ReadOnlyMemory<byte> Take(int size)
    {
        if ((uint)size > (uint)(length - _at)) throw new FormatException();
        _at += size;
        return message.AsMemory(_at - size, size);
    }

    private byte Tag() => Take(1).Span[0];
    private uint Id() => Tag() == EtchCodec.TcInt
        ? BinaryPrimitives.ReadUInt32BigEndian(Take(4).Span) : throw new FormatException();
    private long Integer(byte tag) => tag switch
    {
        <= 0x7f => tag,
        >= 0xc0 => (sbyte)tag,
        EtchCodec.TcByte => (sbyte)Tag(),
        EtchCodec.TcShort => BinaryPrimitives.ReadInt16BigEndian(Take(2).Span),
        EtchCodec.TcInt => BinaryPrimitives.ReadInt32BigEndian(Take(4).Span),
        EtchCodec.TcLong => BinaryPrimitives.ReadInt64BigEndian(Take(8).Span),
        _ => throw new FormatException()
    };

    private int Count(int max)
    {
        long n = Integer(Tag());
        return n >= 0 && n <= max ? (int)n : throw new FormatException();
    }

    private void End() { if (Tag() != EtchCodec.TcNone) throw new FormatException(); }

    private BridgeFields Struct(int depth)
    {
        var id = Id();
        var count = Count(128);
        var fields = new Dictionary<uint, object?>(count);
        for (int i = 0; i < count; i++)
            if (!fields.TryAdd(Id(), Value(depth + 1))) throw new FormatException();
        End();
        return new(id, fields);
    }

    private object? Value(int depth)
    {
        if (depth > 12 || ++_values > 8192) throw new FormatException();
        byte tag = Tag();
        switch (tag)
        {
            case 0x80: return null;
            case EtchCodec.TcBoolFalse: return false;
            case EtchCodec.TcBoolTrue: return true;
            case 0x88: return BinaryPrimitives.ReadSingleBigEndian(Take(4).Span);
            case 0x89: return BinaryPrimitives.ReadDoubleBigEndian(Take(8).Span);
            case EtchCodec.TcEmptyString: return new BridgeText(ReadOnlyMemory<byte>.Empty);
            case EtchCodec.TcString: return new BridgeText(Take(Count(length - _at)));
            case EtchCodec.TcBytes: return new BridgeBytes(Take(Count(length - _at)).Length);
            case 0x94 or EtchCodec.TcCustom: return Struct(depth);
            case EtchCodec.TcArray:
                if (Tag() != EtchCodec.TcAny || Count(2) < 1) throw new FormatException();
                var items = new object?[Count(Math.Min(8192 - _values, length - _at))];
                for (int i = 0; i < items.Length; i++) items[i] = Value(depth + 1);
                End();
                return items;
            default: return Integer(tag);
        }
    }
}
