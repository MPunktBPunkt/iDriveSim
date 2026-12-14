namespace iDriveSim.Core.Media;

/// <summary>Last screen-mirror / IMAGEDATA frame for lab preview (separate from icon gallery).</summary>
public sealed record RhmiLiveFrame(
    int? Handle,
    int? ModelId,
    string ContentType,
    int ByteLength,
    int? Width,
    int? Height,
    double? FramesPerSecond,
    string Base64,
    DateTimeOffset UpdatedAt);

/// <summary>Ring of one frame — updated by wire decode or <c>POST /api/lab/inject-frame</c>.</summary>
public sealed class RhmiLiveFrameStore
{
    private readonly object _gate = new();
    private RhmiLiveFrame? _current;
    private DateTimeOffset? _previousAt;
    private int _frameCount;

    public RhmiLiveFrame? Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    public void Publish(int? handle, int? modelId, byte[] bytes, string contentType)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        RhmiImageProbe.TryDimensions(bytes, contentType, out var width, out var height);
        var now = DateTimeOffset.UtcNow;
        double? fps = null;
        lock (_gate)
        {
            _frameCount++;
            if (_previousAt is DateTimeOffset prev)
            {
                var dt = (now - prev).TotalSeconds;
                if (dt > 0.05 && dt < 10)
                {
                    fps = 1.0 / dt;
                }
            }

            _previousAt = now;
            _current = new RhmiLiveFrame(
                handle,
                modelId,
                contentType,
                bytes.Length,
                width,
                height,
                fps,
                Convert.ToBase64String(bytes),
                now);
        }
    }
}

internal static class RhmiImageProbe
{
    public static bool TryDimensions(byte[] bytes, string contentType, out int? width, out int? height)
    {
        width = null;
        height = null;
        if (bytes.Length < 24)
        {
            return false;
        }

        if (contentType.Contains("png", StringComparison.OrdinalIgnoreCase)
            || bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50)
        {
            if (bytes.Length >= 24)
            {
                width = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16, 4));
                height = (int)System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20, 4));
            }

            return width > 0;
        }

        if (contentType.Contains("jpeg", StringComparison.OrdinalIgnoreCase)
            || bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xD8)
        {
            for (var i = 2; i + 8 < bytes.Length; i++)
            {
                if (bytes[i] != 0xFF)
                {
                    continue;
                }

                var marker = bytes[i + 1];
                if (marker is 0xC0 or 0xC1 or 0xC2)
                {
                    height = (bytes[i + 5] << 8) | bytes[i + 6];
                    width = (bytes[i + 7] << 8) | bytes[i + 8];
                    return width > 0;
                }
            }
        }

        return false;
    }
}