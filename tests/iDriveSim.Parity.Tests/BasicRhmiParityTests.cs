using System.Security.Cryptography;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

/// <summary>
/// iDrive Basic 0.2.x RHMI chain against the default lab sim profile (tunnel path B).
/// F20 divergence: Basic DESCRIPTION is not in the SAS digest whitelist — only iDriveLab LAB_MINIMAL is.
/// </summary>
public class BasicRhmiParityTests
{
    private static byte[] LoadDescription() =>
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,
            "fixtures/rhmi/apps/basic-minimal/description.xml"));

    private static HuProfile LabNoAuth() => HuProfile.Resolve() with { RequireLogin = false };

    private static byte[] Call(uint method, long msgId, params (uint, byte[])[] args) =>
        EncodeTopStruct(method, args.Prepend((MessageId, EncodeIntValue(msgId, forceI64: true))).ToArray());

    private static byte[] EncodeBytes(byte[] data)
    {
        var buf = new List<byte> { TcBytes };
        buf.AddRange(EncodeIntValue(data.Length));
        buf.AddRange(data);
        return buf.ToArray();
    }

    private static byte[] DescriptionCheck(int handle, byte[] md5, int size, long msgId) =>
        Call(RhmiCheckResource, msgId,
            (Handle, EncodeIntValue(handle)),
            (Hash, EncodeBytes(md5)),
            (EtchSdbm.Hash("size"), EncodeIntValue(size)),
            (EtchSdbm.Hash("type"), EncodeEnum(RhmiResourceType, ResourceDescription)));

    private static byte[] DescriptionSet(int handle, byte[] xml, long msgId) =>
        Call(RhmiSetResource, msgId,
            (Handle, EncodeIntValue(handle)),
            (Data, EncodeBytes(xml)),
            (EtchSdbm.Hash("type"), EncodeEnum(RhmiResourceType, ResourceDescription)));

    private static int CreateBasicRhmiHandle(EtchSasStub stub, ref long msgId)
    {
        var create = Assert.Single(stub.OnEtchData(10, Call(RhmiCreate, msgId++,
            (EtchSdbm.Hash("metaData"), EncodeCustomStruct(EtchSdbm.BmwRemoting("RHMIMetaData"),
                [(FieldId, EncodeString(RhmiPartnerDigests.BasicRhmiAppId))])))));
        var handle = TryExtractIntFieldPublic(create, Result);
        Assert.True(handle is > 0);
        return (int)handle!.Value;
    }

    [Fact]
    public void Lab_profile_basic_minimal_miss_upload_initialize_and_second_check_hits_cache()
    {
        var xml = LoadDescription();
        var md5 = MD5.HashData(xml);
        Assert.Equal(RhmiPartnerDigests.BasicMinimalDescriptionMd5,
            Convert.ToHexString(md5).ToLowerInvariant());

        var stub = StubFactory.Create(LabNoAuth());
        long msgId = 1;
        byte[] Reply(byte[] req) => Assert.Single(stub.OnEtchData(10, req));

        var handle = CreateBasicRhmiHandle(stub, ref msgId);

        var miss = Reply(DescriptionCheck(handle, md5, xml.Length, msgId++));
        Assert.Equal(ResultRhmiCheckResource, TryExtractTypeHash(miss));
        Assert.False(TryExtractBoolField(miss, Result));
        Assert.Null(TryExtractIntFieldPublic(miss, Result));

        var set = Reply(DescriptionSet(handle, xml, msgId++));
        Assert.Equal(ResultRhmiSetResource, TryExtractTypeHash(set));
        Assert.Null(TryExtractStringField(set, DetailMessage));
        Assert.Equal("rhmi_set_resource_ok layout", stub.LastEvent);

        var hit = Reply(DescriptionCheck(handle, md5, xml.Length, msgId++));
        Assert.True(TryExtractBoolField(hit, Result));

        var init = Reply(Call(RhmiInitialize, msgId++, (Handle, EncodeIntValue(handle))));
        Assert.Equal(ResultRhmiInitialize, TryExtractTypeHash(init));
        Assert.Null(TryExtractStringField(init, DetailMessage));
    }

    [Fact]
    public void F20_field_rejects_basic_minimal_check_miss_upload_and_initialize_error_204()
    {
        var xml = LoadDescription();
        var basicMd5 = MD5.HashData(xml);
        var labMd5 = Convert.FromHexString(RhmiPartnerDigests.LabMinimalDescriptionMd5);

        var stub = StubFactory.Create(HuProfile.Field with
        {
            RequireLogin = false,
            CertPolicy = F20SasCertPolicyOptions.Policy.Off,
        });
        long msgId = 1;
        byte[] Reply(byte[] req) => Assert.Single(stub.OnEtchData(10, req));
        var handle = CreateBasicRhmiHandle(stub, ref msgId);

        // FIELD FACT (iDriveLab 0.4.10 LAB_MINIMAL): miss on check — not pre-seeded like Music B3.
        Assert.False(TryExtractBoolField(
            Reply(DescriptionCheck(handle, labMd5, 930, msgId++)), Result));
        Assert.False(TryExtractBoolField(
            Reply(DescriptionCheck(handle, basicMd5, xml.Length, msgId++)), Result));

        var rejected = Reply(DescriptionSet(handle, xml, msgId++));
        Assert.Equal("setResource failed.", TryExtractStringField(rejected, DetailMessage));
        Assert.Equal(204, TryExtractIntFieldPublic(
            Reply(Call(RhmiInitialize, msgId++, (Handle, EncodeIntValue(handle)))), ErrorCode));
    }
}