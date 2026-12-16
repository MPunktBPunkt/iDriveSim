using iDriveSim.Bcl.Etch;

namespace iDriveSim.Hosting;

/// <summary>myBMW-style rohes Etch über localhost TCP (iDriveLab <c>MYBMW_TUNNEL</c>).</summary>
public static class TcpEtchTunnelOptions
{
    public const string EnableEnv = "IDRIVESIM_TCP_ETCH_TUNNEL";
    public const string PortsEnv = "IDRIVESIM_TCP_ETCH_PORTS";
    public const string PhoneSrcEnv = "IDRIVESIM_TCP_ETCH_PHONE_SRC";
    public const string BindHostEnv = "IDRIVESIM_TCP_ETCH_BIND";

    /// <summary>Default myBMW BT proxy port per Connected analysis.</summary>
    public static readonly int[] DefaultPorts = [4004, 4005, 4006, 4007, 4008];

    public static bool Enabled => IsTruthy(Environment.GetEnvironmentVariable(EnableEnv));

    private static bool IsTruthy(string? value) =>
        value is not null
        && (value == "1"
            || value.Equals("true", StringComparison.OrdinalIgnoreCase)
            || value.Equals("yes", StringComparison.OrdinalIgnoreCase)
            || value.Equals("on", StringComparison.OrdinalIgnoreCase));

    public static string BindHost =>
        string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(BindHostEnv))
            ? "127.0.0.1"
            : Environment.GetEnvironmentVariable(BindHostEnv)!.Trim();

    public static ushort PhoneSrc
    {
        get
        {
            var raw = Environment.GetEnvironmentVariable(PhoneSrcEnv);
            if (ushort.TryParse(raw, out var src) && src > 0)
            {
                return src;
            }

            return 10;
        }
    }

    public static IReadOnlyList<int> ListenPorts
    {
        get
        {
            var raw = Environment.GetEnvironmentVariable(PortsEnv);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return DefaultPorts;
            }

            var ports = new List<int>();
            foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(part, out var p) && p is > 0 and <= 65535)
                {
                    ports.Add(p);
                }
            }

            return ports.Count > 0 ? ports : DefaultPorts;
        }
    }

    public static EtchSasStub CreateStub()
    {
        var f20Spine = F20MusicSpineOptions.Enabled;
        var stub = new EtchSasStub(
            verifyMode: SasVerifyMode.Observe,
            capabilitiesSource: RhmiCapabilitiesSource.FieldB3,
            cdsProfilePath: FieldCdsProfile.ResolveActivePath(),
            f20MusicSpine: f20Spine,
            f20SasCertPolicy: F20SasCertPolicyOptions.Active,
            f20SasRateLimit: F20SasRateLimitOptions.Active,
            requireAuthenticatedEtch: EtchRequireSasOptions.Active,
            blockSasRelogin: F20SasReloginOptions.Active);
        stub.Behavioral.RequireMusicRegistration = !f20Spine;
        return stub;
    }
}