using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class SasVerifyTests
{
    private static readonly byte[] LabChallenge =
        Convert.FromHexString("fc20723f7b6760d4ea97d4b2f4ad71ee");

    [Fact]
    public void DigestInfo_MD5_prefix_matches_RFC8017()
    {
        Convert.ToHexString(SasVerify.DigestInfoMd5Prefix).ToLowerInvariant()
            .Should().Be("3020300c06082a864886f70d020505000410");
    }

    [Fact]
    public void VerifySession_VALID_for_self_signed_AppAuth_pipeline()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa, "CN=a4a_app_BMWTouchCommand_Connection_00.00.10");
        var pem = cert.ExportCertificatePem();
        var digest = SasPad.ChallengeTransform(LabChallenge).DigestMd5;
        var sig = rsa.SignHash(digest, HashAlgorithmName.MD5, RSASignaturePadding.Pkcs1);

        var result = SasVerify.VerifySession(
            System.Text.Encoding.ASCII.GetBytes(pem),
            LabChallenge,
            sig,
            SasPad.AppAuthPadU32);

        result.Verdict.Should().Be("VALID");
        result.RsaVerifyOk.Should().BeTrue();
        result.DigestMatch.Should().BeTrue();
        result.Pkcs1.Should().Be("PKCS1_v1_5_DigestInfo_MD5");
        result.Transform.DigestMd5Hex.Should().Be("06fae79665b94ec3ccf5fa3fabd0e85e");
        result.SignerSubject.Should().Contain("TouchCommand");
    }

    [Fact]
    public void VerifySession_INVALID_when_signature_tampered()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa, "CN=lab");
        var pem = cert.ExportCertificatePem();
        var digest = SasPad.ChallengeTransform(LabChallenge).DigestMd5;
        var sig = rsa.SignHash(digest, HashAlgorithmName.MD5, RSASignaturePadding.Pkcs1);
        sig[0] ^= 0xFF;

        var result = SasVerify.VerifySession(
            System.Text.Encoding.ASCII.GetBytes(pem),
            LabChallenge,
            sig);

        result.Verdict.Should().Be("INVALID");
        result.RsaVerifyOk.Should().BeFalse();
    }

    [Fact]
    public void VerifySession_INVALID_when_wrong_pad_u32()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa, "CN=lab");
        var pem = cert.ExportCertificatePem();
        // Sign with APP_AUTH digest, verify claiming X509-serial pad → mismatch.
        var digest = SasPad.ChallengeTransform(LabChallenge, SasPad.AppAuthPadU32).DigestMd5;
        var sig = rsa.SignHash(digest, HashAlgorithmName.MD5, RSASignaturePadding.Pkcs1);

        var result = SasVerify.VerifySession(
            System.Text.Encoding.ASCII.GetBytes(pem),
            LabChallenge,
            sig,
            padU32: 0x0AA9);

        result.Verdict.Should().Be("INVALID");
    }

    [Fact]
    public void VerifyDigestInfoMd5_roundtrip_on_RSA()
    {
        using var rsa = RSA.Create(2048);
        var digest = SasPad.ChallengeTransform(LabChallenge).DigestMd5;
        var sig = rsa.SignHash(digest, HashAlgorithmName.MD5, RSASignaturePadding.Pkcs1);
        SasVerify.VerifyDigestInfoMd5(rsa, digest, sig).Should().BeTrue();
    }

    [Fact]
    public void ExtractCertificates_finds_leaf_inside_outer_SEQUENCE_bag()
    {
        using var rsa = RSA.Create(2048);
        using var cert = CreateSelfSigned(rsa, "CN=bag-leaf");
        var leaf = cert.RawData;
        // Minimal outer SEQUENCE { leaf } — PKCS7-like embedding.
        var bag = new byte[4 + leaf.Length];
        bag[0] = 0x30;
        bag[1] = 0x82;
        BinaryPrimitives.WriteUInt16BigEndian(bag.AsSpan(2), (ushort)leaf.Length);
        leaf.CopyTo(bag.AsSpan(4));

        var found = SasVerify.ExtractCertificates(bag);
        found.Should().NotBeEmpty();
        found[0].Subject.Should().Contain("bag-leaf");
        foreach (var c in found)
        {
            c.Dispose();
        }
    }

    private static X509Certificate2 CreateSelfSigned(RSA rsa, string subject)
    {
        var req = new CertificateRequest(
            subject,
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        return req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }
}
