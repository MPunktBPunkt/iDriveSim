namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Public RHMI DESCRIPTION fingerprints from iDriveLab partner assets (no SAS material).
/// Basic uses its own XML (933 B); iDriveLab console uses <c>rhmi_minimal_description.xml</c> (930 B).
/// </summary>
public static class RhmiPartnerDigests
{
    /// <summary>iDriveLab <c>assets/lab/rhmi_minimal_description.xml</c> (LAB_MINIMAL).</summary>
    public const string LabMinimalDescriptionMd5 = "4a5f7cb8d170d3fd4c358702bf0dd158";
    public const string LabMinimalDescriptionSha256 =
        "b7224f4f962565b9143eeed19cd56183bad7fb5f212fb717dcbd91536bf6c5a0";

    /// <summary>iDrive Basic <c>rhmi/rhmi_basic_minimal_description.xml</c> (profil basic-minimal).</summary>
    public const string BasicMinimalDescriptionMd5 = "615d1bed6b9e38b8b93f079caf1bc272";
    public const string BasicMinimalDescriptionSha256 =
        "7a68e6b55cf815c4464c97b3b66e91dcdedef76c40f7056e83541b2e1a737e7e";

    public const string BasicRhmiAppId = "lab.idrive.basic.rhmi";

    /// <summary>ID5 Spotify bundle (F20 #34/#36 resource SHA-256).</summary>
    public const string Id5TextDbSha256 =
        "075b21ee7693ccf289679a24ff9b5e3dbe380b132e9d5eab4d8866769fdfdbea";

    public const string Id5ImageDbSha256 =
        "bb927bab7d37519c0ee39f48e91c466e31165ff8ab5a5ec675c4cc7647733d40";

    public const int Id5DescriptionBytes = 92_085;
    public const int Id5TextDbBytes = 393;
    public const int Id5ImageDbBytes = 162_483;
}