using System.Buffers.Binary;
using iDriveSim.Bcl;
using iDriveSim.Transport.Abstractions;

namespace iDriveSim.Hosting;

/// <summary>
/// The existing relay keeps TCP open across RFCOMM disconnects. Feed each BCL runner one
/// epoch, retaining the next INIT for its successor. Only inspect frame boundaries;
/// 12 34 56 78 inside metadata or artwork is not a new connection.
/// </summary>
public sealed class PhoneBridgeEpochStream(ITransportConnection inner) : ITransportConnection
{
    private readonly byte[] _header = new byte[BclConstants.HeaderSize];
    private int _payloadRemaining;
    private bool _active;
    public bool NextInitPending { get; private set; }
    public string ConnectionId => inner.ConnectionId;
    public TransportEndpoint Local => inner.Local;
    public TransportEndpoint? Remote => inner.Remote;
    public bool IsConnected => inner.IsConnected;

    public void MarkActive() => _active = true;
    public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken token = default) =>
        inner.WriteAsync(data, token);
    public ValueTask DisposeAsync() => ValueTask.CompletedTask; // owned by coordinator

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
    {
        if (buffer.Length < _header.Length) throw new ArgumentException("BCL header buffer required", nameof(buffer));
        if (NextInitPending)
        {
            NextInitPending = false;
            _active = false;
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
            if (_active)
            {
                NextInitPending = true;
                return 0;
            }
            _header.AsMemory(0, 4).CopyTo(buffer);
            return 4;
        }
        if (!await ReadHeaderPart(4, 4, token).ConfigureAwait(false)) return 0;
        var knock = _header.AsSpan(0, 4).SequenceEqual(BclConstants.KnockEnvelopeMagic)
            && _header.AsSpan(4, 2).SequenceEqual(BclConstants.KnockEnvelopeTag);
        _payloadRemaining = knock ? BclConstants.KnockEnvelopeSize - _header.Length
            : BinaryPrimitives.ReadUInt16BigEndian(_header.AsSpan(6));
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
