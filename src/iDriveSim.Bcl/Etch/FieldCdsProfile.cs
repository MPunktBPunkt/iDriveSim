using System.Text.Json;
using System.Text.Json.Serialization;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Field/lab CDS snapshot: property name → wire <c>propertyValue</c> JSON and optional ident.
/// Default profile is F20 idle Sport from AAIdrive screenshots (Dec 2026).
/// </summary>
public static class FieldCdsProfile
{
    public const string EmbeddedDefaultResourceName = "iDriveSim.Bcl.Etch.cds_idle_sport.json";
    public const string DefaultProfileFileName = "cds_idle_sport.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static IReadOnlyDictionary<string, FieldCdsProperty>? _cachedDefault;
    private static string? _overridePath;

    /// <summary>When set, overrides embedded default (CLI, env, or Web config).</summary>
    public static string? OverridePath
    {
        get => _overridePath;
        set
        {
            _overridePath = value;
            _cachedDefault = null;
        }
    }

    public static void ClearCache() => _cachedDefault = null;

    public static IReadOnlyDictionary<string, FieldCdsProperty> LoadActive()
    {
        var path = ResolveActivePath();
        if (path is null)
        {
            return LoadDefaultEmbedded();
        }

        return LoadFile(path);
    }

    public static bool TryLoadActive(out IReadOnlyDictionary<string, FieldCdsProperty> properties)
    {
        try
        {
            properties = LoadActive();
            return properties.Count > 0;
        }
        catch
        {
            properties = new Dictionary<string, FieldCdsProperty>(StringComparer.Ordinal);
            return false;
        }
    }

    public static string? ResolveActivePath()
    {
        if (!string.IsNullOrWhiteSpace(OverridePath))
        {
            return Path.GetFullPath(OverridePath);
        }

        return null;
    }

    public static IReadOnlyDictionary<string, FieldCdsProperty> LoadDefaultEmbedded()
    {
        if (_cachedDefault is not null)
        {
            return _cachedDefault;
        }

        var json = TryReadEmbeddedDefault()
                   ?? TryReadDefaultFile()
                   ?? throw new FileNotFoundException(
                       "Default CDS profile not found (embedded cds_idle_sport.json or fixtures/bmw/f20-hs/).");

        _cachedDefault = ParseProfile(json);
        return _cachedDefault;
    }

    public static IReadOnlyDictionary<string, FieldCdsProperty> LoadFile(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("CDS profile file not found.", path);
        }

        return ParseProfile(File.ReadAllText(path));
    }

    public static string ResolveF20HsRoot(string? startDir = null)
    {
        var dir = new DirectoryInfo(startDir ?? AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "fixtures", "bmw", "f20-hs");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Could not locate fixtures/bmw/f20-hs walking up from {startDir ?? AppContext.BaseDirectory}");
    }

    private static string? TryReadEmbeddedDefault()
    {
        var asm = typeof(FieldCdsProfile).Assembly;
        using var stream = asm.GetManifestResourceStream(EmbeddedDefaultResourceName);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string? TryReadDefaultFile()
    {
        try
        {
            var path = Path.Combine(ResolveF20HsRoot(), DefaultProfileFileName);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
    }

    private static IReadOnlyDictionary<string, FieldCdsProperty> ParseProfile(string json)
    {
        var doc = JsonSerializer.Deserialize<CdsProfileDocument>(json, JsonOptions)
                  ?? throw new InvalidOperationException("Failed to parse CDS profile JSON.");

        if (doc.Properties is null || doc.Properties.Count == 0)
        {
            throw new InvalidOperationException("CDS profile has no \"properties\" entries.");
        }

        var map = new Dictionary<string, FieldCdsProperty>(StringComparer.Ordinal);
        foreach (var (name, raw) in doc.Properties)
        {
            if (string.IsNullOrWhiteSpace(raw.PropertyValue))
            {
                continue;
            }

            map[name] = raw;
        }

        return map;
    }

    private sealed class CdsProfileDocument
    {
        public Dictionary<string, FieldCdsProperty> Properties { get; set; } = new(StringComparer.Ordinal);
    }
}

public sealed class FieldCdsProperty
{
    [JsonPropertyName("ident")]
    public string? Ident { get; set; }

    [JsonPropertyName("propertyValue")]
    public string PropertyValue { get; set; } = "";
}