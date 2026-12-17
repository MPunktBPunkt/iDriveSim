namespace iDriveSim.Bcl.Etch;

public enum RhmiSetDataValueKind
{
    Unknown = 0,
    String,
    Table,
    Gauge,
    ImageData,
    ImageId,
    TextId,
}

/// <summary>Decoded <c>rhmi_setData(handle, modelId, value)</c> from Etch BinaryTaggedData.</summary>
public sealed record RhmiSetDataCall(
    int Handle,
    int ModelId,
    RhmiSetDataValueKind Kind,
    string? StringValue,
    long? MessageId,
    IReadOnlyList<string>? TableRows = null,
    int? Gauge = null,
    byte[]? ImageBytes = null,
    string? ImageContentType = null,
    int? ResourceId = null)
{
    public bool IsImageIdZero => Kind == RhmiSetDataValueKind.ImageId && ResourceId is 0;
}

/// <summary>Best-effort decode of phone→HU <c>rhmi_setData</c> payloads (B3 Field shape).</summary>
public static class RhmiSetDataDecoder
{
    public static RhmiSetDataCall? TryDecode(ReadOnlySpan<byte> msg)
    {
        var type = EtchCodec.TryExtractTypeHash(msg);
        if (type != EtchHashes.RhmiSetData)
        {
            return null;
        }

        var handle = EtchCodec.TryExtractHandle(msg);
        var modelId = EtchCodec.TryExtractIntFieldPublic(msg, EtchHashes.ModelId);
        if (handle is null || modelId is null)
        {
            return null;
        }

        var msgId = EtchCodec.TryExtractMessageId(msg);
        var model = (int)modelId.Value;
        var h = (int)handle.Value;

        if (TryDecodeImageData(msg, out var imageBytes, out var imageType))
        {
            return new RhmiSetDataCall(
                h,
                model,
                RhmiSetDataValueKind.ImageData,
                null,
                msgId,
                ImageBytes: imageBytes,
                ImageContentType: imageType);
        }

        if (TryDecodeResourceId(msg, EtchHashes.ResourceImageId, out var imageId))
        {
            return new RhmiSetDataCall(
                h,
                model,
                RhmiSetDataValueKind.ImageId,
                null,
                msgId,
                ResourceId: imageId);
        }

        if (TryDecodeResourceId(msg, EtchHashes.ResourceTextId, out var textId))
        {
            return new RhmiSetDataCall(
                h,
                model,
                RhmiSetDataValueKind.TextId,
                null,
                msgId,
                ResourceId: textId);
        }

        var value = EtchCodec.TryExtractStringField(msg, EtchHashes.Value);
        if (model == MusicRhmiSpine.ModelPlaylist
            && EtchCodec.TryExtractIntFieldPublic(msg, EtchSdbm.Hash("numRows")) == 0)
        {
            // An explicitly empty table replaces the previous list; an opaque value does not.
            return new RhmiSetDataCall(h, model, RhmiSetDataValueKind.Table, null, msgId, []);
        }
        var wide = EtchCodec.ExtractUtf8Strings(msg);
        IReadOnlyList<string>? rows = model == MusicRhmiSpine.ModelPlaylist
            ? ExtractStrings(msg)
            : wide.Count > 1 ? wide : null;
        if (rows is { Count: > 0 })
        {
            return new RhmiSetDataCall(h, model, RhmiSetDataValueKind.Table, value, msgId, rows);
        }

        int? gauge = model == MusicRhmiSpine.ModelProgressGauge
            ? ExtractGauge(msg) ?? (int.TryParse(value, out var parsed) ? parsed : null)
            : null;
        if (gauge is not null)
        {
            return new RhmiSetDataCall(h, model, RhmiSetDataValueKind.Gauge, value, msgId, Gauge: gauge);
        }

        if (value is not null || wide.Count > 0)
        {
            return new RhmiSetDataCall(h, model, RhmiSetDataValueKind.String, value ?? wide[0], msgId);
        }

        return new RhmiSetDataCall(h, model, RhmiSetDataValueKind.Unknown, null, msgId);
    }

    private static bool TryDecodeImageData(ReadOnlySpan<byte> msg, out byte[] bytes, out string contentType)
    {
        bytes = [];
        contentType = "application/octet-stream";
        if (!ContainsHash(msg, EtchHashes.RhmiResourceData) || !ContainsHash(msg, EtchHashes.ResourceImageData))
        {
            return false;
        }

        var data = EtchCodec.TryExtractBytesField(msg, EtchHashes.Data);
        if (data is null || data.Length == 0)
        {
            foreach (var scanned in EtchImageScanner.Extract(msg))
            {
                bytes = scanned.Bytes;
                contentType = scanned.ContentType;
                return true;
            }

            return false;
        }

        bytes = data;
        contentType = GuessContentType(data);
        return true;
    }

