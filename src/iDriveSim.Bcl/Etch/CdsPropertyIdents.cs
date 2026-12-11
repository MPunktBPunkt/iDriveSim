using System.Text.Json;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// IDriveConnectKit <c>CDSProperty</c> name → ident map (numeric idents as strings for Etch).
/// </summary>
public static class CdsPropertyIdents
{
    public const string EmbeddedResourceName = "iDriveSim.Bcl.Etch.cds_property_idents.json";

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
                       "CDS property idents not found (embedded or fixtures/bmw/f20-hs/cds_property_idents.json).");

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("idents", out var identsEl)
            || identsEl.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("cds_property_idents.json must contain an \"idents\" object.");
        }

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var prop in identsEl.EnumerateObject())
        {
            map[prop.Name] = prop.Value.ValueKind switch
            {
                JsonValueKind.Number => prop.Value.GetInt32().ToString(),
                JsonValueKind.String => prop.Value.GetString() ?? "",
                _ => prop.Value.GetRawText(),
            };
        }

        _cached = map;
        return map;
    }

    public static bool TryLoad(out IReadOnlyDictionary<string, string> idents, string? fixtureRoot = null)
    {
        try
        {
            idents = Load(fixtureRoot);
            return true;
        }
        catch
        {
            idents = new Dictionary<string, string>(StringComparer.Ordinal);
            return false;
        }
    }

    public static void ClearCache() => _cached = null;

    private static string? TryReadEmbedded()
    {
        var asm = typeof(CdsPropertyIdents).Assembly;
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
        var path = Path.Combine(fixtureRoot ?? FieldCdsProfile.ResolveF20HsRoot(), "cds_property_idents.json");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }
}