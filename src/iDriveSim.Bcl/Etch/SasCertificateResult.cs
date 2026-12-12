using System.Text;
using System.Text.RegularExpressions;

namespace iDriveSim.Bcl.Etch;

/// <summary>Decode <c>_result_sas_certificate</c> success vs F20 rejection (iDriveLab session 20261211-153600).</summary>
public static class SasCertificateResult
{
    private static readonly Regex CertError = new(
        @"(Certificate[\x20-\x7e]{4,120}|Too many login attempts\.?)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static bool TryDecodeOutcome(ReadOnlySpan<byte> etchBody, out string authOutcome, out string? certificateError,
        out string? challengeHex)
    {
        authOutcome = "unknown";
        certificateError = null;
        challengeHex = null;
        if (etchBody.Length < 8)
        {
            return false;
        }

        var err = FindCertificateErrorText(etchBody);
        if (EtchCodec.TryExtractBytesField(etchBody, EtchHashes.Result) is { Length: 16 } challenge && err == null)
        {
            authOutcome = "challenge";
            challengeHex = Convert.ToHexString(challenge).ToLowerInvariant();
            return true;
        }

        if (err != null)
        {
            authOutcome = "rejected";
            certificateError = err;
            return true;
        }

        return false;
    }

    public static string? FindCertificateErrorText(ReadOnlySpan<byte> etchBody)
    {
        var latin = Encoding.GetEncoding("ISO-8859-1").GetString(etchBody);
        var m = CertError.Match(latin);
        if (m.Success)
        {
            return m.Value.Trim();
        }

        return null;
    }
}