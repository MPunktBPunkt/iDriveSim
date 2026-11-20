using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Observe-only RSA-VERIFY for SAS login signatures.
/// PKCS#1 v1.5 + DigestInfo-MD5 against the wire certificate public key — no private key.
/// Canonical: bt-analyzer <c>sas_pad_crosscheck.py</c> / SAS_PAD_RSA_VERIFY_LAB_20261120.
/// </summary>
public static class SasVerify
{
    /// <summary>RFC 8017 DigestInfo prefix for MD5 (18 bytes) before the 16-byte digest.</summary>
    public static readonly byte[] DigestInfoMd5Prefix =
        Convert.FromHexString("3020300c06082a864886f70d020505000410");

    public static bool VerifyDigestInfoMd5(RSA publicKey, ReadOnlySpan<byte> digest16, ReadOnlySpan<byte> signature)
    {
        if (digest16.Length != 16)
        {
            throw new ArgumentException("digest must be 16 bytes", nameof(digest16));
        }

        return publicKey.VerifyHash(
            digest16,
            signature,
            HashAlgorithmName.MD5,
            RSASignaturePadding.Pkcs1);
    }

    public static bool VerifyDigestInfoMd5(
        X509Certificate2 certificate,
        ReadOnlySpan<byte> digest16,
        ReadOnlySpan<byte> signature)
    {
        using var rsa = certificate.GetRSAPublicKey();
        return rsa is not null && VerifyDigestInfoMd5(rsa, digest16, signature);
    }

    /// <summary>
    /// Full observe pipeline: pad transform + RSA-VERIFY against PKCS#7 / X509 leaves.
    /// </summary>
    public static SasVerifyResult VerifySession(
        ReadOnlySpan<byte> certBlobPemOrDer,
        ReadOnlySpan<byte> challenge16,
        ReadOnlySpan<byte> signature,
        uint padU32 = SasPad.AppAuthPadU32)
    {
        var transform = SasPad.ChallengeTransform(challenge16, padU32);
        var certs = ExtractCertificates(certBlobPemOrDer);
        try
        {
            if (certs.Count == 0)
            {
                return Fail(transform, signature.Length, 0, "INVALID_NO_CERT");
            }

            foreach (var cert in certs)
            {
                try
                {
                    if (VerifyDigestInfoMd5(cert, transform.DigestMd5, signature))
                    {
                        return new SasVerifyResult(
                            Verdict: "VALID",
                            RsaVerifyOk: true,
                            DigestMatch: true,
                            Transform: transform,
                            SignatureLength: signature.Length,
                            CertCount: certs.Count,
                            SignerSubject: cert.Subject,
                            Pkcs1: "PKCS1_v1_5_DigestInfo_MD5");
                    }
                }
                catch (CryptographicException)
                {
                    // try next leaf
                }
            }

            return Fail(transform, signature.Length, certs.Count, "INVALID");
        }
        finally
        {
            foreach (var c in certs)
            {
                c.Dispose();
            }
        }
    }

    /// <summary>
    /// Extract X509 leaves from PEM certificate(s), raw DER, or PKCS#7 bags
    /// (DER SEQUENCE scan — no System.Security.Cryptography.Pkcs dependency).
    /// </summary>
    public static IReadOnlyList<X509Certificate2> ExtractCertificates(ReadOnlySpan<byte> pemOrDer)
    {
        var list = new List<X509Certificate2>();
        var bytes = pemOrDer.ToArray();
        var text = System.Text.Encoding.ASCII.GetString(bytes);

        if (text.Contains("BEGIN CERTIFICATE", StringComparison.Ordinal))
        {
            foreach (var pem in SplitPemBlocks(text, "CERTIFICATE"))
            {
                try
                {
                    list.Add(X509Certificate2.CreateFromPem(pem));
                }
                catch (CryptographicException)
                {
                    // skip
                }
            }

            if (list.Count > 0)
            {
                return Dedup(list);
            }
        }

        byte[] der = bytes;
        if (text.Contains("BEGIN PKCS7", StringComparison.Ordinal))
        {
            try
            {
                der = DecodePemBody(text, "PKCS7");
            }
            catch (FormatException)
            {
                // keep raw bytes
            }
        }

        // Whole buffer as single X509?
        TryAddDer(der, list);
        if (list.Count == 0)
        {
            // PKCS#7 / CMS: embedded Certificate SEQUENCEs (0x30 …).
            ScanDerForCertificates(der, list);
        }

        return Dedup(list);
    }

