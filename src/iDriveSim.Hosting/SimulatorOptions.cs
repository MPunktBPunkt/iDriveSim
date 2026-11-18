namespace iDriveSim.Hosting;

public sealed class SimulatorOptions
{
    /// <summary>HTTP listen port for API/UI. Product default: 38304 (BMW).</summary>
    public int HttpPort { get; set; } = 38304;

    public string Transport { get; set; } = "inmemory";
    public string Profile { get; set; } = "bmw/f20-hs";
    public string? ReplayScript { get; set; }
    public bool EnableWebUi { get; set; } = false;
}
