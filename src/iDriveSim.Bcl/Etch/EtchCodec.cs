using System.Buffers.Binary;
using System.Linq;
using System.Text;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Minimal Apache Etch BinaryTaggedData helpers for the lab SAS/RHMI stub.
/// Port of bt-analyzer etch_codec.py / bcl_etch_stub.py (subset).
/// </summary>
public static class EtchCodec
{
    public static readonly byte[] Magic = [0xDE, 0xAD, 0xBE, 0xEF];

    public const byte Version = 0x03;
    public const byte TcNone = 0x81;
    public const byte TcBoolFalse = 0x82;
    public const byte TcBoolTrue = 0x83;
    public const byte TcByte = 0x84;
    public const byte TcShort = 0x85;
    public const byte TcInt = 0x86;
    public const byte TcLong = 0x87;
    public const byte TcBytes = 0x8B;
    public const byte TcArray = 0x91;
    public const byte TcEmptyString = 0x92;
    public const byte TcString = 0x93;
    public const byte TcStruct = 0x94;
    public const byte TcCustom = 0x95;
    public const byte TcAny = 0x96;

    public static byte[] Wrap(ReadOnlySpan<byte> body)
    {
        var raw = new byte[8 + body.Length];
        Magic.CopyTo(raw, 0);
        BinaryPrimitives.WriteUInt32BigEndian(raw.AsSpan(4), (uint)body.Length);
        body.CopyTo(raw.AsSpan(8));
        return raw;
    }

    public static bool TryUnwrap(ReadOnlySpan<byte> msg, out ReadOnlySpan<byte> body)
    {
        body = default;
        if (msg.Length >= 8 && msg[0] == 0xDE && msg[1] == 0xAD && msg[2] == 0xBE && msg[3] == 0xEF)
        {
            var len = BinaryPrimitives.ReadUInt32BigEndian(msg[4..]);
            if (8 + len > (uint)msg.Length)
            {
                return false;
            }

            body = msg.Slice(8, (int)len);
            return true;
        }

        body = msg;
        return msg.Length > 0;
    }

    public static uint? TryExtractTypeHash(ReadOnlySpan<byte> msg)
    {
        if (!TryUnwrap(msg, out var body))
        {
            return null;
        }

        if (body.Length >= 6 && body[0] == Version && body[1] == TcInt)
        {
            return BinaryPrimitives.ReadUInt32BigEndian(body[2..]);
        }

        return null;
    }

    public static long? TryExtractMessageId(ReadOnlySpan<byte> msg)
    {
        if (!TryUnwrap(msg, out var body))
        {
            return null;
        }

        return TryExtractIntField(body, EtchHashes.MessageId);
    }

    public static long? TryExtractHandle(ReadOnlySpan<byte> msg)
    {
        if (!TryUnwrap(msg, out var body))
        {
            return null;
        }

        return TryExtractIntField(body, EtchHashes.Handle);
    }

    /// <summary>Extract a typed int/long field by Apache Etch field hash.</summary>
    public static long? TryExtractIntFieldPublic(ReadOnlySpan<byte> msg, uint fieldHash)
    {
        if (!TryUnwrap(msg, out var body))
        {
            return null;
        }

        return TryExtractIntField(body, fieldHash);
    }

    /// <summary>True when the Etch struct carries this int/long field (value may be any integer).</summary>
    public static bool ContainsIntField(ReadOnlySpan<byte> msg, uint fieldHash)
    {
        if (!TryUnwrap(msg, out var body))
        {
            return false;
        }

        var needle = new byte[5];
        needle[0] = TcInt;
        BinaryPrimitives.WriteUInt32BigEndian(needle.AsSpan(1), fieldHash);
        return LastIndexOf(body, needle) >= 0;
    }

    public static string? TryExtractStringField(ReadOnlySpan<byte> msg, uint fieldHash)
    {
        if (!TryUnwrap(msg, out var body))
        {
            return null;
        }

        var needle = new byte[5];
        needle[0] = TcInt;
        BinaryPrimitives.WriteUInt32BigEndian(needle.AsSpan(1), fieldHash);
        var idx = IndexOf(body, needle);
        if (idx < 0 || idx + 5 >= body.Length)
        {
            return null;
        }

        var span = body[(idx + 5)..];
        if (span.Length == 0)
        {
            return null;
        }

        if (span[0] == TcEmptyString)
        {
            return string.Empty;
        }

        if (span[0] != TcString || span.Length < 2)
        {
            return null;
        }

        var len = TryReadIntValue(span[1..]);
        if (len is null or < 0)
        {
            return null;
        }

        // skip tag + int encoding of length
        var afterTag = span[1..];
        var consumed = IntValueByteCount(afterTag);
        if (consumed is null || afterTag.Length < consumed.Value + len.Value)
        {
            return null;
        }

        return Encoding.UTF8.GetString(afterTag.Slice(consumed.Value, (int)len.Value));
    }

