using System.Reflection;
using System.Text.Json;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Field F20 <c>_result_rhmi_getCapabilities</c> map from B3 Gate B
/// (~176 flags / wrapped ≈ 5306 B). Replaces the lab 12-key stub to stop
/// AAIdrive Etch CLOSE/re-OPEN storms.
/// </summary>
public static class FieldCapabilities
{
    public const string EmbeddedResourceName = "iDriveSim.Bcl.Etch.field_capabilities.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static IReadOnlyDictionary<string, string>? _cached;

    public static IReadOnlyDictionary<string, string> Load(string? fixtureRoot = null)
    {
        if (_cached is not null)
        {
            return _cached;
        }

        var json = TryReadEmbedded()
                   ?? TryReadFile(fixtureRoot)
                   ?? throw new FileNotFoundException(
                       "Field capabilities not found (embedded resource or fixtures/b3_gateb_20261121/rhmi/field_capabilities.json).");

        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonOptions)
                  ?? throw new InvalidOperationException("Failed to parse Field capabilities JSON.");
        _cached = map;
        return map;
    }

    public static bool TryLoad(out IReadOnlyDictionary<string, string> caps, string? fixtureRoot = null)
    {
        try
        {
            caps = Load(fixtureRoot);
            return true;
        }
        catch
        {
            caps = EtchSasStub.LabCapabilities;
            return false;
        }
    }

    public static void ClearCache() => _cached = null;

    private static string? TryReadEmbedded()
    {
        var asm = typeof(FieldCapabilities).Assembly;
        using var stream = asm.GetManifestResourceStream(EmbeddedResourceName);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string? TryReadFile(string? fixtureRoot)
    {
        string? root = fixtureRoot;
        if (root is null)
        {
            try
            {
                root = B3GoldenFixture.ResolveRoot();
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
        }

        var path = Path.Combine(root, "rhmi", "field_capabilities.json");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }
}

/// <summary>Which capability map the lab HU returns for <c>rhmi_getCapabilities</c>.</summary>
public enum RhmiCapabilitiesSource
{
    /// <summary>Small 12-key lab map (~315 B) — causes AAIdrive re-login storm.</summary>
    LabStub = 0,

    /// <summary>B3 Field map (~176 keys / ~5306 B wrapped). Default for listen.</summary>
    FieldB3 = 1,
}
