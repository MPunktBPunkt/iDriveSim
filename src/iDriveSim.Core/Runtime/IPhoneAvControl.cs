namespace iDriveSim.Core.Runtime;

/// <summary>
/// Sends AV and AM events to the connected phone. Absent in the demo runtime.
/// </summary>
public interface IPhoneAvControl
{
    /// <summary>
    /// <c>av_multimediaButtonEvent</c>: true is SKIP_UP (next track), false is SKIP_DOWN.
    /// Returns false when no AV client has called <c>av_create</c>.
    /// </summary>
    bool SkipTrack(bool next);

    /// <summary>
    /// <c>am_onAppEvent</c> AM_APP_START for a preview id such as <c>app.youtube</c>.
    /// Returns false when that app has no AM client, ident, and wire app id yet.
    /// </summary>
    bool StartApp(string previewId);

    /// <summary>
    /// <c>rhmi_onActionEvent</c> for a RHMI handle (B3 paths 248 / 336).
    /// Returns false when no RHMI BCL source has been observed yet.
    /// </summary>
    bool SendRhmiAction(int handle, int actionId, int? componentId = null);
}
