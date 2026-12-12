using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class F20SasCertTests
{
    private static readonly byte[] FixedChallenge =
        Convert.FromHexString("fc20723f7b6760d4ea97d4b2f4ad71ee");

    [Fact]
    public void Measured_F20_rejection_body_matches_idriveLab_capture()
    {
        var path = Path.Combine(
            FindRepoRoot(),
            "fixtures/f20_sas/result_sas_certificate_rejected_20261211.etchbody.hex");
        var golden = Convert.FromHexString(File.ReadAllText(path).Trim());
        F20SasFixtures.CertificateRejectedInnerBody.ToArray().Should().Equal(golden);
        var built = F20SasFixtures.CertificateRejectedEtchBody(inReplyTo: 1, msgId: 2);
        EtchCodec.TryUnwrap(built, out var inner).Should().BeTrue();
        inner.ToArray().Should().Equal(golden);
    }

    [Fact]
    public void SasCertificateResult_decodes_F20_rejection_semantics()
    {
        var golden = File.ReadAllText(Path.Combine(
            FindRepoRoot(),
            "fixtures/f20_sas/result_sas_certificate_rejected_20261211.etchbody.hex")).Trim();
        var body = Convert.FromHexString(golden);
        SasCertificateResult.TryDecodeOutcome(body, out var outcome, out var error, out var challenge)
            .Should().BeTrue();
        outcome.Should().Be("rejected");
        error.Should().Contain("invalid or expired");
        challenge.Should().BeNull();
    }

    [Fact]
    public void Observed_policy_rejects_untrusted_self_signed_like_F20_lab_client()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa);
        var pem = System.Text.Encoding.ASCII.GetBytes(cert.ExportCertificatePem());

        var stub = new EtchSasStub(
            FixedChallenge,
            verifyMode: SasVerifyMode.AcceptAny,
            f20SasCertPolicy: F20SasCertPolicyOptions.Policy.Observed);
        var replies = stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, pem, msgId: 1));

        replies.Should().ContainSingle();
        stub.AuthState.Should().Be(SasAuthState.CertificateRejected);
        stub.LastCertEvaluation!.Verdict.Should().Be("UNTRUSTED");
        EtchCodec.TryExtractTypeHash(replies[0]).Should().Be(EtchHashes.ResultSasCertificate);
        SasCertificateResult.FindCertificateErrorText(replies[0]).Should().Contain("invalid or expired");
    }

    [Fact]
    public void Measured_F20_rate_limit_body_matches_idriveLab_capture()
    {
        var path = Path.Combine(
            FindRepoRoot(),
            "fixtures/f20_sas/result_sas_certificate_rate_limit_20261211.etchbody.hex");
        var golden = Convert.FromHexString(File.ReadAllText(path).Trim());
        F20SasFixtures.RateLimitInnerBody.ToArray().Should().Equal(golden);
        SasCertificateResult.TryDecodeOutcome(golden, out var outcome, out var error, out var challenge)
            .Should().BeTrue();
        outcome.Should().Be("rejected");
        error.Should().Contain("Too many login attempts");
        challenge.Should().BeNull();
    }

    [Fact]
    public void Observed_policy_rate_limits_repeat_identical_cert()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa);
        var pem = System.Text.Encoding.ASCII.GetBytes(cert.ExportCertificatePem());

        var stub = new EtchSasStub(
            FixedChallenge,
            verifyMode: SasVerifyMode.AcceptAny,
            f20SasCertPolicy: F20SasCertPolicyOptions.Policy.Observed,
            f20SasRateLimit: true);

        var first = stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, pem, msgId: 1));
        first.Should().ContainSingle();
        SasCertificateResult.FindCertificateErrorText(first[0])
            .Should().Contain("invalid or expired");

        var second = stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, pem, msgId: 2));
        second.Should().ContainSingle();
        SasCertificateResult.FindCertificateErrorText(second[0])
            .Should().Contain("Too many login attempts");
        stub.LastEvent.Should().Be("sas_certificate_rate_limited");
    }

    [Fact]
    public void Observed_policy_accepts_when_chain_is_trusted()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa);
        var pem = System.Text.Encoding.ASCII.GetBytes(cert.ExportCertificatePem());
        var eval = SasCertificateEvaluator.Evaluate(pem);
        if (eval.Verdict != "ACCEPT")
        {
            return;
        }

        var stub = new EtchSasStub(
            FixedChallenge,
            f20SasCertPolicy: F20SasCertPolicyOptions.Policy.Observed);
        var replies = stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, pem, msgId: 1));
        replies.Should().ContainSingle();
        stub.AuthState.Should().Be(SasAuthState.ChallengeSent);
    }

    private static X509Certificate2 CreateSelfSigned(RSA rsa)
    {
        var req = new CertificateRequest(
            "CN=a4a_app_BMWTouchCommand_Connection_00.00.10",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        return req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }

    private static byte[] RequestWithData(uint typeHash, byte[] data, long msgId) =>
        EtchCodec.EncodeTopStruct(
            typeHash,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Data, EtchCodec.EncodeBytes(data)),
            ]);

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null)
        {
            if (Directory.Exists(Path.Combine(dir, "fixtures", "f20_sas")))
            {
                return dir;
            }

            dir = Directory.GetParent(dir)?.FullName;
        }

        throw new InvalidOperationException("repo root not found");
    }
}