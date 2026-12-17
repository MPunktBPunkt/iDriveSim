using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Evidence;

namespace iDriveSim.Hosting;

/// <summary>Immutable settings only. Each connection owns its stub and all session state.</summary>
public sealed record HuProfile
{
    public const string Env = "IDRIVESIM_PROFILE";
    public const string ReplayEnv = "IDRIVESIM_CDS_REPLAY";
    public string? ReplaySession { get; init; }
    public FieldSequenceStarts Starts { get; init; } = FieldSequenceStarts.ObservedProfile;
    public bool IsField { get; private init; }
    public string Name => IsField ? "f20-field" : "lab";
    public SasVerifyMode Verify { get; init; } = SasVerifyMode.Observe;
    public F20SasCertPolicyOptions.Policy CertPolicy { get; init; } = F20SasCertPolicyOptions.Active;
    public bool RateLimit { get; init; } = F20SasRateLimitOptions.Active;
    public bool RequireLogin { get; init; } = EtchRequireSasOptions.Active;
    public bool BlockRelogin { get; init; } = F20SasReloginOptions.Active;
    public RhmiCapabilitiesSource Caps { get; init; } = RhmiCapabilitiesSource.FieldB3;
    public string? CdsPath { get; init; }
    public bool MusicSpine { get; init; } = F20MusicSpineOptions.Enabled;
    public bool RequireMusicRegistration { get; init; }
    public byte[]? Challenge { get; init; }
    public LatencyModel Timing { get; init; } = new();

    private static FieldSequenceStarts ResolveStarts()
    {
        static long Read(string key, long fallback, long limit)
        {
            var raw = Environment.GetEnvironmentVariable(key);
            if (string.IsNullOrWhiteSpace(raw)) return fallback;
            if (long.TryParse(raw, out var value) && value > 0 && value < limit) return value;
            throw new ArgumentException($"{key} must be a positive integer below {limit}.");
        }
        var defaults = FieldSequenceStarts.ObservedProfile;
        return new((int)Read("IDRIVESIM_AM_START", defaults.Am, int.MaxValue),
            (int)Read("IDRIVESIM_RHMI_START", defaults.Rhmi, int.MaxValue),
            (int)Read("IDRIVESIM_CDS_START", defaults.Cds, int.MaxValue),
            Read("IDRIVESIM_MESSAGE_ID_START", defaults.MessageId, long.MaxValue));
    }

    private static LatencyModel ResolveTiming()
    {
        var raw = Environment.GetEnvironmentVariable("IDRIVESIM_CDS_PUSH_MS");
        var ms = 0;
        if (!string.IsNullOrWhiteSpace(raw) && (!int.TryParse(raw, out ms) || ms < 0))
            throw new ArgumentException("IDRIVESIM_CDS_PUSH_MS must be a non-negative integer.");
        return new LatencyModel(
            Environment.GetEnvironmentVariable("IDRIVESIM_TUNNEL_LATENCY") == "1",
            Environment.GetEnvironmentVariable("IDRIVESIM_WATCHDOG_RTT") == "1", ms);
    }

    public static HuProfile Field => new()
    {
        IsField = true,
        RequireLogin = true,
        RequireMusicRegistration = true,
        CertPolicy = string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(F20SasCertPolicyOptions.Env))
            ? F20SasCertPolicyOptions.Policy.Observed : F20SasCertPolicyOptions.Active,
        RateLimit = F20SasRateLimitOptions.Active ||
            (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(F20SasRateLimitOptions.Env)) &&
             string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(F20SasCertPolicyOptions.Env))),
    };

    public static HuProfile Resolve(BclSessionRunnerOptions? runner = null)
    {
        var name = Environment.GetEnvironmentVariable(Env)?.Trim().ToLowerInvariant();
        var replay = Environment.GetEnvironmentVariable(ReplayEnv)?.Trim();
        if (string.IsNullOrEmpty(replay)) replay = null;
        if (replay != null && (name != "f20-field" || replay is not ("075256" or "080626")))
            throw new ArgumentException($"{ReplayEnv} requires f20-field and either 075256 or 080626.");
        if (name == "f20-field")
        {
            var timing = ResolveTiming();
            if (replay != null && timing.CdsPushMs > 0)
                throw new ArgumentException($"{ReplayEnv} cannot be combined with IDRIVESIM_CDS_PUSH_MS.");
            return Field with { Verify = runner?.SasVerifyMode == SasVerifyMode.Strict
                ? SasVerifyMode.Strict : SasVerifyMode.Observe, Challenge = runner?.SasChallenge,
                Timing = timing, ReplaySession = replay, Starts = ResolveStarts() };
        }
        if (name is not (null or "" or "lab"))
            throw new ArgumentException($"{Env} must be lab or f20-field.");
        var spine = runner?.F20MusicSpine ?? (runner is null && F20MusicSpineOptions.Enabled);
        return new HuProfile
        {
            Verify = runner?.SasVerifyMode ?? SasVerifyMode.Observe,
            Challenge = runner?.SasChallenge,
            Caps = runner?.CapabilitiesSource ?? RhmiCapabilitiesSource.FieldB3,
            CdsPath = runner?.CdsProfilePath ?? FieldCdsProfile.ResolveActivePath(),
            MusicSpine = spine,
            RequireMusicRegistration = runner?.RequireMusicRegistration ?? !spine,
        };
    }

    public IReadOnlyDictionary<string, ProfileEvidence> Sources => new Dictionary<string, ProfileEvidence>
    {
        ["capabilities"] = Caps == RhmiCapabilitiesSource.FieldB3
            ? new("f20-field", EvidenceStatus.Field, "B3") : Lab,
        ["cds"] = IsField ? new("f20-field", EvidenceStatus.Field, "20261216; per-property metadata") : Lab,
        ["handles"] = IsField && Starts == FieldSequenceStarts.ObservedProfile
            ? new("f20-field", EvidenceStatus.Field, "075256 first handles; CDS also observed as 9 in 080626") : Lab,
        ["messageIdStart"] = Lab,
        ["resources"] = IsField ? new("f20-field", EvidenceStatus.Inference, "C-POST-RHMI-005/007") : Lab,
        ["sas"] = Lab,
        ["musicSpine"] = Lab,
        ["timing"] = Timing.Tunnel || Timing.Watchdog
            ? new("f20-field", EvidenceStatus.Inference, "075256 / FIELD_P0_HOLD end-to-end") : Lab,
        ["cdsPush"] = ReplaySession == null ? Lab
            : new("f20-field", EvidenceStatus.Field, $"20261216-{ReplaySession}; numeric tracks only"),
    };

    private static readonly ProfileEvidence Lab = new("lab", EvidenceStatus.Fact, "simulator configuration");
}

public record ProfileEvidence(string Origin, EvidenceStatus Status, string Source);

public static class StubFactory
{
    public static EtchSasStub Create(HuProfile profile)
    {
        var stub = new EtchSasStub(
            challenge: profile.Challenge, verifyMode: profile.Verify,
            capabilitiesSource: profile.Caps, cdsProfilePath: profile.CdsPath,
            f20MusicSpine: profile.MusicSpine, f20SasCertPolicy: profile.CertPolicy,
            f20SasRateLimit: profile.RateLimit, requireAuthenticatedEtch: profile.RequireLogin,
            blockSasRelogin: profile.BlockRelogin, fieldProfile: profile.IsField, timing: profile.Timing,
            replaySession: profile.ReplaySession, sequenceStarts: profile.Starts);
        stub.Behavioral.RequireMusicRegistration = profile.RequireMusicRegistration;
        return stub;
    }
}