    private static void ScanDerForCertificates(ReadOnlySpan<byte> der, List<X509Certificate2> list)
    {
        for (var i = 0; i < der.Length - 4; i++)
        {
            if (der[i] != 0x30)
            {
                continue;
            }

            if (!TryParseLength(der[(i + 1)..], out var len, out var lenBytes))
            {
                continue;
            }

            var total = 1 + lenBytes + len;
            if (total < 128 || i + total > der.Length)
            {
                continue;
            }

            TryAddDer(der.Slice(i, total), list);
        }
    }

    private static void TryAddDer(ReadOnlySpan<byte> der, List<X509Certificate2> list)
    {
        try
        {
            list.Add(new X509Certificate2(der.ToArray()));
        }
        catch (CryptographicException)
        {
            // not a cert at this offset
        }
    }

    private static List<X509Certificate2> Dedup(List<X509Certificate2> list)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var outList = new List<X509Certificate2>();
        foreach (var c in list)
        {
            var key = c.Thumbprint;
            if (seen.Add(key))
            {
                outList.Add(c);
            }
            else
            {
                c.Dispose();
            }
        }

        return outList;
    }

    private static bool TryParseLength(ReadOnlySpan<byte> span, out int length, out int bytesUsed)
    {
        length = 0;
        bytesUsed = 0;
        if (span.Length == 0)
        {
            return false;
        }

        var b0 = span[0];
        if (b0 < 0x80)
        {
            length = b0;
            bytesUsed = 1;
            return true;
        }

        var n = b0 & 0x7F;
        if (n is 0 or > 3 || span.Length < 1 + n)
        {
            return false;
        }

        var len = 0;
        for (var i = 0; i < n; i++)
        {
            len = (len << 8) | span[1 + i];
        }

        length = len;
        bytesUsed = 1 + n;
        return true;
    }

    private static byte[] DecodePemBody(string text, string label)
    {
        var begin = $"-----BEGIN {label}-----";
        var end = $"-----END {label}-----";
        var start = text.IndexOf(begin, StringComparison.Ordinal);
        var stop = text.IndexOf(end, StringComparison.Ordinal);
        if (start < 0 || stop < 0)
        {
            throw new FormatException($"{label} PEM markers missing");
        }

        var b64 = text[(start + begin.Length)..stop]
            .Replace("\r", "", StringComparison.Ordinal)
            .Replace("\n", "", StringComparison.Ordinal)
            .Trim();
        return Convert.FromBase64String(b64);
    }

    private static IEnumerable<string> SplitPemBlocks(string text, string label)
    {
        var begin = $"-----BEGIN {label}-----";
        var end = $"-----END {label}-----";
        var idx = 0;
        while (true)
        {
            var start = text.IndexOf(begin, idx, StringComparison.Ordinal);
            if (start < 0)
            {
                yield break;
            }

            var stop = text.IndexOf(end, start, StringComparison.Ordinal);
            if (stop < 0)
            {
                yield break;
            }

            yield return text[start..(stop + end.Length)];
            idx = stop + end.Length;
        }
    }

    private static SasVerifyResult Fail(
        SasPadTransform transform,
        int sigLen,
        int certCount,
        string verdict) =>
        new(
            Verdict: verdict,
            RsaVerifyOk: false,
            DigestMatch: false,
            Transform: transform,
            SignatureLength: sigLen,
            CertCount: certCount,
            SignerSubject: null,
            Pkcs1: null);
}

/// <summary>Observe-only verify outcome (matches sas_pad_crosscheck verdict vocabulary).</summary>
public sealed record SasVerifyResult(
    string Verdict,
    bool RsaVerifyOk,
    bool DigestMatch,
    SasPadTransform Transform,
    int SignatureLength,
    int CertCount,
    string? SignerSubject,
    string? Pkcs1);
