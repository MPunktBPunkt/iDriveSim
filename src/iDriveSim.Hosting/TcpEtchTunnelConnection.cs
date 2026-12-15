using System.Net.Sockets;
using iDriveSim.Bcl.Etch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace iDriveSim.Hosting;

/// <summary>One TCP client: DEADBEEF Etch in/out, same stub path as BCL dest 4004.</summary>
public static class TcpEtchTunnelConnection
{
    public const string TransportLabel = "tcp-etch-tunnel";

    public static async Task RunAsync(
        Stream stream,
        ushort phoneSrc,
        EtchSasStub? stub = null,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        stub ??= TcpEtchTunnelOptions.CreateStub();
        logger ??= NullLogger.Instance;
        stub.OnEtchOpen(phoneSrc);

        var readBuf = new byte[8192];
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var n = await stream.ReadAsync(readBuf, cancellationToken).ConfigureAwait(false);
                if (n <= 0)
                {
                    break;
                }

                var replies = stub.OnEtchData(phoneSrc, readBuf.AsSpan(0, n));
                foreach (var reply in replies)
                {
                    await stream.WriteAsync(reply, cancellationToken).ConfigureAwait(false);
                    await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // expected on shutdown
        }
        catch (IOException ex)
        {
            logger.LogDebug(ex, "TCP Etch tunnel client IO ended");
        }

        logger.LogInformation(
            "TCP Etch tunnel session ended caps={Caps} logins={Logins} setData={SetData}",
            stub.CapsSent,
            stub.LoginsSeen,
            stub.RhmiSetDataSeen);
    }

    public static Task RunAsync(
        TcpClient client,
        ushort phoneSrc,
        EtchSasStub? stub = null,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        client.NoDelay = true;
        return RunAsync(client.GetStream(), phoneSrc, stub, logger, cancellationToken);
    }
}