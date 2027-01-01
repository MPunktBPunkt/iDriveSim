using System.Reflection;
using System.Text;

namespace iDriveSim.Bcl.Etch;

/// <summary>
/// AAIdrive music DESCRIPTION (<c>ui_description_multimedia_v3.xml</c>, MD5
/// <see cref="MusicRhmiSpine.DescriptionMd5Hex"/>). The phone treats it as a cache
/// hit, so the layout is not uploaded again. Toolbar labels and page lists still
/// arrive as <c>rhmi_setData</c>.
/// </summary>
public static class MusicLayoutSeed
{
    public const string EmbeddedResourceName = "iDriveSim.Bcl.Etch.ui_description_multimedia_v3.xml";

    private static IReadOnlyList<RhmiParsedApp>? _apps;

    public static string? ReadXml() => ReadEmbedded();

    public static IReadOnlyList<RhmiParsedApp> Load()
    {
        if (_apps is not null)
        {
            return _apps;
        }

        var xml = ReadEmbedded();
        if (xml is null || !RhmiDescription.TryParse(xml, out var parsed))
        {
            _apps = [];
            return _apps;
        }

        _apps = parsed.Where(app => app.ApplicationType == "Multimedia").ToArray();
        return _apps;
    }

    private static string? ReadEmbedded()
    {
        var asm = typeof(MusicLayoutSeed).Assembly;
        using var stream = asm.GetManifestResourceStream(EmbeddedResourceName);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
