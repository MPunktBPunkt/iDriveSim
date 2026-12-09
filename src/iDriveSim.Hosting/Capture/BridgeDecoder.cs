using System.Buffers.Binary;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Hosting.Capture;

/// <summary>Passive, synchronous decoder for one ordered, duplex bridge capture.
/// Feed exact direction-local file offsets; Finish closes the connection, not the sink.</summary>
public sealed partial class BridgeDecoder
{
    private const string Phone = "phone-to-hu", Hu = "hu-to-phone";
    private const int MaxEtchBody = 1024 * 1024, MaxStreams = 64;
    private readonly string _connection;
    private readonly Action<CaptureEvent> _emit;
    private readonly Half _phone = new(), _hu = new();
    private readonly Dictionary<(Pair, string), EtchStream> _streams = [];
    // At most one bit per possible 16-bit Etch client, per direction.
    private readonly System.Collections.BitArray _blockedPhone = new(65536), _blockedHu = new(65536);
    private bool _finished;
    private int _epoch;

    public BridgeDecoder(string connectionId, Action<CaptureEvent> emit)
    {
        _connection = connectionId ?? throw new ArgumentNullException(nameof(connectionId));
        _emit = emit ?? throw new ArgumentNullException(nameof(emit));
    }

    private readonly record struct Site(DateTimeOffset Utc, string Direction, string File, long Offset, int Length)
    {
        public string Reference => $"{File}@{Offset}+{Length}";
    }

    // Both endpoints in B3 retain the same BCL src/dest, some bridges reverse them.
    // Only Etch endpoint pairs are normalized. Request direction remains a separate key.
    private readonly record struct Pair(ushort Client, ushort Service)
    {
        public override string ToString() => $"{Client}:{Service}";
    }

    private sealed class Half
    {
        public readonly byte[] Buffer = new byte[8 + ushort.MaxValue];
        public int Count, Need = 4;
        public Site Start;
        public string? File;
        public long Next;
        public bool LostBoundary;
        public void Clear() { Buffer.AsSpan(0, Count).Clear(); Count = 0; Need = 4; }
    }

    private sealed class EtchStream
    {
        public readonly MemoryStream Data = new();
        public readonly List<Site> Parts = [];
        public int Need = 8, Omitted;
        public long Skip;
        public string Reference => string.Join(";", Parts.Select((s, i) =>
            Omitted > 0 && i == Parts.Count - 1 ? $"…({Omitted} ranges);{s.Reference}" : s.Reference));
        public void Append(ReadOnlySpan<byte> bytes, Site site)
        {
            Data.Write(bytes);
            if (Parts.Count > 0 && Parts[^1].Offset + Parts[^1].Length == site.Offset)
                Parts[^1] = Parts[^1] with { Length = Parts[^1].Length + bytes.Length };
            else if (Parts.Count < 32) Parts.Add(site with { Length = bytes.Length });
            else { Omitted++; Parts[^1] = site with { Length = bytes.Length }; }
        }
        public void Clear()
        {
            Data.GetBuffer().AsSpan(0, (int)Data.Length).Clear();
            Data.SetLength(0); Parts.Clear(); Need = 8; Omitted = 0;
        }
    }

