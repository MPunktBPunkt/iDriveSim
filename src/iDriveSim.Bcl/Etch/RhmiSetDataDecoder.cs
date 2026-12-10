namespace iDriveSim.Bcl.Etch;

/// <summary>Decoded <c>rhmi_setData(handle, modelId, value)</c> from Etch BinaryTaggedData.</summary>
public sealed record RhmiSetDataCall(
    int Handle,
    int ModelId,
    string? StringValue,
    long? MessageId,
    IReadOnlyList<string>? TableRows = null,
    int? Gauge = null);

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

        var value = EtchCodec.TryExtractStringField(msg, EtchHashes.Value);
        var msgId = EtchCodec.TryExtractMessageId(msg);
        var model = (int)modelId.Value;
        // Playlist keeps the short-string scan. Any other model with more than one
        // string is a list the layout renderer can show.
        var wide = EtchCodec.ExtractUtf8Strings(msg);
        IReadOnlyList<string>? rows = model == MusicRhmiSpine.ModelPlaylist
            ? ExtractStrings(msg)
            : wide.Count > 1 ? wide : null;
        int? gauge = model == MusicRhmiSpine.ModelProgressGauge
            ? ExtractGauge(msg) ?? (int.TryParse(value, out var parsed) ? parsed : null)
            : null;
        return new RhmiSetDataCall((int)handle.Value, model, value, msgId, rows, gauge);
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

    /// <summary>Build a wire-shaped setData request for lab / behavioural tests.</summary>
    public static byte[] EncodeRequest(int handle, int modelId, string value, long msgId) =>
        EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiSetData,
            [
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.ModelId, EtchCodec.EncodeIntValue(modelId)),
                (EtchHashes.Value, EtchCodec.EncodeString(value)),
            ]);
}
