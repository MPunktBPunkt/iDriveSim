using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

[CollectionDefinition("profile environment", DisableParallelization = true)]
public class ProfileEnvironmentCollection { }

[Collection("profile environment")]
public class FieldProfileTests
{
    private static EtchSasStub Field() => new(fieldProfile: true, requireAuthenticatedEtch: false);
    private static byte[] Call(uint method, params (uint, byte[])[] args) =>
        EncodeTopStruct(method, args.Prepend((MessageId, EncodeIntValue(1, forceI64: true))));

    [Fact]
    public void Transport_paths_resolve_the_same_field_configuration_but_preserve_lab_defaults()
    {
        var previous = Environment.GetEnvironmentVariable(HuProfile.Env);
        try
        {
            Environment.SetEnvironmentVariable(HuProfile.Env, null);
            var runner = new BclSessionRunnerOptions { CapabilitiesSource = RhmiCapabilitiesSource.LabStub };
            Assert.False(TcpEtchTunnelOptions.CreateStub().FieldProfile);
            Assert.Equal(RhmiCapabilitiesSource.LabStub, HuProfile.Resolve(runner).Caps);
            Environment.SetEnvironmentVariable(HuProfile.Env, "f20-field");
            var tcp = TcpEtchTunnelOptions.CreateStub();
            var bcl = StubFactory.Create(HuProfile.Resolve(runner));
            Assert.True(tcp.FieldProfile && bcl.FieldProfile);
            Assert.Equal(tcp.VerifyMode, bcl.VerifyMode);
            Assert.Equal(tcp.CapabilitiesSource, bcl.CapabilitiesSource);
            Assert.Equal(tcp.F20SasCertPolicy, bcl.F20SasCertPolicy);
            Assert.Equal(tcp.Timing, bcl.Timing);
            Assert.Equal(tcp.CdsValues.Count, bcl.CdsValues.Count);
            Environment.SetEnvironmentVariable(HuProfile.Env, "typo");
            Assert.Throws<ArgumentException>(() => HuProfile.Resolve());
        }
        finally
        {
            Environment.SetEnvironmentVariable(HuProfile.Env, previous);
        }
    }

    [Fact]
    public void Sequence_overrides_are_per_connection_and_do_not_change_defaults()
    {
        var profile = HuProfile.Field with
        {
            RequireLogin = false,
            Starts = new FieldSequenceStarts(3, 25, 9, 50_000_000_000)
        };
        var stub = StubFactory.Create(profile);
        byte[] Create(uint method) => Assert.Single(stub.OnEtchData(10, Call(method)));
        var first = Create(AmCreate);
        Assert.Equal(3, TryExtractIntFieldPublic(first, Result));
        Assert.Equal(50_000_000_000, TryExtractMessageId(first));
        var second = Create(RhmiCreate);
        Assert.Equal(25, TryExtractIntFieldPublic(second, Result));
        Assert.Equal(50_000_000_001, TryExtractMessageId(second));
        Assert.Equal(9, TryExtractIntFieldPublic(Create(CdsCreate), Result));
        Assert.Equal(10, TryExtractIntFieldPublic(Create(CdsCreate), Result));
        Assert.Equal(6, TryExtractIntFieldPublic(Assert.Single(Field().OnEtchData(10, Call(CdsCreate))), Result));
        Assert.Throws<ArgumentOutOfRangeException>(() => StubFactory.Create(profile with { Starts = new(Cds: 0) }));
    }

    [Fact]
    public void Profile_instances_have_separate_state_and_never_merge_lab_snapshots()
    {
        var a = StubFactory.Create(HuProfile.Field);
        var b = StubFactory.Create(HuProfile.Field);
        Assert.True(a.RequireAuthenticatedEtch);
        Assert.Equal(264, a.CdsValues.Count);
        Assert.Equal("""{"error":400}""", a.CdsValues["api.carcloud"]);
        Assert.Equal("""{"error":401}""", a.CdsValues["comfort.bodyTraining"]);
        a.CdsValues.Clear();
        Assert.Equal(264, b.CdsValues.Count);
        Assert.Equal("BMW ID6L", b.ActiveCapabilities["hmi.type"]);
        Assert.Equal(176, b.ActiveCapabilities.Count);
        Assert.Equal("800", b.ActiveCapabilities["hmi.display-width"]);
        Assert.Equal("480", b.ActiveCapabilities["hmi.display-height"]);
        Assert.Equal("F20", b.ActiveCapabilities["vehicle.type"]);
    }

