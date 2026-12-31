namespace iDriveSim.Bcl.Etch;

/// <summary>RHMI application handle table (B3 Field handles 21–25).</summary>
public sealed class RhmiApplicationRegistry
{
    private readonly Dictionary<int, string> _apps = new();

    public IReadOnlyDictionary<int, string> Apps => _apps;

    public void Register(int handle, string appId) => _apps[handle] = appId;

    public string? GetAppId(int handle) =>
        _apps.TryGetValue(handle, out var id) ? id : null;

    public bool IsMusicHandle(int handle) =>
        handle == MusicRhmiSpine.MusicHandle
        || string.Equals(GetAppId(handle), MusicRhmiSpine.MusicAppId, StringComparison.Ordinal);

    public bool IsMirrorHandle(int handle) =>
        ScreenMirrorRhmiSpine.IsMirrorHandle(handle, this);

    /// <summary>Seed B3 Field handle map (STRONG correlation).</summary>
    public void SeedB3FieldHandles()
    {
        Register(21, "me.hufman.androidautoidrive.notification.readout");
        Register(22, "me.hufman.androidautoidrive.calendar");
        Register(23, MusicRhmiSpine.MusicAppId);
        Register(24, "me.hufman.androidautoidrive.mapview");
        Register(25, ScreenMirrorRhmiSpine.MirrorAppId);
        Register(26, ScreenMirrorRhmiSpine.MirrorAppId);
    }
}
