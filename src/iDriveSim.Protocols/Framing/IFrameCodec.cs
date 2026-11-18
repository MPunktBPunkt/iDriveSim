namespace iDriveSim.Protocols.Framing;

public interface IFrameDecoder<TMessage>
{
    IReadOnlyList<TMessage> Feed(ReadOnlyMemory<byte> data);
    void Reset();
}

public interface IFrameEncoder<TMessage>
{
    byte[] Encode(TMessage message);
}

public sealed class UnknownProtocolMessage
{
    public required string Protocol { get; init; }
    public required byte[] Raw { get; init; }
    public string? Reason { get; init; }
}
