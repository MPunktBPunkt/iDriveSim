using System.Diagnostics;
using System.Text;

namespace iDriveSim.Transport.BlueZ;

internal static class SshProcess
{
    public static async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(
        string sshTarget,
        string remoteCommand,
        CancellationToken cancellationToken,
        int timeoutMs = 30_000)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "ssh",
            ArgumentList =
            {
                "-o", "BatchMode=yes",
                "-o", "ConnectTimeout=5",
                "-o", "StrictHostKeyChecking=accept-new",
                sshTarget,
                remoteCommand
            },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("failed to start ssh");
        var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
        var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeoutMs);
        try
        {
            await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            try { proc.Kill(entireProcessTree: true); } catch { /* ignore */ }
            throw new TimeoutException($"ssh to {sshTarget} timed out after {timeoutMs}ms");
        }

        return (proc.ExitCode, await stdoutTask.ConfigureAwait(false), await stderrTask.ConfigureAwait(false));
    }

    public static Process StartLocalForward(string sshTarget, int localPort, int remotePort)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "ssh",
            ArgumentList =
            {
                "-N",
                "-o", "BatchMode=yes",
                "-o", "ExitOnForwardFailure=yes",
                "-o", "ConnectTimeout=5",
                "-o", "ServerAliveInterval=15",
                "-L", $"127.0.0.1:{localPort}:127.0.0.1:{remotePort}",
                sshTarget
            },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        return Process.Start(psi) ?? throw new InvalidOperationException("failed to start ssh forward");
    }

    public static async Task ScpAsync(string sshTarget, string localPath, string remotePath, CancellationToken ct)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "scp",
            ArgumentList =
            {
                "-o", "BatchMode=yes",
                "-o", "ConnectTimeout=5",
                localPath,
                $"{sshTarget}:{remotePath}"
            },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("failed to start scp");
        var err = await proc.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
        await proc.WaitForExitAsync(ct).ConfigureAwait(false);
        if (proc.ExitCode != 0)
        {
            throw new InvalidOperationException($"scp failed ({proc.ExitCode}): {err}");
        }
    }
}
