using System.Buffers.Binary;

namespace iDriveSim.Bcl.Etch;

/// <summary>Reassemble fragmented BCL DATA payloads per src→4004 stream.</summary>
public sealed class EtchChannelReassembler
{
    private readonly List<byte> _buf = new();
    private int? _need;

    public IReadOnlyList<byte[]> Feed(ReadOnlySpan<byte> chunk)
    {
        _buf.AddRange(chunk.ToArray());
        var outMsgs = new List<byte[]>();

        while (true)
        {
            if (_need is null)
            {
                if (_buf.Count < 8)
                {
                    return outMsgs;
                }

                if (_buf[0] != 0xDE || _buf[1] != 0xAD || _buf[2] != 0xBE || _buf[3] != 0xEF)
                {
                    var idx = IndexOfMagic(_buf);
                    if (idx < 0)
                    {
                        _buf.Clear();
                        return outMsgs;
                    }

                    _buf.RemoveRange(0, idx);
                    if (_buf.Count < 8)
                    {
                        return outMsgs;
                    }
                }

                var bodyLen = BinaryPrimitives.ReadUInt32BigEndian(
                    _buf.GetRange(4, 4).ToArray());
                _need = 8 + (int)bodyLen;
            }

            if (_buf.Count < _need.Value)
            {
                return outMsgs;
            }

            var msg = _buf.GetRange(0, _need.Value).ToArray();
            _buf.RemoveRange(0, _need.Value);
            _need = null;
            outMsgs.Add(msg);
        }
    }

    private static int IndexOfMagic(List<byte> buf)
    {
        for (var i = 0; i <= buf.Count - 4; i++)
        {
            if (buf[i] == 0xDE && buf[i + 1] == 0xAD && buf[i + 2] == 0xBE && buf[i + 3] == 0xEF)
            {
                return i;
            }
        }

        return -1;
    }
}
