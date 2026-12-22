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
        "me.pidrive.app",
        "lab.idrive.basic",
        "lab.idrive.console",
    ];

    private static readonly string[] KnownNames =
    [
        "Google",
        "Amazon Alexa",
        "Bluetooth",
        "YouTube",
        "Screen Mirroring",
        "Spotify",
        "PiDrive",
        "iDrive Basic",
        "iDriveLab",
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

        var tokens = ExtractUtf8Strings(msg);
        if (tokens.Count == 0)
        {
            tokens = ExtractPrintableTokens(msg, minLen: 3, maxKeep: 24);
        }
        if (tokens.Count == 0)
        {
            return null;
        }

        string? package = tokens.FirstOrDefault(t =>
            KnownPackages.Any(p => string.Equals(p, t, StringComparison.Ordinal))
            || t.Contains('.', StringComparison.Ordinal) && t.StartsWith("com.", StringComparison.Ordinal)
            || t.StartsWith("io.", StringComparison.Ordinal)
            || t.StartsWith("me.", StringComparison.Ordinal)
            || t.StartsWith("lab.", StringComparison.Ordinal));

        string? name = tokens.FirstOrDefault(t =>
            KnownNames.Any(n => string.Equals(n, t, StringComparison.OrdinalIgnoreCase)));
        // Fallback: title-like tokens only. Reject binary fragments (e.g. "qFy").
        name ??= tokens.FirstOrDefault(IsPlausibleAppName);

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

    private static bool IsPlausibleAppName(string t) =>
        t.Length is >= 4 and <= 40
        && (char.IsUpper(t[0]) || t.StartsWith("iDrive", StringComparison.Ordinal))
        && t.All(c => char.IsLetter(c) || c is ' ' or '-' or '&' or 'Ω')
        && !KnownCategories.Contains(t, StringComparer.Ordinal)
        && !t.Contains('.', StringComparison.Ordinal);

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

    /// <summary>
    /// TC_STRING tokens (type 0x93, compact length 0–31, UTF-8). Names such as
    /// "Radio Ω" are not ASCII, so the printable-byte scan splits them.
    /// </summary>
    private static List<string> ExtractUtf8Strings(ReadOnlySpan<byte> msg)
    {
        var tokens = new List<string>();
        for (var i = 0; i < msg.Length; i++)
        {
            if (msg[i] != EtchCodec.TcString || i + 1 >= msg.Length)
            {
                continue;
            }

            var lengthByte = msg[i + 1];
            if (lengthByte > 31 || i + 2 + lengthByte > msg.Length)
            {
                continue;
            }

            tokens.Add(System.Text.Encoding.UTF8.GetString(msg.Slice(i + 2, lengthByte)));
            i += 1 + lengthByte;
        }

        return tokens;
    }
}
