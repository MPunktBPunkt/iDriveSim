namespace iDriveSim.Core.Media;

/// <summary>
/// Received DESCRIPTION structure plus known setData texts, for a schematic preview only.
/// Uploads refused by the simulator rule are listed separately and never become HU menus.
/// </summary>
public sealed record RhmiPreviewApp(
    string? AppId,
    string? ApplicationType,
    string Status,
    IReadOnlyList<RhmiPreviewState> States);

public sealed record RhmiPreviewState(
    int Id,
    string Kind,
    int? TextModel,
    string? Title,
    bool Visible,
    IReadOnlyList<RhmiPreviewComponent> Components);

/// <summary><see cref="Text"/> is null when no setData text arrived; the preview then shows the text model id.</summary>
public sealed record RhmiPreviewComponent(
    int Id,
    string Kind,
    bool Toolbar,
    int? Model,
    int? TextModel,
    string? Text,
    IReadOnlyList<string> Rows,
    bool Visible,
    bool Selectable,
    bool Enabled);

/// <summary>Latest preview layout of the projected phone session.</summary>
public sealed class RhmiPreviewStore
{
    public const string Accepted = "accepted";
    public const string Rejected = "rejected";

    private readonly object _gate = new();
    private string? _session;
    private IReadOnlyList<RhmiPreviewApp> _apps = [];

    public IReadOnlyList<RhmiPreviewApp> Apps
    {
        get { lock (_gate) return _apps; }
    }

    public void Publish(string sessionId, IReadOnlyList<RhmiPreviewApp> apps)
    {
        ArgumentNullException.ThrowIfNull(apps);
        lock (_gate)
        {
            _session = sessionId;
            _apps = apps;
        }
    }

    /// <summary>Only the session that published may clear; a newer session keeps its layout.</summary>
    public void Clear(string sessionId)
    {
        lock (_gate)
        {
            if (_session != sessionId) return;
            _session = null;
            _apps = [];
        }
    }
}
