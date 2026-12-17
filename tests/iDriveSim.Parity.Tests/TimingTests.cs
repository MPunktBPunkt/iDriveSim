using System.Threading.Channels;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

public class TimingTests
{
    private static byte[] Request(uint method, string property = "vehicle.language") => EncodeTopStruct(method, [
        (Handle, EncodeIntValue(6)), (PropertyName, EncodeString(property))]);

    [Fact]
    public void Delays_are_opt_in_and_only_apply_to_observed_methods()
    {
        var packet = EtchSasStub.BuildVoidResult(ResultAmRegisterApp, 1, 2);
        Assert.Equal(TimeSpan.Zero, new LatencyModel().TunnelDelay(packet));
        Assert.Equal(TimeSpan.Zero, new LatencyModel().EchoDelay);
        var model = new LatencyModel(Tunnel: true, Watchdog: true);
        Assert.Equal(113.368, model.TunnelDelay(packet).TotalMilliseconds, 3);
        Assert.Equal(159.5, model.EchoDelay.TotalMilliseconds);
        Assert.Equal(TimeSpan.Zero, model.TunnelDelay(Request(CdsGetPropertyAsync)));
    }

    [Fact]
    public void Tick_is_per_subscription_not_per_read_and_stops_on_close()
    {
        var stub = new EtchSasStub(fieldProfile: true, timing: new(CdsPushMs: 1000),
            requireAuthenticatedEtch: false);
        stub.OnEtchData(10, Request(CdsGetPropertyAsync));
        Assert.Empty(stub.CdsTick());
        stub.OnEtchData(11, Request(CdsAddPropertyChangedEventHandler));
        stub.OnEtchData(11, Request(CdsAddPropertyChangedEventHandler));
        var tick = Assert.Single(stub.CdsTick());
        Assert.Equal(11, tick.Source);
        Assert.Equal("83", TryExtractStringField(tick.Body, Ident));
        stub.OnEtchClose(11);
        Assert.Empty(stub.CdsTick());
    }

    [Theory]
    [InlineData(null, "vehicle.language")]
    [InlineData("075256", "driving.speedActual")]
    public async Task Tunnel_can_push_while_the_single_reader_is_idle(string? replay, string property)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var stream = new ProbeStream(property);
        var stub = new EtchSasStub(fieldProfile: true, timing: new(CdsPushMs: replay == null ? 20 : 0),
            requireAuthenticatedEtch: false, replaySession: replay);
        var run = TcpEtchTunnelConnection.RunAsync(stream, 10, stub, cancellationToken: timeout.Token);
        try
        {
            foreach (var method in new[] { ResultCdsAddPropertyChangedEventHandler,
                         CdsOnPropertyChangedEvent, CdsOnPropertyChangedEvent })
                Assert.Equal(method, TryExtractTypeHash(await stream.Written.Reader.ReadAsync(timeout.Token)));
        }
        finally
        {
            await timeout.CancelAsync();
            await run;
        }
        Assert.Empty(stub.CdsTick());
    }

    private sealed class ProbeStream(string property) : MemoryStream
    {
        public Channel<byte[]> Written { get; } = Channel.CreateUnbounded<byte[]>();
        private int _reads;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            if (++_reads == 1)
            {
                var bytes = Request(CdsAddPropertyChangedEventHandler, property);
                bytes.CopyTo(buffer);
                return bytes.Length;
            }
            Assert.Equal(2, _reads);
            await Task.Delay(Timeout.Infinite, token);
            return 0;
        }

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default) =>
            Written.Writer.WriteAsync(buffer.ToArray(), token);
    }
}
