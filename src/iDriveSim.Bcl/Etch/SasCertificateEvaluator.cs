using System.Security.Cryptography.X509Certificates;

namespace iDriveSim.Bcl.Etch;

/// <summary>HU-side certificate checks before issuing a SAS challenge (F20 field alignment).</summary>
public static class SasCertificateEvaluator
{
    public const string F20RejectMessage = "Certificate is invalid or expired.";

    public sealed record Evaluation(string Verdict, string? Subject, string? Detail)
    {
        public bool AcceptChallenge => Verdict == "ACCEPT";
        public bool RejectLikeF20 => Verdict is "UNPARSEABLE" or "EXPIRED" or "UNTRUSTED";
    }

    public static Evaluation Evaluate(ReadOnlySpan<byte> certBlob, DateTimeOffset? utcNow = null)
    {
        if (certBlob.IsEmpty)
        {
            return new("UNPARSEABLE", null, "empty");
        }

        var now = utcNow ?? DateTimeOffset.UtcNow;
        var certs = SasVerify.ExtractCertificates(certBlob);
        try
        {
            if (certs.Count == 0)
            {
                return new("UNPARSEABLE", null, "no_x509_leaf");
            }

            var leaf = PickEndEntity(certs);
            if (leaf.NotAfter < now)
            {
                return new("EXPIRED", leaf.Subject, "not_after");
            }

            if (leaf.NotBefore > now)
            {
                return new("EXPIRED", leaf.Subject, "not_before");
            }

            if (!TryTrustChain(leaf, out var chainDetail))
            {
                return new("UNTRUSTED", leaf.Subject, chainDetail);
            }

            return new("ACCEPT", leaf.Subject, null);
        }
        finally
        {
            foreach (var c in certs)
            {
                c.Dispose();
            }
        }
    }

    public static bool ShouldReject(Evaluation eval, F20SasCertPolicyOptions.Policy policy, SasVerifyMode verifyMode)
    {
        if (eval.AcceptChallenge)
        {
            return false;
        }

        if (policy == F20SasCertPolicyOptions.Policy.Observed)
        {
            return eval.RejectLikeF20;
        }

        if (policy == F20SasCertPolicyOptions.Policy.StrictDates
            || verifyMode == SasVerifyMode.Strict)
        {
            return eval.Verdict is "UNPARSEABLE" or "EXPIRED";
        }

        return false;
    }

    private static X509Certificate2 PickEndEntity(IReadOnlyList<X509Certificate2> certs)
    {
        // PKCS#7 bags are leaves-first in our DER scan; prefer the TouchCommand / APP_AUTH CN when present.
        foreach (var c in certs)
        {
            if (c.Subject.Contains("TouchCommand", StringComparison.OrdinalIgnoreCase))
            {
                return c;
            }
        }

        return certs[0];
    }

    private static bool TryTrustChain(X509Certificate2 leaf, out string detail)
    {
        using var chain = new X509Chain();
        chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
        chain.ChainPolicy.VerificationTime = DateTime.UtcNow;
        if (!chain.Build(leaf))
        {
            detail = "chain_build_failed";
            return false;
        }

        if (chain.ChainStatus.Any(s => s.Status == X509ChainStatusFlags.UntrustedRoot))
        {
            detail = "untrusted_root";
            return false;
        }

        detail = "ok";
        return true;
    }
}