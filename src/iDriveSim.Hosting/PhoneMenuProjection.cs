using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Hosting;

/// <summary>One input stream, one projection. No demo seed, UI injection or hardware IO.</summary>
public sealed class PhoneMenuProjection(HuRuntime runtime, string origin) : IDisposable
{
    private readonly string _session = Guid.NewGuid().ToString("N");
    private (
        SasAuthState Sas,
        string? Verify,
        int Caps,
        int Am,
        int Set,
        int ImageData,
        int? LiveModel,
        int LiveBytes,
        int? Handle,
        int Updates,
        int Images,
        int Apps,
        int Layout)? _last;
    private bool _ended;

    public void OnIdle(BclSessionHandler hu)
    {
        if (_ended || _last == null || hu.Etch == null) return;
        runtime.EndPhoneSession(_session, inactive: true);
        runtime.RhmiPreview.Clear(_session);
        hu.Etch.Behavioral.ForgetDisplayedContent();
        _last = null;
    }

    public void OnProgress(BclSessionHandler hu)
    {
        if (hu.State == BclSessionState.Active && hu.Etch is { } etch) OnProgress(etch);
    }

    /// <summary>Raw Etch tunnel: no BCL layer, the connection itself is the active session.</summary>
    public void OnProgress(EtchSasStub etch)
    {
        if (_ended) return;
        var sim = etch.Behavioral;
        var liveModel = sim.LastLiveFrame?.ModelId;
        var liveBytes = sim.LastLiveFrame?.Bytes?.Length ?? 0;
        var version = (etch.AuthState, etch.LastVerify?.Verdict, etch.CapsSent, etch.AmRegisterAppSeen,
            etch.RhmiSetDataSeen, sim.ImageDataSeen, liveModel, liveBytes, sim.RegisteredMusicHandle,
            sim.Music.Updates, sim.ImageCount, sim.Apps.Apps.Count, sim.Layouts.Revision);
        if (_last == version) return; // Watchdog/ACKs are not menu updates.
        foreach (var image in sim.Images)
        {
            runtime.Graphics.Upsert(image.Id, image.Label, image.Kind, image.ContentType, image.Bytes);
        }

        if (sim.LastLiveFrame is { } live)
        {
            runtime.RhmiLive.Publish(live.Handle, live.ModelId, live.Bytes, live.ContentType);
        }

        var apps = sim.AmApps.Apps.Select(app =>
            FakeMediaSourceProvider.FromConnectedApp(
                app.Name,
                app.Package,
                app.Category,
                string.IsNullOrEmpty(app.IconId) ? null : "/api/phone-graphics/" + app.IconId) with
            { Evidence = EvidenceMetadata.Fact("AM am_registerApp", origin) }).ToArray();
        var music = sim.Music.Updates > 0 ? RhmiHuProjection.ToNowPlaying(sim.Music, sim.Audio) : null;
        if (music != null)
        {
            var registered = apps.FirstOrDefault(a => string.Equals(a.Label, music.HeaderTitle, StringComparison.OrdinalIgnoreCase));
            if (registered != null) music = music with { SourceId = registered.Id };
        }
        var menus = sim.Layouts.Render(sim.Apps.GetAppId)
            .Concat(sim.Layouts.RenderToolbar(sim.Apps.GetAppId))
            .Concat(sim.Layouts.RenderMusicPages(sim.Apps.GetAppId))
            .ToArray();
        runtime.ApplyPhoneSession(new(_session, origin, etch.AuthState.ToString(), etch.LastVerify?.Verdict,
            etch.CapsSent, apps, etch.AmRegisterAppSeen, etch.RhmiSetDataSeen,
            sim.RegisteredMusicHandle, sim.Music.Updates, sim.Music.LastModelId, music, menus,
            LiveMirrorModelId: liveModel, LiveMirrorBytes: liveBytes));
        runtime.RhmiPreview.Publish(_session, sim.Layouts.Preview(sim.Apps.GetAppId));
        _last = version;
    }

    public void Dispose()
    {
        if (_ended) return;
        _ended = true;
        runtime.RhmiPreview.Clear(_session);
        if (_last != null) runtime.EndPhoneSession(_session);
    }
}
