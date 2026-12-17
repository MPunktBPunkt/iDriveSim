namespace iDriveSim.Core.Media;

/// <summary>One phone graphic served by <c>/api/phone-graphics</c>. Bytes stay out of <c>/api/state</c>.</summary>
public sealed record PhoneGraphicInfo(
    string Id, string Label, string Kind, string ContentType, int? Width = null, int? Height = null);

public readonly record struct PhoneGraphicBytes(byte[] Bytes, string ContentType);

/// <summary>
/// In-memory gallery of images the phone actually sent (icons, covers, other blobs).
/// Idle and disconnect do not clear it, so the preview does not flash empty between sessions.
/// </summary>
public sealed class PhoneGraphicStore
{
    public const int MaxItems = 64;

    private readonly object _gate = new();
    private readonly List<Item> _items = [];

    private sealed record Item(string Id, string Label, string Kind, string ContentType, byte[] Bytes);

    public void Upsert(string id, string label, string kind, string contentType, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(id);
        ArgumentNullException.ThrowIfNull(bytes);
        lock (_gate)
        {
            var index = _items.FindIndex(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                var current = _items[index];
                var nextKind = Rank(kind) >= Rank(current.Kind) ? kind : current.Kind;
                var nextLabel = Rank(kind) > Rank(current.Kind) || string.IsNullOrWhiteSpace(current.Label)
                    ? label
                    : current.Label;
                if (nextKind != current.Kind || nextLabel != current.Label)
                {
                    _items[index] = current with { Label = nextLabel, Kind = nextKind };
                }

                return;
            }

            _items.Add(new Item(id, label, kind, contentType, bytes));
            while (_items.Count > MaxItems)
            {
                var drop = _items.FindIndex(item => item.Kind != "icon");
                _items.RemoveAt(drop < 0 ? 0 : drop);
            }
        }
    }

    public IReadOnlyList<PhoneGraphicInfo> List()
    {
        lock (_gate)
        {
            return _items
                .Select(item =>
                {
                    RhmiImageProbe.TryDimensions(item.Bytes, item.ContentType, out var width, out var height);
                    return new PhoneGraphicInfo(item.Id, item.Label, item.Kind, item.ContentType, width, height);
                })
                .ToArray();
        }
    }

    public PhoneGraphicBytes? TryGet(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length != 16 || !id.All(Uri.IsHexDigit))
        {
            return null;
        }

        lock (_gate)
        {
            var item = _items.Find(entry => string.Equals(entry.Id, id, StringComparison.OrdinalIgnoreCase));
            return item is null ? null : new PhoneGraphicBytes(item.Bytes, item.ContentType);
        }
    }

    private static int Rank(string kind) => kind switch
    {
        "icon" => 4,
        "cover" => 3,
        "resource" => 2,
        _ => 1,
    };
}
