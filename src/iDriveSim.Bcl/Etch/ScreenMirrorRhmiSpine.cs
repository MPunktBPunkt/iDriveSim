namespace iDriveSim.Bcl.Etch;

/// <summary>BimmerGestalt screen_mirror + F20 field handles (A-2026-199 desk).</summary>
public static class ScreenMirrorRhmiSpine
{
    public const string MirrorAppId = "io.bimmergestalt.idriveconnectaddons.screenmirror";

    /// <summary>B3 gate seed handle.</summary>
    public const int B3Handle = 25;

    /// <summary>F20 labdbg measured mirror RHMI handle (Dec 2026).</summary>
    public const int F20Handle = 26;

    public const int ModelFullscreenImage = 531;
    public const int ModelGrantPrompt = 512;
    public const int ModelNotReady = 513;

    public static bool IsMirrorModel(int modelId) =>
        modelId is ModelFullscreenImage or ModelGrantPrompt or ModelNotReady;

    public static bool IsMirrorHandle(int handle, RhmiApplicationRegistry apps) =>
        handle is B3Handle or F20Handle
        || string.Equals(apps.GetAppId(handle), MirrorAppId, StringComparison.Ordinal);
}