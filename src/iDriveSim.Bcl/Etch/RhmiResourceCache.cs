namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Resource lifecycle: UNKNOWN → checkResource → available | setResource required.
/// B3 Field session: 11× true, 0× setResource (cache hit).
/// </summary>
public enum RhmiResourceStatus
{
    Unknown = 0,
    Available = 1,
    Missing = 2,
}

public sealed class RhmiResourceCache
{
    private readonly Dictionary<string, RhmiResourceStatus> _byDigest =
        new(StringComparer.OrdinalIgnoreCase);

    public int CheckSeen { get; private set; }
    public int CheckTrue { get; private set; }
    public int CheckFalse { get; private set; }
    public int SetResourceSeen { get; private set; }
    public int SetResourceCacheHits { get; private set; }

    public void SeedAvailable(string digestHex) =>
        _byDigest[Normalize(digestHex)] = RhmiResourceStatus.Available;

    public void SeedMusicDescriptionFromB3()
    {
        SeedAvailable(MusicRhmiSpine.DescriptionMd5Hex);
        SeedAvailable(MusicRhmiSpine.DescriptionSha256Hex);
    }

    public void SeedId5SpotifyCacheHits()
    {
        foreach (var digest in RhmiSasDigestCatalog.SpotifyDigestSeeds())
        {
            SeedAvailable(digest);
        }
    }

    public RhmiResourceStatus Lookup(string? digestHex)
    {
        if (string.IsNullOrWhiteSpace(digestHex))
        {
            return RhmiResourceStatus.Unknown;
        }

        return _byDigest.TryGetValue(Normalize(digestHex), out var st)
            ? st
            : RhmiResourceStatus.Unknown;
    }

    /// <summary>Record a checkResource probe; returns whether HU should answer true.</summary>
    public bool Check(string? digestHex)
    {
        CheckSeen++;
        if (string.IsNullOrWhiteSpace(digestHex))
        {
            CheckFalse++;
            return false;
        }

        var key = Normalize(digestHex);
        var st = Lookup(key);
        if (st == RhmiResourceStatus.Available)
        {
            CheckTrue++;
            return true;
        }

        CheckFalse++;
        if (st == RhmiResourceStatus.Unknown)
        {
            _byDigest[key] = RhmiResourceStatus.Missing;
        }

        return false;
    }

    public void MarkUploaded(string? digestHex)
    {
        SetResourceSeen++;
        if (!string.IsNullOrWhiteSpace(digestHex))
        {
            _byDigest[Normalize(digestHex)] = RhmiResourceStatus.Available;
        }
    }

    /// <summary>
    /// AAIdrive <c>rhmi_setResourceCached</c> path: digest already on HU is a cache hit
    /// (same semantics as <see cref="Check"/> = true). Still void-acks on wire.
    /// </summary>
    public bool NoteSetResourceCached(string? digestHex)
    {
        SetResourceSeen++;
        if (string.IsNullOrWhiteSpace(digestHex))
        {
            return false;
        }

        var key = Normalize(digestHex);
        if (Lookup(key) == RhmiResourceStatus.Available)
        {
            SetResourceCacheHits++;
            return true;
        }

        _byDigest[key] = RhmiResourceStatus.Available;
        return false;
    }

    private static string Normalize(string hex) =>
        hex.Replace("-", "", StringComparison.Ordinal).Trim().ToLowerInvariant();
}