    /// <summary>Extract a TC_BYTES field (e.g. sas_certificate / sas_login <c>data</c>).</summary>
    public static byte[]? TryExtractBytesField(ReadOnlySpan<byte> msg, uint fieldHash)
    {
        if (!TryUnwrap(msg, out var body))
        {
            return null;
        }

        var needle = new byte[5];
        needle[0] = TcInt;
        BinaryPrimitives.WriteUInt32BigEndian(needle.AsSpan(1), fieldHash);
        var idx = IndexOf(body, needle);
        if (idx < 0 || idx + 5 >= body.Length)
        {
            return null;
        }

        var span = body[(idx + 5)..];
        if (span.Length < 2 || span[0] != TcBytes)
        {
            return null;
        }

        var len = TryReadIntValue(span[1..]);
        if (len is null or < 0)
        {
            return null;
        }

        var afterTag = span[1..];
        var consumed = IntValueByteCount(afterTag);
        if (consumed is null || afterTag.Length < consumed.Value + len.Value)
        {
            return null;
        }

        return afterTag.Slice(consumed.Value, (int)len.Value).ToArray();
    }

    public static bool? TryExtractBoolField(ReadOnlySpan<byte> msg, uint fieldHash)
    {
        if (!TryUnwrap(msg, out var body))
        {
            return null;
        }

        var needle = new byte[5];
        needle[0] = TcInt;
        BinaryPrimitives.WriteUInt32BigEndian(needle.AsSpan(1), fieldHash);
        var idx = IndexOf(body, needle);
        if (idx < 0 || idx + 5 >= body.Length)
        {
            return null;
        }

        return body[idx + 5] switch
        {
            TcBoolTrue => true,
            TcBoolFalse => false,
            _ => null
        };
    }

    /// <summary>Every TC_STRING in the message whose text is short enough to be a menu label.</summary>
    public static List<string> ExtractUtf8Strings(ReadOnlySpan<byte> msg)
    {
        var rows = new List<string>();
        for (var i = 0; i < msg.Length; i++)
        {
            if (msg[i] != TcString || i + 1 >= msg.Length)
            {
                continue;
            }

            var len = TryReadIntValue(msg[(i + 1)..]);
            var consumed = IntValueByteCount(msg[(i + 1)..]);
            if (len is null or < 1 or > 240 || consumed is null
                || i + 1 + consumed.Value + (int)len.Value > msg.Length)
            {
                continue;
            }

            var text = Encoding.UTF8.GetString(msg.Slice(i + 1 + consumed.Value, (int)len.Value));
            i += consumed.Value + (int)len.Value;
            if (text.Any(char.IsControl))
            {
                continue;
            }

            rows.Add(text);
        }

        return rows;
    }

    public static byte[] EncodeBytes(ReadOnlySpan<byte> data)
    {
        var len = EncodeIntValue(data.Length);
        var buf = new byte[1 + len.Length + data.Length];
        buf[0] = TcBytes;
        len.CopyTo(buf.AsSpan(1));
        data.CopyTo(buf.AsSpan(1 + len.Length));
        return buf;
    }

    public static byte[] EncodeBool(bool value) => [value ? TcBoolTrue : TcBoolFalse];

