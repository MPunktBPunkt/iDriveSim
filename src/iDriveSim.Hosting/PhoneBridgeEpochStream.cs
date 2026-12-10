using System.Buffers.Binary;
using iDriveSim.Bcl;
using iDriveSim.Transport.Abstractions;

namespace iDriveSim.Hosting;

/// <summary>
/// The relay keeps the HU TCP open across RFCOMM disconnects. Each BCL runner gets one
/// epoch. The next INIT at a frame boundary ends that epoch, even when the previous
/// attempt never reached Active, and is retained for the successor. Magic bytes inside
/// a frame payload are not a new connection.
/// </summary>
public sealed class PhoneBridgeEpochStream(ITransportConnection inner) : ITransportConnection
{
    private readonly byte[] _header = new byte[BclConstants.HeaderSize];
    private int _payloadRemaining;
    private bool _epochOpen;
    public bool NextInitPending { get; private set; }
    public string ConnectionId => inner.ConnectionId;
    public TransportEndpoint Local => inner.Local;
    public TransportEndpoint? Remote => inner.Remote;
    public bool IsConnected => inner.IsConnected;

    /// <summary>A live session used to be required before a new INIT could split the epoch.</summary>
    public void MarkActive()
    {
    }
    public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken token = default) =>
        inner.WriteAsync(data, token);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask; // owned by coordinator

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
    {
        if (buffer.Length < _header.Length) throw new ArgumentException("BCL header buffer required", nameof(buffer));
        if (NextInitPending)
        {
            NextInitPending = false;
            _epochOpen = true;
            BclConstants.InitMagic.AsMemory().CopyTo(buffer);
            return BclConstants.InitMagic.Length;
        }
        if (_payloadRemaining > 0)
        {
            var n = await inner.ReadAsync(buffer[..Math.Min(buffer.Length, _payloadRemaining)], token).ConfigureAwait(false);
            _payloadRemaining -= n;
            return n;
        }
        if (!await ReadHeaderPart(0, 4, token).ConfigureAwait(false)) return 0;
        if (_header.AsSpan(0, 4).SequenceEqual(BclConstants.InitMagic))
        {
            if (_epochOpen)
            {
                NextInitPending = true;
                return 0;
            }

            _epochOpen = true;
            _header.AsMemory(0, 4).CopyTo(buffer);
            return 4;
        }
        if (!await ReadHeaderPart(4, 4, token).ConfigureAwait(false)) return 0;
        var knock = _header.AsSpan(0, 4).SequenceEqual(BclConstants.KnockEnvelopeMagic)
            && _header.AsSpan(4, 2).SequenceEqual(BclConstants.KnockEnvelopeTag);
        _payloadRemaining = knock ? BclConstants.KnockEnvelopeSize - _header.Length
            : BinaryPrimitives.ReadUInt16BigEndian(_header.AsSpan(6));
        _epochOpen = true;
        _header.AsMemory().CopyTo(buffer);
        return _header.Length;
    }

    private async ValueTask<bool> ReadHeaderPart(int offset, int count, CancellationToken token)
    {
        while (count > 0)
        {
            var n = await inner.ReadAsync(_header.AsMemory(offset, count), token).ConfigureAwait(false);
            if (n == 0) return false;
            offset += n;
            count -= n;
        }
        return true;
    }
}