    public void Feed(string direction, ReadOnlySpan<byte> bytes, long offset, DateTimeOffset utc, string rawFile)
    {
        if (_finished) throw new InvalidOperationException("Capture has finished.");
        var half = direction switch { Phone => _phone, Hu => _hu, _ => throw new ArgumentOutOfRangeException(nameof(direction)) };
        ArgumentException.ThrowIfNullOrWhiteSpace(rawFile);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        var next = checked(offset + bytes.Length);
        if (bytes.IsEmpty) return;
        if (half.File != null && (half.File != rawFile || half.Next != offset))
        {
            Event(new(utc, direction, rawFile, offset, bytes.Length), "bcl", "lost", "reason=noncontiguous-offset");
            LoseBoundary(half, "wire-gap");
        }
        half.File = rawFile;
        half.Next = next;
        if (half.LostBoundary) return;
        while (!bytes.IsEmpty)
        {
            if (half.Count == 0) half.Start = new(utc, direction, rawFile, offset, 0);
            int n = Math.Min(half.Need - half.Count, bytes.Length);
            bytes[..n].CopyTo(half.Buffer.AsSpan(half.Count));
            half.Count += n;
            offset += n;
            bytes = bytes[n..];
            if (half.Count < half.Need) continue;
            var data = half.Buffer.AsSpan(0, half.Count);
            if (half.Count == 4 && !data.SequenceEqual(BclConstants.InitMagic)) { half.Need = 8; continue; }
            if (half.Count == 8)
            {
                half.Need = data.StartsWith(BclConstants.KnockEnvelopeMagic) && data[4..6].SequenceEqual(BclConstants.KnockEnvelopeTag)
                    ? BclConstants.KnockEnvelopeSize : 8 + BinaryPrimitives.ReadUInt16BigEndian(data[6..]);
                if (half.Need > 8) continue;
            }
            var site = half.Start with { Length = data.Length };
            // A short-lived framer does not keep its internal copy of SAS data across calls.
            var result = new BclDecoder(ushort.MaxValue).FeedDetailed(data);
            half.Clear();
            if (result.SessionInits == 1)
            {
                ResetEpoch("init");
                _epoch++;
                Event(site, "bcl", "init", "session-init");
            }
            else if (result.KnockEnvelopes == 1) Event(site, "bcl", "knock", "envelope");
            else if (result.Frames.Count == 1) Frame(site, result.Frames[0]);
            else
            {
                Event(site, "bcl", "lost", "reason=invalid-framing");
                LoseBoundary(half, "invalid-framing");
                break;
            }
        }
    }

    private void Frame(Site site, BclFrame f)
    {
        string fields = $"src={f.Src} dest={f.Dest} bytes={f.Length}";
        bool etch = f.Src == BclDestinations.Etch || f.Dest == BclDestinations.Etch;
        var pair = new Pair(f.Dest == BclDestinations.Etch ? f.Src : f.Dest, BclDestinations.Etch);
        if (f.Command == BclCommand.Handshake && BclHandshakePayload.TryParse(f.Payload, out var hs, out _))
            fields += $" version={hs!.Version} bufferSize={hs.BufferSize}";
        Event(site, "bcl", f.IsUnknownCommand ? "unknown" : f.Command.ToString().ToLowerInvariant(),
            f.IsUnknownCommand ? $"{fields} command={f.RawCommand}" : fields);
        if (etch && f.Command is BclCommand.Open or BclCommand.Close) ClearPair(pair, f.Command.ToString());
        if (f.Command != BclCommand.Data) return;
        if (f.Src == BclDestinations.Watchdog || f.Dest == BclDestinations.Watchdog)
            Event(site, "bcl", "watchdog", fields + $" knownPattern={f.Payload.AsSpan().SequenceEqual(BclConstants.WatchdogPing)}");
        else if (etch && f.Length > 0)
            Data(pair, site with { Offset = site.Offset + 8, Length = f.Length }, f.Payload);
        else if (!etch) Event(site, "bcl", "unknown", $"reason=unclassified-data {fields}");
    }