    public static byte[] EncodeIntValue(long n, bool forceI64 = false)
    {
        if (forceI64 || n < int.MinValue || n > int.MaxValue)
        {
            var buf = new byte[9];
            buf[0] = TcLong;
            BinaryPrimitives.WriteInt64BigEndian(buf.AsSpan(1), n);
            return buf;
        }

        if (n is >= 0 and <= 31)
        {
            return [(byte)n];
        }

        if (n is >= -32 and <= -1)
        {
            return [(byte)(n & 0xFF)];
        }

        if (n is >= sbyte.MinValue and <= sbyte.MaxValue)
        {
            return [TcByte, (byte)(sbyte)n];
        }

        if (n is >= short.MinValue and <= short.MaxValue)
        {
            var buf = new byte[3];
            buf[0] = TcShort;
            BinaryPrimitives.WriteInt16BigEndian(buf.AsSpan(1), (short)n);
            return buf;
        }

        {
            var buf = new byte[5];
            buf[0] = TcInt;
            BinaryPrimitives.WriteInt32BigEndian(buf.AsSpan(1), (int)n);
            return buf;
        }
    }

    public static byte[] EncodeString(string s)
    {
        if (s.Length == 0)
        {
            return [TcEmptyString];
        }

        var utf = Encoding.UTF8.GetBytes(s);
        var len = EncodeIntValue(utf.Length);
        var buf = new byte[1 + len.Length + utf.Length];
        buf[0] = TcString;
        len.CopyTo(buf.AsSpan(1));
        utf.CopyTo(buf.AsSpan(1 + len.Length));
        return buf;
    }

    public static byte[] EncodeArgMap(IReadOnlyDictionary<int, object> args)
    {
        var flat = new List<byte[]>();
        foreach (var (key, value) in args.OrderBy(static pair => pair.Key))
        {
            flat.Add(EncodeString(key.ToString()));
            flat.Add(value switch
            {
                int i => EncodeIntValue(i),
                long l => EncodeIntValue(l),
                bool b => EncodeBool(b),
                string s => EncodeString(s),
                _ => EncodeString(""),
            });
        }

        return EncodeFlatMap(flat);
    }

    private static byte[] EncodeFlatMap(List<byte[]> flat)
    {
        var arrPayload = new List<byte> { TcArray, TcAny, 0x01 };
        arrPayload.AddRange(EncodeIntValue(flat.Count));
        foreach (var part in flat)
        {
            arrPayload.AddRange(part);
        }

        arrPayload.Add(TcNone);

        var custom = new List<byte> { TcCustom, TcInt };
        var mapHash = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(mapHash, EtchHashes.EtchMap);
        custom.AddRange(mapHash);
        custom.AddRange(EncodeIntValue(1));
        custom.Add(TcInt);
        var kav = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(kav, EtchHashes.KeysAndValues);
        custom.AddRange(kav);
        custom.AddRange(arrPayload);
        custom.Add(TcNone);
        return custom.ToArray();
    }

    public static byte[] EncodeStringMap(IReadOnlyDictionary<string, string> map)
    {
        var flat = new List<byte[]>();
        foreach (var (k, v) in map)
        {
            flat.Add(EncodeString(k));
            flat.Add(EncodeString(v));
        }

        return EncodeFlatMap(flat);
    }

    public static byte[] EncodeTopStruct(uint typeHash, IEnumerable<(uint FieldHash, byte[] Value)> fields)
    {
        var fieldList = fields.ToList();
        var body = new List<byte> { Version, TcInt };
        var th = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(th, typeHash);
        body.AddRange(th);
        body.AddRange(EncodeIntValue(fieldList.Count));
        foreach (var (fh, val) in fieldList)
        {
            body.Add(TcInt);
            var fb = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(fb, fh);
            body.AddRange(fb);
            body.AddRange(val);
        }

        body.Add(TcNone);
        return Wrap(body.ToArray());
    }

    /// <summary>
    /// Etch enum value. The Java binding exports one field whose name is the
    /// enumerator and whose value is boolean true
    /// (<c>vf.vm</c> <c>exportValue</c> for <c>isEnumx</c>).
    /// </summary>
    public static byte[] EncodeEnum(uint typeHash, uint memberFieldHash) =>
        EncodeCustomStruct(typeHash, [(memberFieldHash, EncodeBool(true))]);

    /// <summary>
    /// Nested custom value (TC_CUSTOM). Etch enums and <c>_Etch_Map</c> use this.
    /// </summary>
    public static byte[] EncodeCustomStruct(uint typeHash, IEnumerable<(uint FieldHash, byte[] Value)> fields) =>
        EncodeTaggedStruct(TcCustom, typeHash, fields);