    [Fact]
    public void B3_hit_but_unknown_upload_never_populates_cache_or_initializes_failed_handle()
    {
        var stub = Field();
        byte[] Reply(uint method, params (uint, byte[])[] args) =>
            Assert.Single(stub.OnEtchData(10, Call(method, args)));
        var known = Convert.FromHexString(MusicRhmiSpine.DescriptionMd5Hex);
        Assert.True(TryExtractBoolField(Reply(RhmiCheckResource, (EtchHashes.Hash, EncodeBytes(known))), Result));
        byte[] xml = "<test/>"u8.ToArray();
        var unknown = System.Security.Cryptography.MD5.HashData(xml);
        var rejected = Reply(RhmiSetResource, (Handle, EncodeIntValue(21)), (Data, EncodeBytes(xml)));
        Assert.Equal("setResource failed.", TryExtractStringField(rejected, DetailMessage));
        Assert.False(TryExtractBoolField(Reply(RhmiCheckResource, (EtchHashes.Hash, EncodeBytes(unknown))), Result));
        var failed = Reply(RhmiInitialize, (Handle, EncodeIntValue(21)));
        Assert.Equal(204, TryExtractIntFieldPublic(failed, ErrorCode));
        var other = Reply(RhmiInitialize, (Handle, EncodeIntValue(22)));
        Assert.Null(TryExtractIntFieldPublic(other, ErrorCode));
        Assert.True(TryExtractMessageId(failed) > int.MaxValue);
        Assert.Equal(TryExtractMessageId(failed) + 1, TryExtractMessageId(other));
    }

    [Fact]
    public void Duplicate_applies_to_same_app_and_connection_only()
    {
        var stub = Field();
        byte[] Create(string id) => Assert.Single(stub.OnEtchData(10, Call(RhmiCreate,
            (EtchSdbm.Hash("metaData"), EncodeCustomStruct(EtchSdbm.BmwRemoting("RHMIMetaData"),
                [(FieldId, EncodeString(id))])))));
        Assert.Equal(21, TryExtractIntFieldPublic(Create("test.one"), Result));
        Assert.Equal(22, TryExtractIntFieldPublic(Create("test.two"), Result));
        Assert.Equal("RHMI application was already connected.", TryExtractStringField(Create("test.one"), DetailMessage));
        stub.OnEtchClose(10);
        Assert.Null(TryExtractStringField(Create("test.one"), DetailMessage));
    }

    [Fact]
    public void Bcl_segments_outbound_etch_only_and_preserves_pair_and_bytes()
    {
        var stub = Field();
        var hu = new BclSessionHandler(etchStub: stub, sendDataAck: false);
        var encoder = new BclEncoder();
        var decoder = new BclDecoder(BclConstants.MaxPayloadField);
        List<BclFrame> Send(byte[] body)
        {
            hu.Ingest(encoder.Encode(BclCommand.Data, 12, BclDestinations.Etch, body));
            return hu.DrainOutbound().SelectMany(bytes => decoder.Feed(bytes)).ToList();
        }
        var caps = Assert.Single(Send(Call(RhmiGetCapabilities)));
        Assert.Equal(5306, caps.Payload.Length);
        const string key = "engine.RPMSpeed";
        stub.CdsValues[key] = new string('x', 12000);
        var frames = Send(Call(CdsGetPropertyAsync, (PropertyName, EncodeString(key))));
        Assert.Equal(4, frames.Count); // void + 3 fragments
        var assembler = new EtchChannelReassembler();
        List<byte[]> messages = [];
        foreach (var frame in frames)
        {
            Assert.Equal(12, frame.Src);
            Assert.Equal(4004, frame.Dest);
            Assert.InRange(frame.Payload.Length, 1, 5306);
            messages.AddRange(assembler.Feed(frame.Payload));
        }
        Assert.Equal(2, messages.Count);
        Assert.Equal(stub.CdsValues[key], TryExtractStringField(messages[1], PropertyValue));
    }
}
