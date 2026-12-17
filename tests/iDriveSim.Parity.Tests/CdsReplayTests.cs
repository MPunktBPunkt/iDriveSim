using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

[Collection("profile environment")]
public class CdsReplayTests
{
    private const string Speed = "driving.speedActual";
    private const string Temperature = "sensors.temperatureExterior";
    private sealed class Clock : TimeProvider
    {
        public long Us { get; set; }
        public override long TimestampFrequency => 1_000_000;
        public override long GetTimestamp() => Us;
    }

    private static byte[] Request(string property, bool subscribe = true) =>
        EncodeTopStruct(subscribe ? CdsAddPropertyChangedEventHandler : CdsGetPropertyAsync,
            [(Handle, EncodeIntValue(6)), (PropertyName, EncodeString(property))]);
    private static EtchSasStub Player(Clock clock, string session = "075256") =>
        new(fieldProfile: true, requireAuthenticatedEtch: false, replaySession: session, replayClock: clock);

    [Fact]
    public void Measured_timeline()
    {
        var clock = new Clock();
        var stub = Player(clock);
        Assert.Equal(2, stub.OnEtchData(10, Request(Speed, false)).Count);
        Assert.Empty(stub.CdsTick());
        Assert.Single(stub.OnEtchData(10, Request(Speed)));
        Assert.Single(stub.OnEtchData(10, Request(Speed)));
        Assert.Single(stub.OnEtchData(11, Request(Temperature)));
        var first = Assert.Single(stub.CdsTick());
        Assert.Equal(10, first.Source);
        Assert.Equal("42", TryExtractStringField(first.Body, Ident));
        Assert.Equal("""{"speedActual":0}""", TryExtractStringField(first.Body, PropertyValue));
        clock.Us = 40194;
        Assert.Empty(stub.CdsTick());
        clock.Us++;
        var tied = stub.CdsTick().ToArray();
        Assert.Equal(new ushort[] { 11, 10, 11, 11 }, tied.Select(frame => frame.Source));
        clock.Us = 52_466_356;
        Assert.Equal(2, stub.CdsTick().Count());
        var read = stub.OnEtchData(10, Request(Speed, false));
        Assert.Equal("""{"speedActual":1}""", TryExtractStringField(read.Last(), PropertyValue));
        clock.Us = 210_000_000;
        Assert.Equal(237 - 7, stub.CdsTick().Count());
        clock.Us *= 2;
        Assert.Empty(stub.CdsTick());
        stub.OnEtchClose(10);
        stub.OnEtchClose(11);
        stub.OnEtchData(10, Request(Speed));
        Assert.Single(stub.CdsTick());
    }

    [Fact]
    public void Late_subscriber_receives_no_history_or_unmeasured_future()
    {
        var clock = new Clock();
        var stub = Player(clock, "080626");
        stub.OnEtchData(10, Request("driving.gear"));
        Assert.Single(stub.OnEtchData(10, Request(Speed, false))); // only VOID until first sample
        clock.Us = 480_000;
        stub.OnEtchData(11, Request(Speed));
        stub.OnEtchClose(10);
        Assert.Empty(stub.CdsTick());
        clock.Us = 500_000;
        Assert.Equal(11, Assert.Single(stub.CdsTick()).Source);
        clock.Us = 300_000_000;
        Assert.Empty(stub.CdsTick());
        stub.OnEtchData(11, EncodeTopStruct(SasLogout, []));
        stub.OnEtchData(11, Request("driving.acceleration"));
        Assert.Equal(2, stub.CdsTick().Count());
    }

    [Fact]
    public void Bcl_emits_only_due_samples_on_the_subscribing_channel()
    {
        var clock = new Clock();
        var hu = new BclSessionHandler(etchStub: Player(clock), sendDataAck: false);
        hu.Ingest(new BclEncoder().Encode(BclCommand.Data, 14, BclDestinations.Etch, Request(Speed)));
        Assert.Single(hu.DrainOutbound());
        hu.QueueCdsTick();
        var frame = Assert.Single(new BclDecoder(BclConstants.MaxPayloadField).Feed(Assert.Single(hu.DrainOutbound())));
        Assert.Equal(14, frame.Src);
        Assert.Equal(CdsOnPropertyChangedEvent, TryExtractTypeHash(frame.Payload));
        clock.Us = 209_971_925;
        hu.QueueCdsTick();
        Assert.Equal(231, hu.DrainOutbound().Count);
    }

    [Fact]
    public void Replay_is_explicit_and_incompatible_with_synthetic_push()
    {
        const string push = "IDRIVESIM_CDS_PUSH_MS";
        var env = new[] { HuProfile.Env, HuProfile.ReplayEnv, push }
            .ToDictionary(key => key, Environment.GetEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(HuProfile.Env, "lab");
            Environment.SetEnvironmentVariable(HuProfile.ReplayEnv, "075256");
            Environment.SetEnvironmentVariable(push, null);
            Assert.Throws<ArgumentException>(() => HuProfile.Resolve());
            Environment.SetEnvironmentVariable(HuProfile.Env, "f20-field");
            using var timer = TcpEtchTunnelOptions.CreateStub().CreateCdsTimer();
            Assert.NotNull(timer);
            Environment.SetEnvironmentVariable(push, "50");
            Assert.Throws<ArgumentException>(() => HuProfile.Resolve());
            Environment.SetEnvironmentVariable(HuProfile.ReplayEnv, "other");
            Assert.Throws<ArgumentException>(() => HuProfile.Resolve());
        }
        finally
        {
            foreach (var pair in env) Environment.SetEnvironmentVariable(pair.Key, pair.Value);
        }
    }
}
