using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

namespace iDriveSim.Hosting.Capture;

internal static class CaptureManifest
{
    private sealed record Artifact(string Path, long Bytes, string Sha256);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    // Called with recorder metadata only (never packet data or marker labels).
    // Finalization runs after all source writers and the journal have closed.
    public static void Write(CaptureStatus status, DateTimeOffset started, DateTimeOffset? ended,
        string decoder, long maxRawBytes, long maxEventBytes, string adapter, IReadOnlyList<string> sourceNotes)
    {
        var root = new DirectoryInfo(status.Directory ?? throw new IOException("Kein Aufnahmeverzeichnis."));
        bool finalized = ended.HasValue;
        var artifacts = finalized ? Inventory(root) : [];
        string[] missing = finalized
            ? new[] { "events.jsonl", "diagnose.md" }.Where(p => !artifacts.Any(a => a.Path == p)).ToArray()
            : [];
        if (missing.Length != 0 && status.State == "complete")
            throw new IOException($"Abschlussdatei fehlt: {string.Join(", ", missing)}");

        var assembly = typeof(CaptureManifest).Assembly;
        var manifest = new
        {
            schemaVersion = 1, eventSchemaVersion = 1, status.RunId,
            startedUtc = started.ToUniversalTime(), endedUtc = ended?.ToUniversalTime(),
            state = !finalized ? "recording" : status.State == "complete" ? "complete" : "partial",
            finalized,
            build = new
            {
                assembly = assembly.GetName().Name, version = assembly.GetName().Version?.ToString(),
                informationalVersion = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
                moduleId = assembly.ManifestModule.ModuleVersionId, runtime = RuntimeInformation.FrameworkDescription
            },
            sources = new { adapter, hci = status.Hci, bridge = status.Bridge, notes = sourceNotes },
            versions = new { hciFormat = "btsnoop v1 / Linux monitor 2001", bridgeDecoder = "bridge-wire/1", hciDecoder = decoder },
            clocks = new
            {
                hci = "BlueZ host UTC at monitor receive", bridgeAndUi = ".NET UTC",
                order = "uncorrected source UTC, then journal sequence",
                uncertainty = "Host offset and handshake bound in source notes when available; queue latency and drift unknown."
            },
            gaps = new { status.Dropped, status.Issue, missingArtifacts = missing },
            limits = new { hciBytes = maxRawBytes, bridgeBytesCombined = maxRawBytes, eventBytes = maxEventBytes },
            artifacts
        };

        // Same-directory rename: readers get either the entire previous manifest or the new one.
        // A crash before publication must not make an unfinished run look complete.
        var temp = Path.Combine(root.FullName, $".manifest-{Guid.NewGuid():N}.tmp");
        var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (stream)
            {
                JsonSerializer.Serialize(stream, manifest, Json);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, Path.Combine(root.FullName, "manifest.json"), overwrite: true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    private static List<Artifact> Inventory(DirectoryInfo root)
    {
        var artifacts = new List<Artifact>();
        void Visit(FileSystemInfo entry)
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Verknüpfungen sind keine lokalen Capture-Artefakte.");
            if (entry is DirectoryInfo directory)
            {
                foreach (var child in directory.EnumerateFileSystemInfos()) Visit(child);
                return;
            }
            using var stream = new FileStream(entry.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
                65536, FileOptions.SequentialScan);
            var digest = SHA256.HashData(stream);
            artifacts.Add(new(Path.GetRelativePath(root.FullName, entry.FullName).Replace('\\', '/'),
                stream.Position, Convert.ToHexString(digest).ToLowerInvariant()));
        }

        foreach (var entry in root.EnumerateFileSystemInfos())
        {
            if (entry.Name is not ("raw" or "events.jsonl" or "diagnose.md") &&
                !entry.Extension.Equals(".btsnoop", StringComparison.OrdinalIgnoreCase)) continue;
            if ((entry.Name == "raw") != (entry is DirectoryInfo))
                throw new IOException("Unerwarteter Dateityp im Aufnahmeverzeichnis.");
            Visit(entry);
        }
        artifacts.Sort((left, right) => StringComparer.Ordinal.Compare(left.Path, right.Path));
        return artifacts;
    }
}
