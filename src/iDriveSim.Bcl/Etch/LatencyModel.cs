namespace iDriveSim.Bcl.Etch;

/// <summary>Opt-in end-to-end approximations, not HU processing times or deadlines.</summary>
public sealed record LatencyModel(bool Tunnel = false, bool Watchdog = false, int CdsPushMs = 0)
{
    // Unambiguous request/response pairs in 075256. No extrapolation to other RPCs.
    private static readonly Dictionary<uint, double> TunnelMs = new()
    {
        [EtchHashes.ResultSasCertificate] = 101.065,
        [EtchHashes.ResultSasLogin] = 46.889,
        [EtchHashes.ResultCdsCreate] = 23.979,
        [EtchHashes.ResultAmCreate] = 38.882,
        [EtchHashes.ResultRhmiCreate] = 40.651,
        [EtchHashes.ResultAmAddAppEventHandler] = 14.141,
        [EtchHashes.ResultRhmiSetResource] = 94.816,
        [EtchHashes.ResultAmRegisterApp] = 113.368,
    };

    public TimeSpan TunnelDelay(byte[] reply) => Tunnel && EtchCodec.TryExtractTypeHash(reply) is uint method
        ? TimeSpan.FromMilliseconds(TunnelMs.GetValueOrDefault(method)) : TimeSpan.Zero;

    public TimeSpan EchoDelay => Watchdog ? TimeSpan.FromMilliseconds(159.5) : TimeSpan.Zero;

    public PeriodicTimer? CreatePushTimer() => CdsPushMs > 0
        ? new PeriodicTimer(TimeSpan.FromMilliseconds(CdsPushMs)) : null;
}
