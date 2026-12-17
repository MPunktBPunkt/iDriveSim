using System.Text.Json;

namespace iDriveSim.Bcl.Etch;

/// <summary>F20 tunnel catalog, including explicitly synthetic responses for open or redacted entries.</summary>
internal static class CdsFieldProfile
{
    private const string ResourceName = "iDriveSim.Bcl.cds_field.json";
    private static readonly Dictionary<string, (string Ident, string Json)> Entries = Load();

    public static Dictionary<string, string> CreateSnapshot() =>
        Entries.ToDictionary(pair => pair.Key, pair => pair.Value.Json, StringComparer.Ordinal);

    public static bool TryGet(string propertyName, out string ident, out string json)
    {
        if (propertyName is not null && Entries.TryGetValue(propertyName, out var entry))
        {
            (ident, json) = entry;
            return true;
        }

        ident = json = string.Empty;
        return false;
    }

    private static Dictionary<string, (string, string)> Load()
    {
        using var stream = typeof(CdsFieldProfile).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Missing embedded CDS catalog: {ResourceName}");
        using var document = JsonDocument.Parse(stream);
        var entries = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.GetProperty("properties").EnumerateObject())
        {
            var ident = property.Value.GetProperty("ident").GetString();
            // The profile stores the wire JSON as a string; do not serialize it a second time.
            var json = property.Value.GetProperty("propertyValue").GetString();
            if (string.IsNullOrEmpty(ident) || string.IsNullOrEmpty(json))
                throw new JsonException($"Incomplete CDS entry: {property.Name}");

            entries.Add(property.Name, (ident, json));
        }

        return entries;
    }
}
