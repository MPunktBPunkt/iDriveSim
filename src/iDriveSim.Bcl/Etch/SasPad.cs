using System.Buffers.Binary;
using System.Security.Cryptography;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Observe-only SAS pad transform (bt-analyzer wire FACT 2026-11-20).
/// <c>pad16 = MD5(u32_be)</c> → <c>xored = challenge XOR pad16</c> → <c>digest = MD5(xored)</c>.
/// APP_AUTH pad input is <see cref="AppAuthPadU32"/> (<c>0x02000000</c>), not the X509 serial.
/// </summary>
public static class SasPad
{
    /// <summary>APP_AUTH CertificateType as BE u32 — wire-validated pad input.</summary>
    public const uint AppAuthPadU32 = 0x0200_0000;

    /// <summary>Canonical pad16 for APP_AUTH: MD5(02 00 00 00).</summary>
    public static readonly byte[] AppAuthPad16 =
        Convert.FromHexString("f2dd0dedb2c260419ece4a9e03b2e828");

    public static byte[] Pad16FromU32(uint serialU32)
    {
        Span<byte> be = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(be, serialU32);
        return MD5.HashData(be);
    }

    public static SasPadTransform ChallengeTransform(ReadOnlySpan<byte> challenge16, uint serialU32 = AppAuthPadU32)
    {
        if (challenge16.Length != 16)
        {
            throw new ArgumentException("challenge must be 16 bytes", nameof(challenge16));
        }

        var pad = Pad16FromU32(serialU32);
        var xored = new byte[16];
        for (var i = 0; i < 16; i++)
        {
            xored[i] = (byte)(challenge16[i] ^ pad[i]);
        }

        var digest = MD5.HashData(xored);
        return new SasPadTransform(serialU32, pad, xored, digest);
    }
}

/// <summary>Result of the public SAS pad pipeline (no signing).</summary>
public sealed record SasPadTransform(
    uint SerialU32,
    byte[] Pad16,
    byte[] Xored,
    byte[] DigestMd5)
{
    public string Pad16Hex => Convert.ToHexString(Pad16).ToLowerInvariant();
    public string XoredHex => Convert.ToHexString(Xored).ToLowerInvariant();
    public string DigestMd5Hex => Convert.ToHexString(DigestMd5).ToLowerInvariant();
}
