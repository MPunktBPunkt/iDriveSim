namespace iDriveSim.Hosting.Capture;

public sealed record CaptureEvent(DateTimeOffset Utc, string Direction, string Layer, string Name,
    string Detail, string? Connection = null, string? Reference = null, string? Origin = null);

public sealed record CaptureStatus(string? RunId, string State, string Hci, string Bridge,
    string? Directory, long Dropped, string? Issue);
