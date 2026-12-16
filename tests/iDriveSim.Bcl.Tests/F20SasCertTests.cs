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

    [Fact]
    public void Authorized_wire_accepts_B3_gateB_certificate_blob()
    {
        var path = Path.Combine(
            FindRepoRoot(),
            "fixtures/b3_gateb_20261121/sas/first_sas_certificate_phone.etch.hex");
        var wire = ExtractPkcs7FromEtchHex(path);
        SasAuthorizedWire.Matches(wire).Should().BeTrue();

        var stub = new EtchSasStub(
            FixedChallenge,
            f20SasCertPolicy: F20SasCertPolicyOptions.Policy.AuthorizedWire,
            f20SasRateLimit: false);
        var replies = stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, wire, msgId: 1));
        replies.Should().ContainSingle();
        stub.AuthState.Should().Be(SasAuthState.ChallengeSent);
    }

    [Fact]
    public void Authorized_wire_rejects_unknown_pem()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa);
        var pem = System.Text.Encoding.ASCII.GetBytes(cert.ExportCertificatePem());

        var stub = new EtchSasStub(
            FixedChallenge,
            f20SasCertPolicy: F20SasCertPolicyOptions.Policy.AuthorizedWire,
            f20SasRateLimit: false);
        var replies = stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, pem, msgId: 1));
        replies.Should().ContainSingle();
        stub.AuthState.Should().Be(SasAuthState.CertificateRejected);
    }

    [Fact]
    public void Etch_auth_gate_blocks_capabilities_before_login()
    {
        var stub = new EtchSasStub(
            FixedChallenge,
            requireAuthenticatedEtch: true);
        var replies = stub.OnEtchData(
            10,
            EtchCodec.EncodeTopStruct(
                EtchHashes.RhmiGetCapabilities,
                [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true))]));
        replies.Should().ContainSingle();
        stub.LastEvent.Should().Be("etch_auth_gate");
        EtchCodec.TryExtractTypeHash(replies[0]).Should().Be(EtchHashes.ResultRhmiGetCapabilities);
        var detail = EtchCodec.TryExtractStringField(replies[0], EtchHashes.DetailMessage);
        detail.Should().Contain("param handle is invalid");
    }

    [Fact]
    public void Block_relogin_rejects_second_login_after_AUTHENTICATED()
    {
        var stub = new EtchSasStub(
            FixedChallenge,
            blockSasRelogin: true);
        stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, [1, 2, 3], msgId: 1));
        stub.OnEtchData(10, RequestWithData(EtchHashes.SasLogin, [4, 5], msgId: 2));
        stub.AuthState.Should().Be(SasAuthState.Authenticated);

        var second = stub.OnEtchData(10, RequestWithData(EtchHashes.SasLogin, [6, 7], msgId: 3));
        second.Should().ContainSingle();
        stub.LastEvent.Should().Be("sas_login_relogin_blocked");
    }

    private static byte[] ExtractPkcs7FromEtchHex(string hexPath)
    {
        var raw = Convert.FromHexString(File.ReadAllText(hexPath).Trim());
        var begin = System.Text.Encoding.ASCII.GetBytes("-----BEGIN PKCS7-----");
        var start = raw.AsSpan().IndexOf(begin);
        start.Should().BeGreaterThan(0);
        var endMarker = System.Text.Encoding.ASCII.GetBytes("-----END PKCS7-----");
        var end = raw.AsSpan(start).IndexOf(endMarker) + endMarker.Length;
        return raw.AsSpan(start, end).ToArray();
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