namespace iDriveSim.Bcl.Etch;

/// <summary>Per-handle RHMI HU state for navigation, focus, and divergence reporting.</summary>
public sealed class HuRhmiSession
{
    public enum StringNavigationMode
    {
        Reject,
        Accept,
    }

    public HuRhmiSession(int handle) => Handle = handle;

    public int Handle { get; }
    public int AudioHmiState { get; private set; } = 24;
    public int? FocusComponentId { get; private set; }
    public int? MarkedRowIndex { get; private set; }
    public int? PendingActionId { get; private set; }
    public StringNavigationMode StringNavigation { get; set; } = StringNavigationMode.Reject;

    public void NoteSetAudioState(int stateId) => AudioHmiState = stateId;

    public void NotePendingAction(int actionId) => PendingActionId = actionId;

    public void ClearPendingAction() => PendingActionId = null;

    public NavigationResult TryNavigateAfterAck(
        int actionId,
        bool success,
        int? targetModelId,
        object? targetValue)
    {
        ClearPendingAction();
        if (!success || targetModelId is null or 0)
        {
            return new NavigationResult(false, "ACK_FALSE_OR_NO_TARGET");
        }

        if (targetValue is string)
        {
            if (StringNavigation == StringNavigationMode.Reject)
            {
                return new NavigationResult(false, "TYPE_MISMATCH");
            }
        }

        if (targetValue is int state && state > 0)
        {
            AudioHmiState = state;
            return new NavigationResult(true, null);
        }

        return new NavigationResult(false, "TARGET_UNKNOWN");
    }

    public sealed record NavigationResult(bool Accepted, string? Reason);
}