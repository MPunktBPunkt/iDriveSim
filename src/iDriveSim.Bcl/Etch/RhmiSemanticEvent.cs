using System.Text.Json;
using System.Text.Json.Serialization;

namespace iDriveSim.Bcl.Etch;

/// <summary>One semantic (decoded) event from a Golden Trace — not raw bytes.</summary>
public sealed class RhmiSemanticEvent
{
    [JsonPropertyName("ts_rel_ms")]
    public int TsRelMs { get; set; }

    [JsonPropertyName("layer")]
    public string Layer { get; set; } = "";

    [JsonPropertyName("event")]
    public string Event { get; set; } = "";

    [JsonPropertyName("handle")]
    public int? Handle { get; set; }

    [JsonPropertyName("app_id")]
    public string? AppId { get; set; }

    [JsonPropertyName("modelId")]
    public int? ModelId { get; set; }

    [JsonPropertyName("value")]
    public string? Value { get; set; }

    [JsonPropertyName("eventId")]
    public int? EventId { get; set; }

    [JsonPropertyName("actionId")]
    public int? ActionId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("category")]
    public string? Category { get; set; }

    [JsonPropertyName("package")]
    public string? Package { get; set; }

    [JsonPropertyName("result")]
    public bool? Result { get; set; }

    [JsonPropertyName("digest_md5")]
    public string? DigestMd5 { get; set; }

    [JsonPropertyName("claim")]
    public string? Claim { get; set; }
}

/// <summary>Load / apply B3 semantic JSONL traces.</summary>
public static class RhmiSemanticTrace
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static IReadOnlyList<RhmiSemanticEvent> LoadJsonl(string path)
    {
        var list = new List<RhmiSemanticEvent>();
        foreach (var line in File.ReadLines(path))
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0 || trimmed.StartsWith('#'))
            {
                continue;
            }

            var ev = JsonSerializer.Deserialize<RhmiSemanticEvent>(trimmed, JsonOptions);
            if (ev is not null)
            {
                list.Add(ev);
            }
        }

        return list;
    }

    /// <summary>
    /// STATE REPLAY: fold semantic events into HU model objects.
    /// Does not emit wire bytes — that is <see cref="RhmiBehavioralSimulator"/>.
    /// </summary>
    public static void ApplyToState(
        IEnumerable<RhmiSemanticEvent> events,
        RhmiBehavioralSimulator sim)
    {
        foreach (var ev in events)
        {
            sim.ApplySemantic(ev);
        }
    }
}
