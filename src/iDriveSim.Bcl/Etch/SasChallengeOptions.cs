namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Optional fixed 16-byte SAS challenge (B3 replay / signature parity). Default: random per stub instance.
/// </summary>
public static class SasChallengeOptions
{
    public const string Env = "IDRIVESIM_SAS_CHALLENGE_HEX";

    public static byte[]? TryResolve()
    {
        var raw = Environment.GetEnvironmentVariable(Env);
        return string.IsNullOrWhiteSpace(raw) ? null : ParseHex(raw);
    }

    public static bool TryParse(string? hex, out byte[] challenge)
    {
        challenge = Array.Empty<byte>();
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        try
        {
            var parsed = ParseHex(hex);
            challenge = parsed;
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    public static byte[] ParseHex(string hex)
    {
        hex = hex.Trim().Replace(" ", "", StringComparison.Ordinal);
        if (hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            hex = hex[2..];
        }

        if (hex.Length != 32 || !IsHex(hex))
        {
            throw new ArgumentException("SAS challenge hex must be exactly 32 hex digits (16 bytes).", nameof(hex));
        }

        var bytes = Convert.FromHexString(hex);
        if (bytes.All(b => b == 0))
        {
            throw new ArgumentException("SAS challenge must be non-zero (phone ignores zeros).", nameof(hex));
        }

        return bytes;
    }

    private static bool IsHex(string s)
    {
        foreach (var c in s)
        {
            if (!Uri.IsHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}