namespace iDriveSim.Core.Runtime;

public sealed record LabMenuItem(string Id, string Label, bool Enabled);

public sealed record LabMenuPage(
    string PageId,
    string Title,
    IReadOnlyList<LabMenuItem> Items,
    string? FocusId,
    string? Status);

public sealed record LabMenuInput(long RequestId, string Action, string? PageId, string? ItemId);
