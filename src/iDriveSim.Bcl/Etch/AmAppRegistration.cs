namespace iDriveSim.Bcl.Etch;

/// <summary>
/// One <c>am_registerApp</c> observation. Field 5 stays opaque (not hard-coded as priority).
/// </summary>
public sealed record AmAppRegistration(
    string Name,
    string? Category,
    string? Package,
    int? Field5,
    IReadOnlyDictionary<int, string>? LocalizedNames = null,
    string? IconId = null);

/// <summary>AM app list reconstructed from B3 (Spotify is not among these five).</summary>
public sealed class AmAppCatalog
{
    private readonly List<AmAppRegistration> _apps = [];

    public IReadOnlyList<AmAppRegistration> Apps => _apps;

    /// <summary>
    /// Upsert by package (preferred) or name. Phone re-sends <c>am_registerApp</c>
    /// on reconnect / multi-setResource — naive append duplicates the Media/Radio list.
    /// </summary>
    public void Register(AmAppRegistration app)
    {
        ArgumentNullException.ThrowIfNull(app);
        for (var i = 0; i < _apps.Count; i++)
        {
            var existing = _apps[i];
            var samePackage = !string.IsNullOrEmpty(app.Package)
                && string.Equals(existing.Package, app.Package, StringComparison.Ordinal);
            var sameName = string.Equals(existing.Name, app.Name, StringComparison.OrdinalIgnoreCase);
            if (samePackage || (string.IsNullOrEmpty(app.Package) && sameName))
            {
                if (app.IconId is null && existing.IconId is not null)
                {
                    app = app with { IconId = existing.IconId };
                }

                _apps[i] = app;
                return;
            }
        }

        _apps.Add(app);
    }

    public void SeedB3FieldApps()
    {
        _apps.Clear();
        Register(new("Google", "OnlineServices", "com.google.android.googlequicksearchbox", 745));
        Register(new("Amazon Alexa", "OnlineServices", "com.amazon.dee.app", 782));
        Register(new("Bluetooth", "Multimedia", "com.android.bluetooth", null));
        Register(new("YouTube", "Multimedia", "com.google.android.youtube", 464));
        Register(new(
            "Screen Mirroring",
            "Multimedia",
            "io.bimmergestalt.idriveconnectaddons.screenmirror",
            1500));
    }

    public bool ContainsName(string name) =>
        _apps.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
}
