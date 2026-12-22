namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Cache model, not a model of BMW resource authorization.
/// iDrive Basic <see cref="RhmiPartnerDigests.BasicMinimalDescriptionMd5"/> is intentionally omitted from
/// <see cref="Observed"/> — F20 rejects unauthorized DESCRIPTION; lab profile still accepts uploads after a miss.
/// </summary>
internal enum RhmiResourceMode { AcceptAll, B3CacheHit, F20Field }

internal sealed class RhmiResourcePolicy(RhmiResourceMode mode, RhmiResourceCache cache)
{
    // resource_checks.json records 11 hits but only identifies this DESCRIPTION.
    private static bool Observed(string? digest) =>
        string.Equals(digest, MusicRhmiSpine.DescriptionMd5Hex, StringComparison.OrdinalIgnoreCase)
        || string.Equals(digest, MusicRhmiSpine.DescriptionSha256Hex, StringComparison.OrdinalIgnoreCase)
        || string.Equals(digest, RhmiPartnerDigests.LabMinimalDescriptionMd5, StringComparison.OrdinalIgnoreCase)
        || string.Equals(digest, RhmiPartnerDigests.LabMinimalDescriptionSha256, StringComparison.OrdinalIgnoreCase);

    public bool Check(string? digest, bool description)
    {
        if (mode == RhmiResourceMode.F20Field)
            return cache.Check(Observed(digest) ? digest : null);

        if (mode == RhmiResourceMode.B3CacheHit && digest != null && !description)
            cache.SeedAvailable(digest);
        if (digest == null && cache.Lookup(MusicRhmiSpine.DescriptionMd5Hex) == RhmiResourceStatus.Available)
            digest = MusicRhmiSpine.DescriptionMd5Hex;
        return cache.Check(digest);
    }

    // C-POST-RHMI-005/007: two observed failures. Rejecting other unknown
    // resources is a conservative simulation rule, not a measured universal law.
    public bool AcceptUpload(string? digest) => mode != RhmiResourceMode.F20Field || Observed(digest);
}
