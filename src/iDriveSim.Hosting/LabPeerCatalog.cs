using System.Text.Json;
using System.Text.Json.Serialization;
using iDriveSim.Core.Media;

namespace iDriveSim.Hosting;

public sealed record LabPeerEntry(
    string Id,
    string Label,
    string? NameMatch,
    string? Bdaddr,
    string? EnvBdaddr,
    /// <summary><c>acl</c> (default) or <c>tcp-fake</c> for bridge phone-TCP lab phone.</summary>
    string ConnectMode = "acl");

/// <summary>
/// Resolves Mobile Geräte / Media BT peers to BDADDR via fixture + env + bluetoothctl name match.
/// </summary>
public sealed class LabPeerCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private readonly IReadOnlyList<LabPeerEntry> _peers;

    public LabPeerCatalog(IReadOnlyList<LabPeerEntry>? peers = null)
    {
        _peers = peers ?? LoadDefault();
    }

    public IReadOnlyList<LabPeerEntry> Peers => _peers;

    public LabPeerEntry? FindById(string peerId) =>
        _peers.FirstOrDefault(p => string.Equals(p.Id, peerId, StringComparison.Ordinal));

    /// <summary>Env override wins; else fixture bdaddr; else null (caller may name-match).</summary>
    public string? ResolveConfiguredBdaddr(LabPeerEntry peer)
    {
        if (!string.IsNullOrWhiteSpace(peer.EnvBdaddr))
        {
            var fromEnv = Environment.GetEnvironmentVariable(peer.EnvBdaddr);
            if (!string.IsNullOrWhiteSpace(fromEnv))
            {
                return NormalizeBdaddr(fromEnv);
            }
        }

        return string.IsNullOrWhiteSpace(peer.Bdaddr) ? null : NormalizeBdaddr(peer.Bdaddr);
    }

    public static string? NormalizeBdaddr(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var cleaned = raw.Trim().ToUpperInvariant().Replace('-', ':');
        return cleaned;
    }

    /// <summary>
    /// Pick BDADDR from <c>bluetoothctl devices</c> lines (<c>Device AA:BB:.. Name</c>) by name substring.
    /// </summary>
    public static string? MatchBdaddrFromDevicesList(string devicesOutput, string? nameMatch)
    {
        if (string.IsNullOrWhiteSpace(nameMatch) || string.IsNullOrWhiteSpace(devicesOutput))
        {
            return null;
        }

        foreach (var line in devicesOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Device AA:BB:CC:DD:EE:FF Some Name
            var parts = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3 || !parts[0].Equals("Device", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var addr = NormalizeBdaddr(parts[1]);
            var name = parts[2];
            if (addr is not null
                && name.Contains(nameMatch, StringComparison.OrdinalIgnoreCase))
            {
                return addr;
            }
        }

        return null;
    }

    public static IReadOnlyList<LabPeerEntry> LoadDefault()
    {
        var path = FindFixturePath();
        if (path is null)
        {
            return BuiltInFallback();
        }

        try
        {
            var json = File.ReadAllText(path);
            var doc = JsonSerializer.Deserialize<LabPeersFile>(json, JsonOptions);
            if (doc?.Peers is { Count: > 0 })
            {
                return doc.Peers
                    .Select(p => new LabPeerEntry(
                        p.Id ?? "",
                        p.Label ?? p.Id ?? "",
                        p.NameMatch,
                        p.Bdaddr,
                        p.EnvBdaddr,
                        string.IsNullOrWhiteSpace(p.ConnectMode) ? "acl" : p.ConnectMode!))
                    .Where(p => !string.IsNullOrWhiteSpace(p.Id))
                    .ToList();
            }
        }
        catch
        {
            // fall through
        }

        return BuiltInFallback();
    }

    private static IReadOnlyList<LabPeerEntry> BuiltInFallback() =>
    [
        new(FakeMediaSourceProvider.OnePlus12Id, "OnePlus 7T", "OnePlus", null, "IDRIVESIM_PEER_ONEPLUS"),
        new(FakeMediaSourceProvider.BtAnalyzerPhoneId, "BT-Analyzer-Phone", "BT-Analyzer-Phone", null, "IDRIVESIM_PEER_BTAZ", "tcp-fake"),
        new(FakeMediaSourceProvider.PiDriveId, "PiDrive", "PiDrive", null, "IDRIVESIM_PEER_PIDRIVE"),
    ];

    private static string? FindFixturePath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "fixtures", "lab_peers.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        return null;
    }

    private sealed class LabPeersFile
    {
        [JsonPropertyName("peers")]
        public List<LabPeerDto>? Peers { get; set; }
    }

    private sealed class LabPeerDto
    {
        public string? Id { get; set; }
        public string? Label { get; set; }
        public string? NameMatch { get; set; }
        public string? Bdaddr { get; set; }
        public string? EnvBdaddr { get; set; }
        public string? ConnectMode { get; set; }
    }
}