    /// <summary>
    /// Nested struct value (TC_STRUCT). BMWRemoting structs such as VersionInfo
    /// use this on the wire; exceptions and RHMI* types use <see cref="TcCustom"/>.
    /// </summary>
    public static byte[] EncodeNestedStruct(uint typeHash, IEnumerable<(uint FieldHash, byte[] Value)> fields) =>
        EncodeTaggedStruct(TcStruct, typeHash, fields);

    private static byte[] EncodeTaggedStruct(byte tag, uint typeHash, IEnumerable<(uint FieldHash, byte[] Value)> fields)
    {
        var fieldList = fields.ToList();
        var body = new List<byte> { tag, TcInt };
        var th = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(th, typeHash);
        body.AddRange(th);
        body.AddRange(EncodeIntValue(fieldList.Count));
        foreach (var (fh, val) in fieldList)
        {
            body.Add(TcInt);
            var fb = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(fb, fh);
            body.AddRange(fb);
            body.AddRange(val);
        }

        body.Add(TcNone);
        return body.ToArray();
    }

    private static long? TryExtractIntField(ReadOnlySpan<byte> body, uint fieldHash)
    {
        var needle = new byte[5];
        needle[0] = TcInt;
        BinaryPrimitives.WriteUInt32BigEndian(needle.AsSpan(1), fieldHash);
        var idx = LastIndexOf(body, needle);
        if (idx < 0 || idx + 5 >= body.Length)
        {
            return null;
        }

        return TryReadIntValue(body[(idx + 5)..]);
    }

    private static long? TryReadIntValue(ReadOnlySpan<byte> span)
    {
        if (span.Length == 0)
        {
            return null;
        }

        var tag = span[0];
        // Apache Etch tiny int: the byte is the value, from -64 (0xC0) through 127 (0x7F).
        // Type codes occupy 0x80..0xBF. Lengths 32..127 are a single byte on the phone,
        // so a 49-character app id is 0x93 0x31, not a tagged BYTE.
        if (tag <= 0x7F)
        {
            return tag;
        }

        if (tag >= 0xC0)
        {
            return (sbyte)tag;
        }

        return tag switch
        {
            TcByte when span.Length >= 2 => (sbyte)span[1],
            TcShort when span.Length >= 3 => BinaryPrimitives.ReadInt16BigEndian(span[1..]),
            TcInt when span.Length >= 5 => BinaryPrimitives.ReadInt32BigEndian(span[1..]),
            TcLong when span.Length >= 9 => BinaryPrimitives.ReadInt64BigEndian(span[1..]),
            _ => null
        };
    }

    private static int? IntValueByteCount(ReadOnlySpan<byte> span)
    {
        if (span.Length == 0)
        {
            return null;
        }

        var tag = span[0];
        if (tag <= 0x7F || tag >= 0xC0)
        {
            return 1;
        }

        return tag switch
        {
            TcByte => 2,
            TcShort => 3,
            TcInt => 5,
            TcLong => 9,
            _ => null
        };
    }

    /// <summary>
    /// Replace a struct int field when the encoded width stays the same (wire templates).
    /// </summary>
    public static bool TryReplaceIntFieldInPlace(byte[] message, uint fieldHash, long newValue, bool forceI64 = false)
    {
        if (!TryUnwrap(message, out var body))
        {
            return false;
        }

        var bodyOffset = message.Length - body.Length;
        var needle = new byte[5];
        needle[0] = TcInt;
        BinaryPrimitives.WriteUInt32BigEndian(needle.AsSpan(1), fieldHash);
        var idx = LastIndexOf(body, needle);
        if (idx < 0)
        {
            return false;
        }

        var valueStart = bodyOffset + idx + 5;
        var oldSpan = message.AsSpan(valueStart);
        var oldWidth = IntValueByteCount(oldSpan);
        if (oldWidth is null)
        {
            return false;
        }

        var encoded = EncodeIntValue(newValue, forceI64: forceI64 || oldWidth == 9);
        if (encoded.Length != oldWidth)
        {
            return false;
        }

        encoded.CopyTo(message, valueStart);
        return true;
    }

    private static int IndexOf(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            if (haystack.Slice(i, needle.Length).SequenceEqual(needle))
            {
                return i;
            }
        }

        return -1;
    }

    private static int LastIndexOf(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle)
    {
        for (var i = haystack.Length - needle.Length; i >= 0; i--)
        {
            if (haystack.Slice(i, needle.Length).SequenceEqual(needle))
            {
                return i;
            }
        }

        return -1;
    }
}
