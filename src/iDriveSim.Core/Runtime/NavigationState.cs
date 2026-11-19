namespace iDriveSim.Core.Runtime;

public sealed record NavigationState(
    string CurrentScreenId,
    string? SelectedItemId,
    IReadOnlyList<string> Stack,
    string ActiveArea,
    int FocusIndex = 0)
{
    public static NavigationState ForMediaSources(string selectedItemId, int focusIndex) =>
        new(
            ScreenIds.MediaSources,
            selectedItemId,
            Stack: [ScreenIds.HomeTiles],
            ActiveArea: "media",
            FocusIndex: focusIndex);
}