    private static bool TryDecodeResourceId(ReadOnlySpan<byte> msg, uint memberHash, out int id)
    {
        id = 0;
        if (!ContainsHash(msg, EtchHashes.RhmiResourceIdentifier) || !ContainsHash(msg, memberHash))
        {
            return false;
        }

        var raw = EtchCodec.TryExtractIntFieldPublic(msg, EtchHashes.FieldId);
        if (raw is null)
        {
            return false;
        }

        id = (int)raw.Value;
        return true;
    }

    private static string GuessContentType(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 8 && data[0] == 0x89 && data[1] == 0x50)
        {
            return "image/png";
        }

        if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xD8)
        {
            return "image/jpeg";
        }

        return "application/octet-stream";
    }

    private static bool ContainsHash(ReadOnlySpan<byte> msg, uint hash)
    {
        Span<byte> needle = stackalloc byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(needle, hash);
        return msg.IndexOf(needle) >= 0;
    }

    private static int? ExtractGauge(ReadOnlySpan<byte> msg)
    {
        var needle = new byte[5];
        needle[0] = EtchCodec.TcInt;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(needle.AsSpan(1), EtchHashes.Value);
        var idx = msg.IndexOf(needle);
        if (idx < 0 || idx + 5 >= msg.Length)
        {
            return null;
        }

        var token = msg[idx + 5];
        if (token < 0x80)
        {
            return token;
        }

        if (token == EtchCodec.TcByte && idx + 6 < msg.Length)
        {
            return msg[idx + 6];
        }

        return null;
    }

    private static string[] ExtractStrings(ReadOnlySpan<byte> msg)
    {
        var rows = new List<string>();
        for (var i = 0; i < msg.Length; i++)
        {
            if (msg[i] != EtchCodec.TcString || i + 1 >= msg.Length)
            {
                continue;
            }

            var lengthByte = msg[i + 1];
            if (lengthByte > 31 || i + 2 + lengthByte > msg.Length)
            {
                continue;
            }

            rows.Add(System.Text.Encoding.UTF8.GetString(msg.Slice(i + 2, lengthByte)));
            i += 1 + lengthByte;
        }

        return rows.ToArray();
    }

    /// <summary>Build a wire-shaped string setData request for lab / behavioural tests.</summary>
    public static byte[] EncodeRequest(int handle, int modelId, string value, long msgId) =>
        EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiSetData,
            [
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.ModelId, EtchCodec.EncodeIntValue(modelId)),
                (EtchHashes.Value, EtchCodec.EncodeString(value)),
            ]);

    /// <summary>Build <c>RHMIResourceData(IMAGEDATA)</c> setData (screen mirror / cover).</summary>
    public static byte[] EncodeImageDataRequest(int handle, int modelId, byte[] imageBytes, long msgId)
    {
        var value = EtchCodec.EncodeCustomStruct(
            EtchHashes.RhmiResourceData,
            [
                (EtchHashes.Data, EncodeBytes(imageBytes)),
                (EtchHashes.FieldType, EtchCodec.EncodeEnum(EtchHashes.RhmiResourceType, EtchHashes.ResourceImageData)),
            ]);
        return EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiSetData,
            [
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.ModelId, EtchCodec.EncodeIntValue(modelId)),
                (EtchHashes.Value, value),
            ]);
    }

    /// <summary>Build <c>RHMIResourceIdentifier(IMAGEID)</c> setData.</summary>
    public static byte[] EncodeImageIdRequest(int handle, int modelId, int imageId, long msgId)
    {
        var value = EtchCodec.EncodeCustomStruct(
            EtchHashes.RhmiResourceIdentifier,
            [
                (EtchHashes.FieldId, EtchCodec.EncodeIntValue(imageId)),
                (EtchHashes.FieldType, EtchCodec.EncodeEnum(EtchHashes.RhmiResourceType, EtchHashes.ResourceImageId)),
            ]);
        return EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiSetData,
            [
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.ModelId, EtchCodec.EncodeIntValue(modelId)),
                (EtchHashes.Value, value),
            ]);
    }

    private static byte[] EncodeBytes(byte[] data)
    {
        var buf = new List<byte> { EtchCodec.TcBytes };
        buf.AddRange(EtchCodec.EncodeIntValue(data.Length));
        buf.AddRange(data);
        return buf.ToArray();
    }
}