namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Cache model, not a model of BMW resource authorization.
/// iDrive Basic <see cref="RhmiPartnerDigests.BasicMinimalDescriptionMd5"/> is intentionally omitted from
/// <see cref="Observed"/> — F20 rejects unauthorized DESCRIPTION; lab profile still accepts uploads after a miss.
/// </summary>
internal enum RhmiResourceMode { AcceptAll, B3CacheHit, F20Field }

internal sealed class RhmiResourcePolicy(RhmiResourceMode mode, RhmiResourceCache cache, RhmiSasLeafMode leaf)
{
    private bool Observed(string? digest) =>
        mode == RhmiResourceMode.F20Field
            ? RhmiSasDigestCatalog.Allows(leaf, digest)
            : RhmiSasDigestCatalog.Allows(RhmiSasLeafMode.LabTolerant, digest);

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
