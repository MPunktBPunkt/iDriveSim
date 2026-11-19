using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Ui;

public sealed record ScreenNavigationHints(
    bool ShowBack = false,
    bool ShowLeft = false,
    bool ShowRight = false);

public sealed record ScreenModel(
    string Id,
    string Title,
    string Layout,
    string? ParentScreenId,
    IReadOnlyList<MenuItem> Items,
    string? SelectedItemId,
    string? Subtitle = null,
    string? Status = null,
    ScreenNavigationHints? NavigationHints = null,
    EvidenceMetadata? Evidence = null);
