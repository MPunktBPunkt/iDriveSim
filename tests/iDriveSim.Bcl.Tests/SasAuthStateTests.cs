using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class SasAuthStateTests
{
    private static readonly byte[] FixedChallenge =
        Convert.FromHexString("fc20723f7b6760d4ea97d4b2f4ad71ee");

    [Fact]
    public void AcceptAny_cert_login_reaches_AUTHENTICATED()
    {
        var stub = new EtchSasStub(FixedChallenge, verifyMode: SasVerifyMode.AcceptAny);
        stub.AuthState.Should().Be(SasAuthState.AuthIdle);

        stub.OnEtchData(10, MinimalRequest(EtchHashes.SasCertificate, msgId: 1));
        stub.AuthState.Should().Be(SasAuthState.ChallengeSent);
        stub.ChallengesSent.Should().Be(1);

        stub.OnEtchData(10, MinimalRequest(EtchHashes.SasLogin, msgId: 2));
        stub.AuthState.Should().Be(SasAuthState.Authenticated);
        stub.LoginsSeen.Should().Be(1);

        var snap = stub.EvidenceSnapshot();
        snap.AuthState.Should().Be(SasAuthState.Authenticated);
        snap.ChallengeHex.Should().Be(Convert.ToHexString(FixedChallenge).ToLowerInvariant());
        snap.EffectiveSerialU32.Should().Be(SasPad.AppAuthPadU32);
        snap.PadU32Source.Should().Be("APP_AUTH_CertificateType");
        snap.DigestMd5Hex.Should().Be("06fae79665b94ec3ccf5fa3fabd0e85e");
    }

    [Fact]
    public void Observe_accepts_and_records_VALID_verify()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa);
        var pem = System.Text.Encoding.ASCII.GetBytes(cert.ExportCertificatePem());
        var digest = SasPad.ChallengeTransform(FixedChallenge).DigestMd5;
        var sig = rsa.SignHash(digest, HashAlgorithmName.MD5, RSASignaturePadding.Pkcs1);

        var stub = new EtchSasStub(FixedChallenge, verifyMode: SasVerifyMode.Observe);
        stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, pem, msgId: 1));
        var replies = stub.OnEtchData(10, RequestWithData(EtchHashes.SasLogin, sig, msgId: 2));

        replies.Should().HaveCount(1);
        stub.AuthState.Should().Be(SasAuthState.Authenticated);
        stub.LastVerify.Should().NotBeNull();
        stub.LastVerify!.Verdict.Should().Be("VALID");
        stub.EvidenceSnapshot().RsaVerifyOk.Should().BeTrue();
        stub.EvidenceSnapshot().LoginSigLen.Should().Be(sig.Length);
    }

    [Fact]
    public void Observe_minimal_login_without_cert_logs_MISSING()
    {
        var stub = new EtchSasStub(FixedChallenge, verifyMode: SasVerifyMode.Observe);
        stub.OnEtchData(10, MinimalRequest(EtchHashes.SasCertificate, msgId: 1));
        stub.OnEtchData(10, MinimalRequest(EtchHashes.SasLogin, msgId: 2));
        stub.AuthState.Should().Be(SasAuthState.Authenticated);
        stub.LastVerify!.Verdict.Should().Be("MISSING_CERT_OR_SIG");
        stub.EvidenceSnapshot().RsaVerifyOk.Should().BeFalse();
    }

    [Fact]
    public void Strict_rejects_bad_signature()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa);
        var pem = System.Text.Encoding.ASCII.GetBytes(cert.ExportCertificatePem());
        var badSig = new byte[256];
        RandomNumberGenerator.Fill(badSig);

        var stub = new EtchSasStub(FixedChallenge, verifyMode: SasVerifyMode.Strict);
        stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, pem, msgId: 1));
        var replies = stub.OnEtchData(10, RequestWithData(EtchHashes.SasLogin, badSig, msgId: 2));

        replies.Should().BeEmpty();
        stub.AuthState.Should().Be(SasAuthState.LoginRejected);
        stub.LastVerify!.Verdict.Should().Be("INVALID");
        stub.LastEvent.Should().Be("sas_login_rejected");
    }

    [Fact]
    public void Strict_accepts_VALID_signature()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa);
        var pem = System.Text.Encoding.ASCII.GetBytes(cert.ExportCertificatePem());
        var digest = SasPad.ChallengeTransform(FixedChallenge).DigestMd5;
        var sig = rsa.SignHash(digest, HashAlgorithmName.MD5, RSASignaturePadding.Pkcs1);

        var stub = new EtchSasStub(FixedChallenge, verifyMode: SasVerifyMode.Strict);
        stub.OnEtchData(10, RequestWithData(EtchHashes.SasCertificate, pem, msgId: 1));
        var replies = stub.OnEtchData(10, RequestWithData(EtchHashes.SasLogin, sig, msgId: 2));

        replies.Should().HaveCount(1);
        EtchCodec.TryExtractTypeHash(replies[0]).Should().Be(EtchHashes.ResultSasLogin);
        stub.AuthState.Should().Be(SasAuthState.Authenticated);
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

    private static byte[] MinimalRequest(uint typeHash, long msgId) =>
        EtchCodec.EncodeTopStruct(
            typeHash,
            [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true))]);

    private static byte[] RequestWithData(uint typeHash, byte[] data, long msgId) =>
        EtchCodec.EncodeTopStruct(
            typeHash,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Data, EtchCodec.EncodeBytes(data)),
            ]);
}
