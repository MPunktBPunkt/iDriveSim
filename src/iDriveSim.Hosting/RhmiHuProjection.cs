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
                .GroupBy(s => s.Id, StringComparer.Ordinal)
                .Select(g => g.First())
                .ToList();

            // Spotify ≠ am_registerApp (B3); keep FIELD list entry while Music RHMI is alive.
            if ((sim.MusicHandleCreated || sim.Music.HasMinimalNowPlayingSpine())
                && sources.All(s => !string.Equals(s.Id, FakeMediaSourceProvider.SpotifyId, StringComparison.Ordinal)
                    && !string.Equals(s.Label, "Spotify", StringComparison.OrdinalIgnoreCase)))
            {
                sources.Add(new MediaSource(
                    FakeMediaSourceProvider.SpotifyId,
                    "Spotify",
                    "spotify",
                    "source",
                    Evidence: EvidenceMetadata.Measured(
                        "Music RHMI (not AM)",
                        0.85,
                        "Spotify via Handle-23 / setData 445–447")));
            }

            NowPlayingInfo? np = null;
            if (sim.Music.HasMinimalNowPlayingSpine())
            {
                np = ToNowPlaying(sim.Music, sim.Audio);
            }

            runtime.ApplyPhoneConnectedCatalog(sources, np, np?.SourceId);
            return;
        }

        if (sim.Music.HasMinimalNowPlayingSpine())
        {
            runtime.ApplyMusicNowPlaying(ToNowPlaying(sim.Music, sim.Audio));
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
            sim.Music.EtchPlayObserved = music.Playing;
            sim.Music.ProgressSuggestsPlaying = music.Playing;
        }

        // Spotify is not AM — show as active media source via Now Playing only.
        Project(runtime, sim);
    }

    public static NowPlayingInfo ToNowPlaying(RhmiMusicState music) =>
        ToNowPlaying(music, AudioPlaneStatus.Unknown);

    public static NowPlayingInfo ToNowPlaying(RhmiMusicState music, AudioPlaneStatus audio)
    {
        // Live captures often lack 444; Music RHMI + artist/title ⇒ treat as Spotify (B3).
        // Lab PiDrive wire test sets 444="PiDrive".
        var header = string.IsNullOrWhiteSpace(music.Source) ? "Spotify" : music.Source;
        var sourceId = string.Equals(header, "PiDrive", StringComparison.OrdinalIgnoreCase)
            ? FakeMediaSourceProvider.PiDriveId
            : string.Equals(header, "Spotify", StringComparison.OrdinalIgnoreCase)
                ? FakeMediaSourceProvider.SpotifyId
                : "app.music";

        // Never claim audible "Playing" from Etch alone — audio plane is UNKNOWN by default.
        var status = audio switch
        {
            AudioPlaneStatus.Observed when music.EtchPlayObserved => "Playing",
            AudioPlaneStatus.NotObserved => $"{header} · Audio NOT OBSERVED",
            _ when music.EtchPlayObserved => $"{header} · Audio UNKNOWN",
            _ => music.StatusbarText ?? header,
        };

        return new NowPlayingInfo(
            SourceId: sourceId,
            HeaderTitle: header,
            StatusLine: status,
            Artist: music.Artist,
            TrackTitle: music.Title,
            ArtworkTag: music.CoverPresent
                ? "cover"
                : music.Progress is double p
                    ? $"{p:0%}"
                    : music.Position is not null && music.Duration is not null
                        ? $"{music.Position}/{music.Duration}"
                        : null,
            Evidence: EvidenceMetadata.Measured(
                "B3 Handle-23 Music NP spine",
                0.9,
                audio == AudioPlaneStatus.Observed
                    ? "RHMI NP + audio transport OBSERVED"
                    : "RHMI setData 445–447; audio_output=UNKNOWN"));
    }
}
