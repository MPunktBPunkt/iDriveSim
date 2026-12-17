using System.Text.Json;
using System.Text.Json.Serialization;

namespace iDriveSim.Parity.Tests;

internal enum Evidence { MEASURED, INFERRED, UNKNOWN }
internal enum Implementation { IMPLEMENTED, NOT_IMPLEMENTED }
internal enum Comparison { MATCH, MISMATCH, UNKNOWN, NOT_COMPARABLE, PARTIAL, NOT_IMPLEMENTED }

internal record Claim(string ClaimId, string Area, [property: JsonPropertyName("claim")] string ClaimText, string EvidenceClass,
    string SourceProject, string[] SourceSession, string AuditReference, JsonElement ObservedValue,
    string Scope, string Generalization, string? Implementation, Implementation ImplementationStatus,
    string[] RegressionTests, string[] ContradictingEvidence, DateOnly LastVerified,
    string[] Supersedes, string[] RelatedClaims)
{
    public Evidence Level => EvidenceClass switch
    {
        "CAR_MEASURED" => Evidence.MEASURED,
        "INFERENCE" or "CODE_DERIVED" => Evidence.INFERRED,
        "UNKNOWN" or "LAB_MEASURED" => Evidence.UNKNOWN,
        _ => throw new InvalidDataException(ClaimId)
    };
}

internal static class EvidenceLedger
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "evidence");
    public static readonly IReadOnlyDictionary<string, Claim> Active = Read();

    private static IReadOnlyDictionary<string, Claim> Read()
    {
        using var file = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Folder, "f20-field-evidence.json")));
        var root = file.RootElement;
        if (root.GetProperty("schemaVersion").GetInt32() != 1 ||
            root.GetProperty("reviewPolicy").GetString() != "manual-only" ||
            root.GetProperty("profile").GetString() != "f20-field")
            throw new InvalidDataException("Unexpected ledger schema or review policy.");
        var claims = root.GetProperty("claims").EnumerateArray().Select(row =>
        {
            // Require fields even when the value (such as an unknown observation) is null.
            foreach (var key in new[] { "implementation", "observedValue", "implementationStatus" })
                _ = row.GetProperty(key);
            return row.Deserialize<Claim>(Json)!;
        }).ToDictionary(c => c.ClaimId);
        var history = new HashSet<string>();
        foreach (var c in claims.Values)
        {
            if (new[] { c.ClaimId, c.Area, c.ClaimText, c.SourceProject, c.AuditReference, c.Scope,
                        c.Generalization }.Any(string.IsNullOrWhiteSpace)
                || c.LastVerified == default || c.SourceSession is null || c.ContradictingEvidence is null
                || c.RegressionTests is null || c.RelatedClaims is null || c.Supersedes is null
                || c.Level == Evidence.MEASURED && (c.SourceSession.Length == 0 || c.ObservedValue.ValueKind == JsonValueKind.Null)
                || c.ImplementationStatus == Implementation.IMPLEMENTED &&
                    (string.IsNullOrWhiteSpace(c.Implementation) || c.RegressionTests.Length == 0))
                throw new InvalidDataException($"Incomplete claim {c.ClaimId}");
            foreach (var id in c.RelatedClaims.Concat(c.Supersedes))
                if (!claims.ContainsKey(id) || id == c.ClaimId)
                    throw new InvalidDataException($"Invalid reference {c.ClaimId} -> {id}");
            foreach (var id in c.Supersedes)
                if (!history.Add(id) || claims[id].LastVerified > c.LastVerified)
                    throw new InvalidDataException($"Ambiguous or backward supersession {id}");
        }
        foreach (var id in history)
            CheckHistory(id, claims, []);
        return claims.Where(kv => !history.Contains(kv.Key)).ToDictionary();
    }

    private static void CheckHistory(string id, Dictionary<string, Claim> claims, HashSet<string> path)
    {
        if (!path.Add(id)) throw new InvalidDataException($"Supersession cycle at {id}");
        foreach (var old in claims[id].Supersedes) CheckHistory(old, claims, path);
        path.Remove(id);
    }
}
