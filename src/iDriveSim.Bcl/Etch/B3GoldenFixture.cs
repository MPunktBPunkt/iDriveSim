using System.Text.Json;

namespace iDriveSim.Bcl.Etch;

/// <summary>Loader for <c>fixtures/b3_gateb_20261121/</c> expected + semantic traces.</summary>
public static class B3GoldenFixture
{
    public const string FixtureId = "b3_gateb_20261121";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static string ResolveRoot(string? startDir = null)
    {
        var dir = new DirectoryInfo(startDir ?? AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "fixtures", FixtureId);
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException(
            $"Could not locate fixtures/{FixtureId} walking up from {startDir ?? AppContext.BaseDirectory}");
    }

    public static B3SessionExpectation LoadSession(string? root = null)
    {
        var path = Path.Combine(root ?? ResolveRoot(), "expected", "session.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<B3SessionExpectation>(json, JsonOptions)
               ?? throw new InvalidOperationException($"Failed to parse {path}");
    }

    public static B3MusicStateExpectation LoadMusicState(string? root = null)
    {
        var path = Path.Combine(root ?? ResolveRoot(), "expected", "music_state.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<B3MusicStateExpectation>(json, JsonOptions)
               ?? throw new InvalidOperationException($"Failed to parse {path}");
    }

    public static B3ResourceExpectation LoadResourceChecks(string? root = null)
    {
        var path = Path.Combine(root ?? ResolveRoot(), "expected", "resource_checks.json");
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<B3ResourceExpectation>(json, JsonOptions)
               ?? throw new InvalidOperationException($"Failed to parse {path}");
    }

    public static IReadOnlyList<RhmiSemanticEvent> LoadSemanticTrace(string? root = null)
    {
        var path = Path.Combine(root ?? ResolveRoot(), "rhmi", "semantic_trace.jsonl");
        return RhmiSemanticTrace.LoadJsonl(path);
    }

    /// <summary>STATE REPLAY from the frozen semantic JSONL into a behavioural simulator.</summary>
    public static RhmiBehavioralSimulator ReplaySemanticState(string? root = null)
    {
        var sim = new RhmiBehavioralSimulator(SimulatorMode.StateReplay);
        RhmiSemanticTrace.ApplyToState(LoadSemanticTrace(root), sim);
        return sim;
    }
}

public sealed class B3SessionExpectation
{
    public string? EvidenceId { get; set; }
    public string? GateB { get; set; }
    public bool SasLoginAccepted { get; set; }
    public int RhmiHandleMusic { get; set; }
    public string? MusicAppId { get; set; }
    public Dictionary<string, int>? MethodCounts { get; set; }
}

public sealed class B3MusicStateExpectation
{
    public int Handle { get; set; }
    public string? AppId { get; set; }
    public string? ActiveMediaSource { get; set; }
    public bool SpotifyIsAmApp { get; set; }
    public B3NowPlayingExpectation? NowPlaying { get; set; }
}

public sealed class B3NowPlayingExpectation
{
    public string? Source { get; set; }
    public string? Artist { get; set; }
    public string? Title { get; set; }
    public string? Position { get; set; }
    public string? Duration { get; set; }
    public double? Progress { get; set; }
    public bool Playing { get; set; }
}

public sealed class B3ResourceExpectation
{
    public int CheckResourceCount { get; set; }
    public bool CheckResourceAllTrue { get; set; }
    public int SetResourceCount { get; set; }
    public B3MusicDescriptionExpectation? MusicDescription { get; set; }
}

public sealed class B3MusicDescriptionExpectation
{
    public string? Md5 { get; set; }
    public string? Sha256 { get; set; }
    public int SizeBytes { get; set; }
}
