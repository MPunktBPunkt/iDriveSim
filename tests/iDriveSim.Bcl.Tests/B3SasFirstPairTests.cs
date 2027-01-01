using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

/// <summary>
/// First B3 Gate B SAS pair: phone <c>P@0xa2</c> cert → HU <c>H@0x6c</c> challenge (FIELD_B3_GATEB_20261121T112446Z).
/// </summary>
public sealed class B3SasFirstPairTests
{
    private static string FixturePath(string name) =>
        Path.Combine(AppContext.BaseDirectory, "fixtures", "b3_gateb_20261121", "sas", name);

    private static byte[] LoadWrapped(string hexFile)
    {
        var hex = File.ReadAllText(FixturePath(hexFile)).Trim();
        return Convert.FromHexString(hex);
    }

    [Fact]
    public void Golden_challenge_bytes_match_field_H_at_0x6c()
    {
        var golden = LoadWrapped("first_result_sas_certificate_hu.etch.hex");
        EtchCodec.TryUnwrap(golden, out var body).Should().BeTrue();
        var challengeBytes = EtchCodec.TryExtractBytesField(body, EtchHashes.Result);
        challengeBytes.Should().NotBeNull().And.HaveCount(16);
        Convert.ToHexString(challengeBytes!).ToLowerInvariant().Should()
            .Be(File.ReadAllText(FixturePath("first_challenge.hex")).Trim().ToLowerInvariant());
    }

    [Fact]
    public void Stub_with_B3_challenge_replays_field_result_wire_exact()
    {
        if (!File.Exists(FixturePath("first_sas_certificate_phone.etch.hex")))
        {
            return; // Certificate fixture kept outside public repos; skip when absent.
        }

        var certWrapped = LoadWrapped("first_sas_certificate_phone.etch.hex");
        var goldenWrapped = LoadWrapped("first_result_sas_certificate_hu.etch.hex");

        var challenge = SasChallengeOptions.ParseHex(File.ReadAllText(FixturePath("first_challenge.hex")).Trim());
        var certMsgId = EtchCodec.TryExtractIntFieldPublic(goldenWrapped, EtchHashes.InReplyTo) ?? 0;
        var replyMsgId = EtchCodec.TryExtractIntFieldPublic(goldenWrapped, EtchHashes.MessageId) ?? 0;
        certMsgId.Should().BeGreaterThan(0);
        replyMsgId.Should().BeGreaterThan(0);

        var stub = new EtchSasStub(challenge);
        var replies = stub.OnEtchData(10, certWrapped).ToArray();
        replies.Should().HaveCount(1);
        EtchCodec.TryExtractTypeHash(replies[0]).Should().Be(EtchHashes.ResultSasCertificate);

        var fromStub = EtchCodec.TryExtractBytesField(
            EtchCodec.TryUnwrap(replies[0], out var replyBody) ? replyBody : [], EtchHashes.Result);
        fromStub.Should().Equal(challenge);

        EtchSasStub.BuildSasChallengePayload(challenge, certMsgId, replyMsgId).Should().Equal(goldenWrapped);
    }

    [Fact]
    public void Env_fixed_challenge_is_used_when_stub_has_no_explicit_bytes()
    {
        var hex = File.ReadAllText(FixturePath("first_challenge.hex")).Trim();
        var previous = Environment.GetEnvironmentVariable(SasChallengeOptions.Env);
        try
        {
            Environment.SetEnvironmentVariable(SasChallengeOptions.Env, hex);
            var stub = new EtchSasStub();
            stub.ChallengeHex.Should().Be(hex.ToLowerInvariant());
        }
        finally
        {
            Environment.SetEnvironmentVariable(SasChallengeOptions.Env, previous);
        }
    }
}