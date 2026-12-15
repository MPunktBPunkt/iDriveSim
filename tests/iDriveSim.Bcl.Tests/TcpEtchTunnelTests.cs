using System.Net;
using System.Net.Sockets;
using FluentAssertions;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;

namespace iDriveSim.Bcl.Tests;

public class TcpEtchTunnelTests
{
    private static byte[] MinimalRequest(uint typeHash, long msgId) =>
        EtchCodec.EncodeTopStruct(
            typeHash,
            [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true))]);

    [Fact]
    public async Task Tunnel_stream_returns_capabilities_after_cert_and_login()
    {
        var challenge = Enumerable.Range(0, 16).Select(i => (byte)i).ToArray();
        var stub = new EtchSasStub(challenge);

        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var port = ((IPEndPoint)server.LocalEndpoint).Port;
        using var acceptCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var serverTask = Task.Run(async () =>
        {
            var client = await server.AcceptTcpClientAsync(acceptCts.Token);
            using (client)
            {
                await TcpEtchTunnelConnection.RunAsync(
                    client,
                    phoneSrc: 10,
                    stub: stub,
                    cancellationToken: acceptCts.Token);
            }
        }, acceptCts.Token);

        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port);
        var stream = tcp.GetStream();

        await stream.WriteAsync(MinimalRequest(EtchHashes.SasCertificate, 1));
        await stream.WriteAsync(MinimalRequest(EtchHashes.SasLogin, 2));
        await stream.WriteAsync(MinimalRequest(EtchHashes.RhmiGetCapabilities, 3));
        await stream.FlushAsync();
        tcp.Client.Shutdown(SocketShutdown.Send);

        var buf = new byte[16_384];
        var total = 0;
        while (total < buf.Length)
        {
            var n = await stream.ReadAsync(buf.AsMemory(total));
            if (n <= 0)
            {
                break;
            }

            total += n;
        }

        total.Should().BeGreaterThan(100);
        await serverTask;
        stub.CapsSent.Should().Be(1);
        stub.LoginsSeen.Should().Be(1);
    }

    [Fact]
    public async Task Host_binds_configured_loopback_port()
    {
        Environment.SetEnvironmentVariable(TcpEtchTunnelOptions.PortsEnv, "47007");
        try
        {
            var host = new TcpEtchTunnelHost();
            await host.StartAsync();
            host.BoundPorts.Should().Contain(47007);
            await host.DisposeAsync();
        }
        finally
        {
            Environment.SetEnvironmentVariable(TcpEtchTunnelOptions.PortsEnv, null);
        }
    }
}