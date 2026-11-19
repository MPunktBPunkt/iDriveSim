using iDriveSim.Core.Evidence;

namespace iDriveSim.Core.Ui;

public sealed record MenuItem(
    string Id,
    string Label,
    string Type,
    bool Enabled,
    bool Selectable,
    string? Status = null,
    string? Icon = null,
    string? Action = null,
    string? ChildScreenId = null,
    string? SecondaryLabel = null,
    IReadOnlyDictionary<string, string>? Metadata = null,
    EvidenceMetadata? Evidence = null);
