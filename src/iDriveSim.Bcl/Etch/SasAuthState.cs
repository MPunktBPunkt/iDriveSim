namespace iDriveSim.Bcl.Etch;

/// <summary>
/// HU-side SAS auth FSM — mirrors bt-analyzer AuthState vocabulary
/// (<c>CERTIFICATE_*</c> / <c>AUTHENTICATED</c> / reject terminals).
/// Phone-client names CERTIFICATE_SENT / CHALLENGE_RECEIVED / LOGIN_SENT map to the
/// HU receive/send counterparts below for evidence correlation.
/// </summary>
public enum SasAuthState
{
    AuthIdle,
    /// <summary>Phone TX <c>sas_certificate</c> received (phone: CERTIFICATE_SENT).</summary>
    CertificateReceived,
    /// <summary>HU TX 16-B challenge (phone: CHALLENGE_RECEIVED).</summary>
    ChallengeSent,
    /// <summary>Phone TX <c>sas_login</c> received (phone: LOGIN_SENT).</summary>
    LoginReceived,
    Authenticated,
    CertificateRejected,
    LoginRejected,
    AuthTimeout,
    ProtocolError,
}

public enum SasVerifyMode
{
    /// <summary>Lab default: accept any cert/login (f20_full stub).</summary>
    AcceptAny,
    /// <summary>Accept login, but compute RSA-VERIFY and log B3 fields.</summary>
    Observe,
    /// <summary>AUTHENTICATED only when RSA-VERIFY is VALID; else LOGIN_REJECTED.</summary>
    Strict,
}

/// <summary>B3-aligned SAS evidence snapshot (challenge / sig / serial / auth_state).</summary>
public sealed record SasEvidenceSnapshot(
    SasAuthState AuthState,
    string? ChallengeHex,
    string? LoginSigHex,
    int? LoginSigLen,
    uint? EffectiveSerialU32,
    string? PadU32Source,
    string? DigestMd5Hex,
    string? VerifyVerdict,
    bool? RsaVerifyOk,
    string? SignerSubject,
    string? LastEvent);
