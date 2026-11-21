namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Best-effort decode of phone <c>am_registerApp</c> (B3 Field: name / category / package).
/// Full Etch struct parse remains Partial — uses printable tokens + known package patterns.
/// </summary>
public static class AmRegisterAppDecoder
{
    private static readonly string[] KnownPackages =
    [
        "com.google.android.googlequicksearchbox",
        "com.amazon.dee.app",
        "com.android.bluetooth",
        "com.google.android.youtube",
        "io.bimmergestalt.idriveconnectaddons.screenmirror",
        "me.hufman.androidautoidrive.music",
    ];

    private static readonly string[] KnownNames =
    [
        "Google",
        "Amazon Alexa",
        "Bluetooth",
        "YouTube",
        "Screen Mirroring",
        "Spotify",
    ];

    private static readonly string[] KnownCategories =
    [
        "OnlineServices",
        "Multimedia",
        "Radio",
        "Navigation",
    ];

    public static AmAppRegistration? TryDecode(ReadOnlySpan<byte> msg)
    {
        if (EtchCodec.TryExtractTypeHash(msg) != EtchHashes.AmRegisterApp)
        {
            return null;
        }

        var tokens = ExtractPrintableTokens(msg, minLen: 3, maxKeep: 24);
        if (tokens.Count == 0)
        {
            return null;
        }

        string? package = tokens.FirstOrDefault(t =>
            KnownPackages.Any(p => string.Equals(p, t, StringComparison.Ordinal))
            || t.Contains('.', StringComparison.Ordinal) && t.StartsWith("com.", StringComparison.Ordinal)
            || t.StartsWith("io.", StringComparison.Ordinal)
            || t.StartsWith("me.", StringComparison.Ordinal));

        string? name = tokens.FirstOrDefault(t =>
            KnownNames.Any(n => string.Equals(n, t, StringComparison.OrdinalIgnoreCase)));
        name ??= tokens.FirstOrDefault(t =>
            t.Length is >= 3 and <= 40
            && t.Any(char.IsLetter)
            && !t.Contains('.', StringComparison.Ordinal)
            && !KnownCategories.Contains(t, StringComparer.Ordinal));

        string? category = tokens.FirstOrDefault(t =>
            KnownCategories.Any(c => string.Equals(c, t, StringComparison.Ordinal)));

        if (name is null && package is null)
        {
            return null;
        }

        return new AmAppRegistration(
            Name: name ?? package ?? "unknown",
            Category: category,
            Package: package,
            Field5: null);
    }

    private static List<string> ExtractPrintableTokens(ReadOnlySpan<byte> msg, int minLen, int maxKeep)
    {
        var tokens = new List<string>();
        var cur = new System.Text.StringBuilder();
        foreach (var b in msg)
        {
            if (b is >= 32 and < 127)
            {
                cur.Append((char)b);
                continue;
            }

            if (cur.Length >= minLen)
            {
                tokens.Add(cur.ToString());
                if (tokens.Count >= maxKeep)
                {
                    return tokens;
                }
            }

            cur.Clear();
        }

        if (cur.Length >= minLen && tokens.Count < maxKeep)
        {
            tokens.Add(cur.ToString());
        }

        return tokens;
    }
}
