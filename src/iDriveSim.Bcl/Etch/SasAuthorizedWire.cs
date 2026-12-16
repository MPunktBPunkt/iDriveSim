using System.Security.Cryptography;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// F20 / AAIdrive Kit-merge wire class accepted before SAS challenge (iDriveLab session 20261215-134131).
/// </summary>
public static class SasAuthorizedWire
{
    /// <summary>Observed merged PKCS#7 wire length at F20 (smartthings + connection).</summary>
    public const int FieldMergeWireLength = 6774;

    /// <summary>SHA-256 prefix of AAIdrive / iDriveLab merged wire at F20 (Dec 2025).</summary>
    public const string FieldMergeSha256Prefix = "b512116d5a65f0fc";

    /// <summary>B3 Gate B first-pair phone wire (lab golden, shorter PEM bundle).</summary>
    public const string B3GateBSha256Prefix = "f8523ba84ad33245";

    public static bool Matches(ReadOnlySpan<byte> wire)
    {
        if (wire.IsEmpty)
        {
            return false;
        }

        if (wire.Length == FieldMergeWireLength)
        {
            return true;
        }

        var hex = Convert.ToHexString(SHA256.HashData(wire)).ToLowerInvariant();
        if (hex.StartsWith(FieldMergeSha256Prefix, StringComparison.Ordinal)
            || hex.StartsWith(B3GateBSha256Prefix, StringComparison.Ordinal))
        {
            return true;
        }

        return false;
    }
}