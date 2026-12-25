namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Which RHMI resource digests the simulated HU treats as authorized per SAS-APP-Leaf (desk model).
/// </summary>
public static class RhmiSasDigestCatalog
{
    public static bool Allows(RhmiSasLeafMode leaf, string? digestHex)
    {
        if (string.IsNullOrWhiteSpace(digestHex))
        {
            return false;
        }

        return leaf switch
        {
            RhmiSasLeafMode.LabTolerant => LegacyLabObserved(digestHex),
            RhmiSasLeafMode.Spotify => SpotifyObserved(digestHex),
            RhmiSasLeafMode.Smartthings => LegacyLabObserved(digestHex) && !Id5SpotifyBundle(digestHex),
            _ => false,
        };
    }

    public static IReadOnlyList<string> SpotifyDigestSeeds() =>
    [
        MusicRhmiSpine.DescriptionMd5Hex,
        MusicRhmiSpine.DescriptionSha256Hex,
        RhmiPartnerDigests.Id5TextDbSha256,
        RhmiPartnerDigests.Id5ImageDbSha256,
    ];

    private static bool SpotifyObserved(string digest) =>
        LegacyLabObserved(digest) || Id5SpotifyBundle(digest);

    private static bool Id5SpotifyBundle(string digest) =>
        digest.Equals(RhmiPartnerDigests.Id5TextDbSha256, StringComparison.OrdinalIgnoreCase)
        || digest.Equals(RhmiPartnerDigests.Id5ImageDbSha256, StringComparison.OrdinalIgnoreCase)
        || digest.Equals(MusicRhmiSpine.DescriptionSha256Hex, StringComparison.OrdinalIgnoreCase)
        || digest.Equals(MusicRhmiSpine.DescriptionMd5Hex, StringComparison.OrdinalIgnoreCase);

    private static bool LegacyLabObserved(string digest) =>
        digest.Equals(MusicRhmiSpine.DescriptionMd5Hex, StringComparison.OrdinalIgnoreCase)
        || digest.Equals(MusicRhmiSpine.DescriptionSha256Hex, StringComparison.OrdinalIgnoreCase)
        || digest.Equals(RhmiPartnerDigests.LabMinimalDescriptionMd5, StringComparison.OrdinalIgnoreCase)
        || digest.Equals(RhmiPartnerDigests.LabMinimalDescriptionSha256, StringComparison.OrdinalIgnoreCase);
}