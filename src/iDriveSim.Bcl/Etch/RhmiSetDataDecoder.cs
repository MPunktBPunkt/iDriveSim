namespace iDriveSim.Bcl.Etch;

/// <summary>Decoded <c>rhmi_setData(handle, modelId, value)</c> from Etch BinaryTaggedData.</summary>
public sealed record RhmiSetDataCall(int Handle, int ModelId, string? StringValue, long? MessageId);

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
        return new RhmiSetDataCall((int)handle.Value, (int)modelId.Value, value, msgId);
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
