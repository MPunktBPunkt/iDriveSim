namespace iDriveSim.Hosting;

public sealed class SimulatorOptions
{
    /// <summary>HTTP listen port for API/UI. Product default: 38304 (BMW).</summary>
    public int HttpPort { get; set; } = 38304;

    public string Transport { get; set; } = "inmemory";
    public string Profile { get; set; } = "bmw/f20-hs";
    public string? ReplayScript { get; set; }
    public bool EnableWebUi { get; set; } = false;

    /// <summary>Path to <c>idrivesim-cds-profile</c> JSON; overrides embedded F20 snapshot.</summary>
    public string? CdsProfilePath { get; set; }
}
