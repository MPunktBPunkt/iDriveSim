namespace iDriveSim.Bcl.Etch;

/// <summary>MEASURED wire fragments from real F20 NBT (iDriveLab 2026-12-11, D4:36:39:CF:E1:B5).</summary>
public static class F20SasFixtures
{
    /// <summary>
    /// Inner Etch body (no DEADBEEF wrap) for <c>_result_sas_certificate</c> rejection
    /// (SecurityException, not 16-B challenge).
    /// </summary>
    public static ReadOnlySpan<byte> CertificateRejectedInnerBody => InvalidOrExpiredInnerBody;

    /// <summary>Wraps the measured rejection body. <paramref name="inReplyTo"/> / <paramref name="msgId"/> are accepted for API symmetry; F20 echoes IDs with Etch forms we do not re-encode byte-identically yet.</summary>
    public static byte[] CertificateRejectedEtchBody(long inReplyTo, long msgId) =>
        EtchCodec.Wrap(InvalidOrExpiredInnerBody);

    /// <summary>MEASURED rate-limit body (not a 16-B challenge).</summary>
    public static ReadOnlySpan<byte> RateLimitInnerBody => RateLimitBody;

    public static byte[] RateLimitRejectedEtchBody(long inReplyTo, long msgId) =>
        EtchCodec.Wrap(RateLimitBody);

    /// <summary>TC_CUSTOM SecurityException with F20 literal (includes leading quote on wire).</summary>
    public static byte[] CertificateRejectedSecurityException { get; } = Convert.FromHexString(
        "95864bbacb4d0286a5c355be688622d75bde9322436572746966696361746520697320696e76616c6964206f7220657870697265642e81");

    public const string InvalidOrExpiredMessage = "Certificate is invalid or expired.";
    public const string RateLimitMessage = "Too many login attempts.";

    private static readonly byte[] InvalidOrExpiredInnerBody = Convert.FromHexString(
        "03869c6372b803868104fdc295864bbacb4d0286a5c355be688622d75bde9322436572746966696361746520697320696e76616c6964206f7220657870697265642e8186eda8c9a601866306b468870006625d25ff66f581");

    private static readonly byte[] RateLimitBody = Convert.FromHexString(
        "03869c6372b803868104fdc295864bbacb4d0286a5c355be678622d75bde9318546f6f206d616e79206c6f67696e20617474656d7074732e8186eda8c9a602866306b468870006625f4c6cdf4981");
}