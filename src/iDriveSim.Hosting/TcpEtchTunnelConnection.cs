using System.Net.Sockets;
using iDriveSim.Bcl.Etch;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace iDriveSim.Hosting;

/// <summary>One TCP client: DEADBEEF Etch in/out, same stub path as BCL dest 4004.</summary>
public static class TcpEtchTunnelConnection
{
    public const string TransportLabel = "tcp-etch-tunnel";

    public static async Task<SessionDiagnostics> RunAsync(
        Stream stream,
        ushort phoneSrc,
        EtchSasStub? stub = null,
        ILogger? logger = null,
        CancellationToken cancellationToken = default,
        PhoneMenuProjection? projection = null,
        TunnelPhoneControl? control = null)
    {
        stub ??= TcpEtchTunnelOptions.CreateStub();
        logger ??= NullLogger.Instance;
        stub.OnEtchOpen(phoneSrc);

        var readBuf = new byte[8192];
        using var timer = stub.CreateCdsTimer();
        using var attached = control?.Attach(stub, phoneSrc);
        var link = attached;
        Task<int>? read = null;
        Task<bool>? tick = null;
        Task<bool>? cdsWake = null;
        Task<bool>? outbound = null;
        var reason = "ERROR";
        SessionDiagnostics diagnostics;
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                read ??= stream.ReadAsync(readBuf, cancellationToken).AsTask();
                tick ??= timer?.WaitForNextTickAsync(cancellationToken).AsTask();
                cdsWake ??= stub.Lab?.WakeReader.WaitToReadAsync(cancellationToken).AsTask();
                outbound ??= link?.Outbox.WaitToReadAsync(cancellationToken).AsTask();
                if (tick != null || outbound != null || cdsWake != null)
                    await Task.WhenAny(new Task?[] { read, tick, cdsWake, outbound }.OfType<Task>()).ConfigureAwait(false);
                if (read.IsCompleted || (tick == null && outbound == null))
                {
                    var n = await read.ConfigureAwait(false);
                    read = null;
                    if (n <= 0)
                    {
                        reason = "EOF";
                        break;
                    }
                    var start = System.Diagnostics.Stopwatch.GetTimestamp();
                    var replies = stub.OnEtchData(phoneSrc, readBuf.AsSpan(0, n));
                    foreach (var reply in replies)
                    {
                        var delay = stub.Timing.TunnelDelay(reply) - System.Diagnostics.Stopwatch.GetElapsedTime(start);
                        if (delay > TimeSpan.Zero) await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                        await stream.WriteAsync(reply, cancellationToken).ConfigureAwait(false);
                        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    }
                    Project(projection, stub);
                }
                if (outbound is { IsCompleted: true })
                {
                    var open = await outbound.ConfigureAwait(false);
                    outbound = null;
                    while (link!.Outbox.TryRead(out var body))
                    {
                        await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
                        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    }
                    if (open) Project(projection, stub);
                    else link = null;
                }
                if (tick is { IsCompletedSuccessfully: true } || cdsWake is { IsCompletedSuccessfully: true })
                {
                    if (tick is { IsCompletedSuccessfully: true }) tick = null;
                    if (cdsWake is { IsCompletedSuccessfully: true })
                    {
                        cdsWake = null;
                        if (stub.Lab != null)
                            while (stub.Lab.WakeReader.TryRead(out _)) { }
                    }
                    foreach (var (source, body) in stub.CdsTick())
                    {
                        if (source != phoneSrc) continue;
                        await stream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
                        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // expected on shutdown
        }
        catch (IOException ex)
        {
            reason = "IO_ERROR";
            if (!stub.FieldProfile) logger.LogDebug(ex, "TCP Etch tunnel client IO ended");
        }
        finally
        {
            diagnostics = stub.TunnelDiagnostics().End(cancellationToken.IsCancellationRequested ? "CANCELLED" : reason);
            stub.OnEtchClose(phoneSrc);
            projection?.Dispose();
            logger.LogInformation("TCP Etch tunnel session ended {Diagnostics} caps={Caps} logins={Logins} setData={SetData}",
                diagnostics, stub.CapsSent, stub.LoginsSeen, stub.RhmiSetDataSeen);
        }
        return diagnostics;
    }

    // Parallel tunnel ports may stay silent; an empty connection must not replace a live phone session.
    private static void Project(PhoneMenuProjection? projection, EtchSasStub stub)
    {
        if (stub.HandlesCreated > 0) projection?.OnProgress(stub);
    }

    public static Task<SessionDiagnostics> RunAsync(
        TcpClient client,
        ushort phoneSrc,
        EtchSasStub? stub = null,
        ILogger? logger = null,
        CancellationToken cancellationToken = default,
        PhoneMenuProjection? projection = null,
        TunnelPhoneControl? control = null)
    {
        client.NoDelay = true;
        return RunAsync(client.GetStream(), phoneSrc, stub, logger, cancellationToken, projection, control);
    }
}