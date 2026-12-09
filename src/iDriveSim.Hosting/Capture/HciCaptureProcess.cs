using System.Diagnostics;
using System.Text.RegularExpressions;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.Hosting.Capture;

internal interface IHciCaptureSource : IAsyncDisposable
{
    Stream Output { get; }
    Stream Control { get; }
}

internal static class CapturePipe
{
    // Redirected anonymous pipes can be backed by synchronous OS handles. A
    // pending read need not observe cancellation until AFTER the child exits.
    // Race the deadline explicitly; the caller then disposes/kills the source.
    internal static ValueTask ReadAsync(Stream pipe, Memory<byte> data, CancellationToken token)
    {
        var read = pipe.ReadExactlyAsync(data, token);
        return read.IsCompletedSuccessfully ? read : new ValueTask(read.AsTask().WaitAsync(token));
    }
}

internal sealed class HciCaptureProcess : IHciCaptureSource
{
    private readonly Process process;
    private readonly Task stderr;
    public Stream Output { get; }
    public Stream Control { get; }

    internal static HciCaptureProcess Start(BlueZHostOptions options, string address) =>
        new(Process.Start(Command(options.SshTarget, address, OperatingSystem.IsLinux()))
            ?? throw new IOException("Monitorprozess nicht gestartet."));

    internal static ProcessStartInfo Command(string target, string address, bool linux)
    {
        var local = string.Equals(target, "local", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(target, "local://", StringComparison.OrdinalIgnoreCase);
        var psi = new ProcessStartInfo(local ? "python3" : "ssh")
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true
        };
        if (local)
        {
            if (!linux) throw new PlatformNotSupportedException("Lokales Ziel erfordert Linux.");
            foreach (var arg in new[] { "-I", "-B", "-u", "-c", BlueZMonitorProgram.Source, address })
                psi.ArgumentList.Add(arg);
        }
        else
        {
            // Host aliases, user@host, IPv4/IPv6. Never an arbitrary ssh option,
            // shell fragment, URL or unquoted dynamic part of the remote command.
            if (string.IsNullOrEmpty(target) || target.Length > 255 ||
                !Regex.IsMatch(target, @"\A(?:[a-zA-Z0-9_][a-zA-Z0-9_.-]*@)?(?:[a-zA-Z0-9_][a-zA-Z0-9_.:-]*|\[[a-fA-F0-9:]+\]|::[a-fA-F0-9:]*)\z"))
                throw new ArgumentException("Ungültiges SSH-Ziel.");
            foreach (var arg in new[] {
                "-T", "-a", "-x", "-o", "BatchMode=yes", "-o", "ConnectTimeout=5",
                "-o", "StrictHostKeyChecking=yes", "-o", "UpdateHostKeys=no",
                "-o", "ClearAllForwardings=yes", "-o", "ControlPath=none",
                "-o", "ServerAliveInterval=3", "-o", "ServerAliveCountMax=2", "--", target })
                psi.ArgumentList.Add(arg);
            static string Quote(string s) => "'" + s.Replace("'", "'\\''") + "'";
            psi.ArgumentList.Add($"exec python3 -I -B -u -c {Quote(BlueZMonitorProgram.Source)} {Quote(address)}");
        }
        return psi;
    }

    internal HciCaptureProcess(Process process)
    {
        this.process = process;
        Output = process.StandardOutput.BaseStream;
        Control = process.StandardInput.BaseStream;
        stderr = DrainErrorsAsync();
    }

    private async Task DrainErrorsAsync()
    {
        var buffer = new byte[2048];
        var total = 0;
        try
        {
            int n;
            while ((n = await process.StandardError.BaseStream.ReadAsync(buffer).ConfigureAwait(false)) != 0)
                if ((total += n) > 32768) { Kill(); break; }
        }
        catch (IOException) { }
        catch (ObjectDisposedException) { }
    }

    private void Kill()
    {
        try { process.Kill(entireProcessTree: true); }
        catch (InvalidOperationException) { } // Already exited
        catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            Control.Close(); // Also terminates the remote helper on SSH stdin EOF.
            try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromMilliseconds(350)).ConfigureAwait(false); }
            catch (TimeoutException)
            {
                Kill();
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            await stderr.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        }
        finally
        {
            process.Dispose();
        }
    }
}
