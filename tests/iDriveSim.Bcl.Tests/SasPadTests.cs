using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

/// <summary>
/// Wire FACT vectors from bt-analyzer SAS_PAD_RSA_VERIFY_LAB_20261120 (MyBMW lab).
/// </summary>
public class SasPadTests
{
    private static readonly byte[] LabChallenge =
        Convert.FromHexString("fc20723f7b6760d4ea97d4b2f4ad71ee");

    [Fact]
    public void AppAuth_pad_u32_is_0x02000000()
    {
        SasPad.AppAuthPadU32.Should().Be(0x0200_0000u);
    }

    [Fact]
    public void Pad16_from_AppAuth_matches_lab_FACT()
    {
        var pad = SasPad.Pad16FromU32(SasPad.AppAuthPadU32);
        Convert.ToHexString(pad).ToLowerInvariant()
            .Should().Be("f2dd0dedb2c260419ece4a9e03b2e828");
        pad.Should().Equal(SasPad.AppAuthPad16);
    }

    [Fact]
    public void Challenge_transform_matches_lab_MyBMW_digest()
    {
        var t = SasPad.ChallengeTransform(LabChallenge, SasPad.AppAuthPadU32);
        t.Pad16Hex.Should().Be("f2dd0dedb2c260419ece4a9e03b2e828");
        t.DigestMd5Hex.Should().Be("06fae79665b94ec3ccf5fa3fabd0e85e");
    }

    [Fact]
    public void X509_serial_0x0AA9_pad_is_rejected_by_lab_contrast()
    {
        // Contrasting wrong pad input (X509 serial) — digest must NOT match wire FACT.
        var wrong = SasPad.ChallengeTransform(LabChallenge, 0x0AA9);
        wrong.DigestMd5Hex.Should().NotBe("06fae79665b94ec3ccf5fa3fabd0e85e");
        wrong.DigestMd5Hex.Should().StartWith("cfcdd722");
    }

    [Fact]
    public void Challenge_length_must_be_16()
    {
        var act = () => SasPad.ChallengeTransform(new byte[15]);
        act.Should().Throw<ArgumentException>();
    }
}
