using System.Reflection;
using System.Text.Json;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// Field F20 <c>_result_rhmi_getCapabilities</c> map from B3 Gate B
/// (~176 flags / wrapped ≈ 5306 B). Replaces the lab 12-key stub to stop
/// AAIdrive Etch CLOSE/re-OPEN storms.
/// </summary>
public static class FieldCapabilities
{
    public const string EmbeddedResourceName = "iDriveSim.Bcl.Etch.field_capabilities.json";
    public const string EmbeddedWireResourceName = "iDriveSim.Bcl.Etch.field_rhmi_getCapabilities_result.bin";
    public const int FieldWireWrappedSize = 5306;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static IReadOnlyDictionary<string, string>? _cached;
    private static byte[]? _wireTemplate;

    public static IReadOnlyDictionary<string, string> Load(string? fixtureRoot = null)
    {
        if (_cached is not null)
        {
            return _cached;
        }

        var json = TryReadEmbedded()
                   ?? TryReadFile(fixtureRoot)
                   ?? throw new FileNotFoundException(
                       "Field capabilities not found (embedded resource or fixtures/b3_gateb_20261121/rhmi/field_capabilities.json).");

        var map = JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonOptions)
                  ?? throw new InvalidOperationException("Failed to parse Field capabilities JSON.");
        _cached = map;
        return map;
    }

    public static bool TryLoad(out IReadOnlyDictionary<string, string> caps, string? fixtureRoot = null)
    {
        try
        {
            caps = Load(fixtureRoot);
            return true;
        }
        catch
        {
            caps = EtchSasStub.LabCapabilities;
            return false;
        }
    }

    public static void ClearCache()
    {
        _cached = null;
        _wireTemplate = null;
    }

    /// <summary>B3 field capture Etch message (5306 B wrapped), with fresh reply/msg ids.</summary>
    public static bool TryBuildWireReply(long inReplyTo, long msgId, out byte[] reply, string? fixtureRoot = null)
    {
        reply = [];
        var template = LoadWireTemplate(fixtureRoot);
        if (template is null)
        {
            return false;
        }

        var copy = (byte[])template.Clone();
        if (!EtchCodec.TryReplaceIntFieldInPlace(copy, EtchHashes.InReplyTo, inReplyTo, forceI64: true)
            || !EtchCodec.TryReplaceIntFieldInPlace(copy, EtchHashes.MessageId, msgId, forceI64: true))
        {
            return false;
        }

        reply = copy;
        return true;
    }

    private static byte[]? LoadWireTemplate(string? fixtureRoot)
    {
        if (_wireTemplate is not null)
        {
            return _wireTemplate;
        }

        var embedded = TryReadEmbeddedBytes(EmbeddedWireResourceName);
        if (embedded is not null)
        {
            _wireTemplate = embedded;
            return _wireTemplate;
        }

        try
        {
            var root = fixtureRoot ?? B3GoldenFixture.ResolveRoot();
            var path = Path.Combine(root, "rhmi", "field_rhmi_getCapabilities_result.bin");
            if (File.Exists(path))
            {
                _wireTemplate = File.ReadAllBytes(path);
                return _wireTemplate;
            }
        }
        catch (DirectoryNotFoundException)
        {
        }

        return null;
    }

    private static string? TryReadEmbedded()
    {
        var asm = typeof(FieldCapabilities).Assembly;
        using var stream = asm.GetManifestResourceStream(EmbeddedResourceName);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static byte[]? TryReadEmbeddedBytes(string resourceName)
    {
        var asm = typeof(FieldCapabilities).Assembly;
        using var stream = asm.GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            return null;
        }

        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        return ms.ToArray();
    }

    private static string? TryReadFile(string? fixtureRoot)
    {
        string? root = fixtureRoot;
        if (root is null)
        {
            try
            {
                root = B3GoldenFixture.ResolveRoot();
            }
            catch (DirectoryNotFoundException)
            {
                return null;
            }
        }

        var path = Path.Combine(root, "rhmi", "field_capabilities.json");
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }
}

/// <summary>Which capability map the lab HU returns for <c>rhmi_getCapabilities</c>.</summary>
public enum RhmiCapabilitiesSource
{
    /// <summary>Small 12-key lab map (~315 B) — causes AAIdrive re-login storm.</summary>
    LabStub = 0,

    /// <summary>B3 Field map (~176 keys / ~5306 B wrapped). Default for listen.</summary>
    FieldB3 = 1,
}
