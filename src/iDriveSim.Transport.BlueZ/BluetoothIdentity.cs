using System.Text.RegularExpressions;

namespace iDriveSim.Transport.BlueZ;

/// <summary>
/// Host Bluetooth identity is the adapter address, not the USB port or hci index.
/// </summary>
public static class BluetoothIdentity
{
    public const string ExpectedClass = "0x340408";
    public const string ExpectedName = "BMW 38304";

    private static readonly Regex AddressPattern = new(
        "^[0-9A-F]{2}(:[0-9A-F]{2}){5}$",
        RegexOptions.CultureInvariant);

    public static bool IsAddress(string? value) =>
        !string.IsNullOrWhiteSpace(value) && AddressPattern.IsMatch(value.Trim().ToUpperInvariant());

    public static string FindScript()
    {
        const string name = "bt_host_identity.py";
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && dir is not null; i++, dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "scripts", name);
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        var cwd = Path.Combine(Environment.CurrentDirectory, "scripts", name);
        if (File.Exists(cwd))
        {
            return cwd;
        }

        throw new FileNotFoundException("bt_host_identity.py not found (run from the repo root)");
    }
}

/// <summary>
/// Copies the identity script to the BlueZ host and runs scan or pin there.
/// </summary>
public sealed class BluetoothIdentityHost
{
    private readonly BlueZHostOptions _options;

    public BluetoothIdentityHost(BlueZHostOptions? options = null)
    {
        _options = options ?? new BlueZHostOptions();
    }

    public async Task<string> RunAsync(string verb, CancellationToken cancellationToken = default)
    {
        if (verb is not ("scan" or "pin"))
        {
            throw new ArgumentOutOfRangeException(nameof(verb));
        }

        var address = _options.AdapterAddress.Trim().ToUpperInvariant();
        if (!BluetoothIdentity.IsAddress(address))
        {
            throw new InvalidOperationException($"BT_ADAPTER is not a Bluetooth address: {_options.AdapterAddress}");
        }

        var script = BluetoothIdentity.FindScript();
        var (mkdirCode, _, mkdirErr) = await SshProcess.RunAsync(
            _options.SshTarget,
            $"mkdir -p {_options.RemoteDir}",
            cancellationToken).ConfigureAwait(false);
        if (mkdirCode != 0)
        {
            throw new InvalidOperationException($"ssh mkdir failed: {mkdirErr}");
        }

        await SshProcess.ScpAsync(
            _options.SshTarget,
            script,
            $"{_options.RemoteDir}/bt_host_identity.py",
            cancellationToken).ConfigureAwait(false);

        var doc = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(script)!, "..", "docs", "USB-IDENTITY.md"));
        if (File.Exists(doc))
        {
            await SshProcess.ScpAsync(
                _options.SshTarget,
                doc,
                $"{_options.RemoteDir}/USB-IDENTITY.md",
                cancellationToken).ConfigureAwait(false);
        }

        var wait = verb == "pin" ? 2 : 0;
        var remote =
            $"python3 {_options.RemoteDir}/bt_host_identity.py {verb}"
            + $" --adapter {address} --class {BluetoothIdentity.ExpectedClass}"
            + $" --name '{BluetoothIdentity.ExpectedName}' --wait {wait}";
        var (_, stdout, stderr) = await SshProcess.RunAsync(_options.SshTarget, remote, cancellationToken)
            .ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(stdout))
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr) ? "identity script returned no output" : stderr.Trim());
        }

        return stdout;
    }
}