    private void Data(Pair pair, Site site, ReadOnlySpan<byte> bytes)
    {
        var key = (pair, site.Direction);
        var blocked = site.Direction == Phone ? _blockedPhone : _blockedHu;
        if (blocked[pair.Client]) return;
        if (!_streams.TryGetValue(key, out var stream))
        {
            if (_streams.Count == MaxStreams)
            {
                Event(site, "etch", "lost", $"channel={pair} reason=stream-limit");
                blocked[pair.Client] = true;
                return;
            }
            _streams[key] = stream = new();
        }
        while (!bytes.IsEmpty)
        {
            if (stream.Skip != 0)
            {
                int skip = (int)Math.Min(bytes.Length, stream.Skip);
                stream.Skip -= skip;
                bytes = bytes[skip..]; site = site with { Offset = site.Offset + skip };
                continue;
            }
            int n = Math.Min(stream.Need - (int)stream.Data.Length, bytes.Length);
            stream.Append(bytes[..n], site);
            bytes = bytes[n..]; site = site with { Offset = site.Offset + n };
            if (stream.Data.Length != stream.Need) continue;
            var buffer = stream.Data.GetBuffer();
            if (stream.Need == 8)
            {
                if (!buffer.AsSpan(0, 4).SequenceEqual(EtchCodec.Magic))
                {
                    // Fail closed on this channel: looking for magic inside a SAS blob can manufacture a call.
                    Event(stream.Parts[0], "etch", "lost", $"channel={pair} reason=no-envelope", stream.Reference);
                    blocked[pair.Client] = true;
                    stream.Clear(); _streams.Remove(key);
                    return;
                }
                uint length = BinaryPrimitives.ReadUInt32BigEndian(buffer.AsSpan(4));
                if (length > MaxEtchBody)
                {
                    Event(stream.Parts[0], "etch", "lost", $"channel={pair} reason=body-limit bytes={length}", stream.Reference);
                    stream.Clear(); stream.Skip = length;
                    continue;
                }
                stream.Need += (int)length;
                if (length != 0) continue;
            }
            Message(pair, stream.Parts[0], stream.Reference, buffer, stream.Need);
            stream.Clear();
        }
        if (stream.Data.Length == 0 && stream.Skip == 0) _streams.Remove(key);
    }

    public void Finish()
    {
        if (_finished) return;
        _finished = true;
        ResetEpoch("end-of-stream");
    }

    private void ClearPair(Pair pair, string reason)
    {
        _blockedPhone[pair.Client] = _blockedHu[pair.Client] = false;
        foreach (var key in _streams.Keys.Where(k => k.Item1 == pair).ToArray()) DropStream(key, reason);
        ClearCalls(pair, reason);
    }

    private void DropStream((Pair Pair, string Dir) key, string reason)
    {
        var stream = _streams[key];
        if (stream.Parts.Count != 0)
            Event(stream.Parts[0], "etch", "lost", $"channel={key.Pair} reason={reason} incompleteBytes={stream.Data.Length}", stream.Reference);
        stream.Clear();
        _streams.Remove(key);
    }

    private void ResetEpoch(string reason)
    {
        foreach (var half in new[] { _phone, _hu })
        {
            if (half.Count != 0)
                Event(half.Start with { Length = half.Count }, "bcl", "lost", $"reason={reason} incompleteBytes={half.Count}");
            half.Clear(); half.LostBoundary = false;
        }
        foreach (var key in _streams.Keys.ToArray()) DropStream(key, reason);
        ClearCalls(null, reason);
        _blockedPhone.SetAll(false); _blockedHu.SetAll(false);
    }

    private void LoseBoundary(Half half, string reason)
    {
        if (half.Count != 0)
            Event(half.Start with { Length = half.Count }, "bcl", "lost", $"reason={reason} incompleteBytes={half.Count}");
        half.Clear();
        half.LostBoundary = true; // never scan arbitrary bytes for a plausible BCL header
        // The opposite BCL and Etch streams remain contiguous even if this half lost bytes.
        string direction = half == _phone ? Phone : Hu;
        foreach (var key in _streams.Keys.Where(k => k.Item2 == direction).ToArray()) DropStream(key, reason);
        ClearCalls(null, reason);
    }

    private void Event(Site site, string layer, string name, string detail, string? reference = null) =>
        _emit(new(site.Utc, site.Direction, layer, name, $"epoch={_epoch} {detail}",
            _connection, reference ?? site.Reference, "bridge-wire/1"));
}
