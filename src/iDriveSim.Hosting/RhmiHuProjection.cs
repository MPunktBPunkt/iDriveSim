using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Hosting;

/// <summary>
/// Bridges Etch/RHMI behavioural state into <see cref="HuRuntime"/> preview
/// without putting protocol types into Core.
/// </summary>
public static class RhmiHuProjection
{
    public static void Project(HuRuntime runtime, RhmiBehavioralSimulator sim)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(sim);

        var apps = sim.AmApps.Apps;
        if (apps.Count > 0)
        {
            var sources = apps
                .Select(a => FakeMediaSourceProvider.FromConnectedApp(a.Name, a.Package, a.Category))
                .ToList();
            NowPlayingInfo? np = null;
            if (sim.Music.HasMinimalNowPlayingSpine())
            {
                np = ToNowPlaying(sim.Music);
            }

            runtime.ApplyPhoneConnectedCatalog(sources, np, np?.SourceId);
            return;
        }

        if (sim.Music.HasMinimalNowPlayingSpine())
        {
            runtime.ApplyMusicNowPlaying(ToNowPlaying(sim.Music));
        }
    }

    /// <summary>Demo: B3 Field AM list + Halestorm Now Playing without a live phone.</summary>
    public static void ProjectB3Demo(HuRuntime runtime)
    {
        var catalog = new AmAppCatalog();
        catalog.SeedB3FieldApps();
        var music = B3GoldenFixture.LoadMusicState().NowPlaying;
        var sim = new RhmiBehavioralSimulator(SimulatorMode.StateReplay, seedB3: true);
        foreach (var app in catalog.Apps)
        {
            sim.AmApps.Register(app);
        }

        if (music is not null)
        {
            sim.Music.Source = music.Source;
            sim.Music.Artist = music.Artist;
            sim.Music.Title = music.Title;
            sim.Music.Position = music.Position;
            sim.Music.Duration = music.Duration;
            sim.Music.Progress = music.Progress;
            sim.Music.Playing = music.Playing;
        }

        // Spotify is not AM — show as active media source via Now Playing only.
        Project(runtime, sim);
    }

    public static NowPlayingInfo ToNowPlaying(RhmiMusicState music)
    {
        var sourceId = string.Equals(music.Source, "Spotify", StringComparison.OrdinalIgnoreCase)
            ? FakeMediaSourceProvider.SpotifyId
            : "app.music";
        return new NowPlayingInfo(
            SourceId: sourceId,
            HeaderTitle: music.Source ?? "Music",
            StatusLine: music.Playing ? "Playing" : null,
            Artist: music.Artist,
            TrackTitle: music.Title,
            ArtworkTag: music.Progress is double p ? $"{p:0%}" : null,
            Evidence: EvidenceMetadata.Measured(
                "B3 Handle-23 Music NP spine",
                0.9,
                "RHMI setData 444–447"));
    }
}
