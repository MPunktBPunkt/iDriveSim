namespace iDriveSim.Transport.BlueZ;

public sealed class BlueZHostOptions
{
    /// <summary>SSH target for BlueZ host (Proxmox). Default matches bt-analyzer HOST_BT.md.</summary>
    public string SshTarget { get; set; } = Environment.GetEnvironmentVariable("BT_HOST_SSH") ?? "root@192.168.178.108";

    /// <summary>Preferred dedicated BMW 38304 adapter (second controller).</summary>
    public string AdapterAddress { get; set; } =
        Environment.GetEnvironmentVariable("BT_ADAPTER") ?? "C8:C9:A3:CB:37:96";

    public int RfcommChannel { get; set; } =
        int.TryParse(Environment.GetEnvironmentVariable("BT_CHANNEL"), out var ch) ? ch : 6;

    public int TcpPort { get; set; } =
        int.TryParse(Environment.GetEnvironmentVariable("BT_TCP_PORT"), out var p) ? p : 38306;

    public string RemoteDir { get; set; } = "/opt/idrivesim";

    public bool PreferNativeSockets { get; set; } = true;
}
