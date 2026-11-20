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

    public static NavigationState ForCommunication(string selectedItemId, int focusIndex) =>
        new(
            ScreenIds.Communication,
            selectedItemId,
            Stack: [ScreenIds.HomeTiles],
            ActiveArea: "com",
            FocusIndex: focusIndex);
}
