namespace iDriveSim.Core.Media;

/// <summary>One row of a menu built from a phone RHMI layout.</summary>
public sealed record RhmiMenuRow(
    string Id,
    string Label,
    bool Selectable,
    bool Enabled = true,
    int? WirePressActionId = null,
    int? WireSelectActionId = null)
{
    /// <summary>Legacy alias — press wire action.</summary>
    public int? WireActionId => WirePressActionId;
}

/// <summary>
/// One filled HMI state. <see cref="AppId"/> is the RHMI app id from <c>rhmi_create</c>
/// when the phone sent one.
/// </summary>
public sealed record RhmiMenu(
    string Key,
    string Title,
    string? AppId,
    IReadOnlyList<RhmiMenuRow> Rows);
