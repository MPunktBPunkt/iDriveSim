using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Runtime;

namespace iDriveSim.Core.Ui;

/// <summary>Cursor and radio state the photographed menus read while projecting.</summary>
public sealed record FieldMenuContext(
    string DialedNumber,
    string DriverProfileId,
    string TileContentId,
    string? NoticeTitle,
    string? AppsCheckId);

public sealed record FieldMenuItem(
    string Id,
    string Label,
    string Type = "menu",
    bool Selectable = true,
    string? Icon = null,
    string? ChildScreenId = null,
    string? SecondaryLabel = null,
    IReadOnlyDictionary<string, string>? Metadata = null);

public sealed record FieldMenuScreen(
    string Id,
    string Title,
    string Layout,
    string EvidenceFile,
    string EvidenceNotes,
    string? DefaultItemId,
    IReadOnlyList<FieldMenuItem> Items);

/// <summary>
/// Photographed F20 menus from <c>Pictures/</c>. Lists are the screens; interiors the
/// catalog marks as deferred open <see cref="ScreenIds.Notice"/>.
/// </summary>
public static class FieldMenuCatalog
{
    public const string SpotifyRowId = FakeMediaSourceProvider.SpotifyId;

    private static readonly IReadOnlyDictionary<string, FieldMenuScreen> Screens = Build();

    public static bool TryGet(string? screenId, out FieldMenuScreen screen)
    {
        if (screenId is not null && Screens.TryGetValue(screenId, out var found))
        {
            screen = found;
            return true;
        }

        screen = null!;
        return false;
    }

    public static ScreenModel Project(
        FieldMenuScreen screen,
        string? selectedId,
        string? parentScreenId,
        FieldMenuContext context)
    {
        ArgumentNullException.ThrowIfNull(screen);
        ArgumentNullException.ThrowIfNull(context);

        var items = screen.Items.Select(item => ToMenuItem(screen, item, context)).ToList();
        var selected = selectedId;
        if (selected is null || items.All(item => item.Id != selected))
        {
            selected = screen.DefaultItemId
                ?? items.FirstOrDefault(item => item.Selectable)?.Id;
        }

        var title = screen.Id == ScreenIds.Notice && !string.IsNullOrWhiteSpace(context.NoticeTitle)
            ? context.NoticeTitle!
            : screen.Title;
        string? subtitle = screen.Id switch
        {
            ScreenIds.CommunicationDial => string.IsNullOrEmpty(context.DialedNumber)
                ? "–"
                : context.DialedNumber,
            ScreenIds.VehicleStatusTires =>
                "Reifendruck-Kontrolle aktiv. Sollwerte siehe Fülldruckschild.",
            _ => null
        };

        return new ScreenModel(
            Id: screen.Id,
            Title: title,
            Layout: screen.Layout,
            ParentScreenId: parentScreenId,
            Items: items,
            SelectedItemId: selected,
            Subtitle: subtitle,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: EvidenceMetadata.Field(screen.EvidenceFile, notes: screen.EvidenceNotes));
    }

    private static MenuItem ToMenuItem(FieldMenuScreen screen, FieldMenuItem item, FieldMenuContext context)
    {
        string? status = null;
        if (item.Type == "radio")
        {
            var chosen = screen.Id == ScreenIds.VehicleDriverProfiles
                ? context.DriverProfileId
                : context.TileContentId;
            if (item.Id == chosen)
            {
                status = "active";
            }
        }
        else if (screen.Id == ScreenIds.MediaApps)
        {
            var mark = string.IsNullOrEmpty(context.AppsCheckId) ? SpotifyRowId : context.AppsCheckId;
            if (item.Id == mark)
            {
                status = "active";
            }
        }

        return new MenuItem(
            item.Id,
            item.Label,
            item.Type,
            true,
            item.Selectable,
            Status: status,
            Icon: item.Icon,
            SecondaryLabel: item.SecondaryLabel,
            Metadata: item.Metadata,
            Evidence: EvidenceMetadata.Field(screen.EvidenceFile, notes: screen.EvidenceNotes));
    }

    private static FieldMenuItem Row(string id, string label, string? child = null, string? icon = null) =>
        new(id, label, ChildScreenId: child, Icon: icon);

    private static FieldMenuItem Stub(string id, string label) => Row(id, label);

    private static Dictionary<string, FieldMenuScreen> Build()
    {
        var screens = new List<FieldMenuScreen>
        {
            List(
                ScreenIds.VehicleRoot,
                "Mein Fahrzeug",
                "Pictures/mein-fahrzeug-root-menue.jpg",
                "Mein Fahrzeug, sechs Einträge plus Fahrinfo und Betriebsanleitung",
                "vehicle.settings",
                [
                    Row("vehicle.settings", "Fahrzeugeinstellungen", ScreenIds.VehicleSettings),
                    Row("vehicle.idrive", "iDrive Einstellungen", ScreenIds.VehicleIdriveSettings),
                    Row("vehicle.tiles", "Inhalte Hauptmenü", ScreenIds.VehicleHomeTileContent),
                    Row("vehicle.profiles", "Fahrerprofile", ScreenIds.VehicleDriverProfiles),
                    Row("vehicle.status", "Fahrzeugstatus", ScreenIds.VehicleStatusTires),
                    Row("vehicle.tech", "Technik erleben", ScreenIds.VehicleTechDemo),
                    Row("vehicle.trip", "Fahrinfo", ScreenIds.VehicleTripComputer),
                    Row("vehicle.manual", "Betriebsanleitung", ScreenIds.VehicleManual)
                ]),
            List(
                ScreenIds.VehicleSettings,
                "Fahrzeugeinstellungen",
                "Pictures/fahrzeugeinstellungen-liste.jpg",
                "Außenbeleuchtung bis Fahrzeugortung; Innenseiten nicht simuliert",
                "vehicle.settings.lights",
                [
                    Stub("vehicle.settings.lights", "Außenbeleuchtung"),
                    Stub("vehicle.settings.doors", "Türen/Schlüssel"),
                    Stub("vehicle.settings.speed", "Geschwindigkeitswarnung"),
                    Stub("vehicle.settings.mode", "Fahrmodus"),
                    Stub("vehicle.settings.locate", "Fahrzeugortung")
                ]),
            List(
                ScreenIds.VehicleIdriveSettings,
                "iDrive Einstellungen",
                "Pictures/idrive-einstellungen-mobile-geraete.jpg",
                "Mobile Geräte bis Datenschutz; Software-Update öffnet die Version",
                "vehicle.idrive.devices",
                [
                    Row("vehicle.idrive.devices", "Mobile Geräte", ScreenIds.MediaDevices, "devices"),
                    new("vehicle.idrive.language", "Sprache:", SecondaryLabel: "Deutsch"),
                    Stub("vehicle.idrive.display", "Control Display"),
                    Stub("vehicle.idrive.clock", "Datum und Uhrzeit"),
                    Stub("vehicle.idrive.units", "Einheiten"),
                    Stub("vehicle.idrive.sound", "Klang"),
                    Stub("vehicle.idrive.messages", "Mitteilungen"),
                    Stub("vehicle.idrive.hints", "Hinweisfenster"),
                    Row("vehicle.idrive.update", "Software-Update", ScreenIds.VehicleSoftwareUpdate),
                    Stub("vehicle.idrive.first", "Erste Schritte"),
                    Stub("vehicle.idrive.privacy", "Datenschutz")
                ]),
            List(
                ScreenIds.VehicleSoftwareUpdate,
                "Software-Update",
                "Pictures/software-update-menue.jpg",
                "Aktuelle Version zeigen öffnet VIN und TT/MT",
                "vehicle.update.show",
                [
                    Row("vehicle.update.show", "Aktuelle Version zeigen", ScreenIds.VehicleSoftwareVersion),
                    Stub("vehicle.update.run", "Software aktualisieren"),
                    Stub("vehicle.update.restore", "Software wiederherstellen")
                ]),
            List(
                ScreenIds.VehicleSoftwareVersion,
                "Aktuelle Version",
                "Pictures/software-update-aktuelle-version.jpg",
                "Fzg.-ID VSIM0001, Telefon TT-002.162.001, Media MT-002.162.001",
                "vehicle.version.phone",
                [
                    new("vehicle.version.vin", "Fzg.-ID (VIN):", Type: "value", SecondaryLabel: "VSIM0001"),
                    new("vehicle.version.phone", "Telefon:", Type: "value", SecondaryLabel: "TT-002.162.001"),
                    new("vehicle.version.media", "Media:", Type: "value", SecondaryLabel: "MT-002.162.001")
                ]),
            List(
                ScreenIds.VehicleHomeTileContent,
                "Inhalte Hauptmenü",
                "Pictures/inhalte-hauptmenue-mein-fahrzeug.jpg",
                "Radio-Buttons der Mein-Fahrzeug-Kachel",
                "vehicle.tile.simple",
                [
                    new("vehicle.tile.heading", "Mein Fahrzeug", Type: "section", Selectable: false),
                    new("vehicle.tile.simple", "Bordcomputer einfach", Type: "radio"),
                    new("vehicle.tile.computer", "Bordcomputer", Type: "radio"),
                    new("vehicle.tile.style", "Fahrstilanalyse", Type: "radio")
                ]),
            List(
                ScreenIds.VehicleDriverProfiles,
                "Fahrerprofile",
                "Pictures/fahrerprofile-liste.jpg",
                "MARTIN, BMW Fahrer 2/3, Gast; Profil 2 ist gewählt",
                "vehicle.profile.driver2",
                [
                    new(
                        "vehicle.profile.hint",
                        "Fahrerprofil wählen und es dem aktiven Fahrzeugschlüssel zuordnen",
                        Type: "section",
                        Selectable: false),
                    new("vehicle.profile.martin", "MARTIN", Type: "radio"),
                    new("vehicle.profile.driver2", "BMW Fahrer 2", Type: "radio"),
                    new("vehicle.profile.driver3", "BMW Fahrer 3", Type: "radio"),
                    new("vehicle.profile.guest", "Einfach losfahren (Gast)", Type: "radio")
                ]),
            new(
                ScreenIds.VehicleStatusTires,
                "Reifendruck-Kontrolle",
                "vehicle-status",
                "Pictures/fahrzeugstatus-reifendruck.jpg",
                "Icon-Rail und 2,5 bar, Fokus Reifeneinstellungen",
                "vehicle.tires.settings",
                [
                    new(
                        "vehicle.tires.caption",
                        "Reifendruck-Kontrolle aktiv. Sollwerte siehe Fülldruckschild.",
                        Type: "section",
                        Selectable: false),
                    new("vehicle.tires.fl", "2.5", Type: "pressure", Selectable: false, Metadata: Corner("vorne links")),
                    new("vehicle.tires.fr", "2.5", Type: "pressure", Selectable: false, Metadata: Corner("vorne rechts")),
                    new("vehicle.tires.rl", "2.5", Type: "pressure", Selectable: false, Metadata: Corner("hinten links")),
                    new("vehicle.tires.rr", "2.5", Type: "pressure", Selectable: false, Metadata: Corner("hinten rechts")),
                    new("vehicle.tires.rail.pressure", "Reifendruck", Type: "rail", Icon: "tire"),
                    new("vehicle.tires.rail.oil", "Ölstand", Type: "rail", Icon: "oil"),
                    new("vehicle.tires.rail.check", "Check-Control", Type: "rail", Icon: "warning"),
                    new("vehicle.tires.rail.car", "Fahrzeug", Type: "rail", Icon: "car"),
                    new("vehicle.tires.rail.service", "Service", Type: "rail", Icon: "wrench"),
                    new("vehicle.tires.settings", "Reifeneinstellungen", Type: "menu", Icon: "customize")
                ]),
            List(
                ScreenIds.VehicleTechDemo,
                "Technik erleben",
                "Pictures/technik-erleben-liste.jpg",
                "EfficientDynamics, Fahrstilanalyse, Sportanzeigen",
                "vehicle.tech.dynamics",
                [
                    Stub("vehicle.tech.dynamics", "EfficientDynamics"),
                    Stub("vehicle.tech.style", "Fahrstilanalyse"),
                    Stub("vehicle.tech.sport", "Sportanzeigen")
                ]),
            List(
                ScreenIds.VehicleTripComputer,
                "Fahrinfo",
                "Pictures/fahrinfo-bordcomputer-menue.jpg",
                "Bordcomputer und Reise-Bordcomputer",
                "vehicle.trip.board",
                [
                    Stub("vehicle.trip.board", "Bordcomputer"),
                    Stub("vehicle.trip.journey", "Reise-Bordcomputer")
                ]),
            List(
                ScreenIds.VehicleManual,
                "Betriebsanleitung",
                "Pictures/betriebsanleitung-menue.jpg",
                "Kurzanleitung, Bildsuche, Stichwortsuche",
                "vehicle.manual.quick",
                [
                    Stub("vehicle.manual.quick", "Kurzanleitung"),
                    Stub("vehicle.manual.pictures", "Bildsuche"),
                    Stub("vehicle.manual.keywords", "Stichwortsuche")
                ]),
            new(
                ScreenIds.CommunicationDial,
                "Nummer wählen",
                "dial-pad",
                "Pictures/kommunikation-nummer-waehlen.jpg",
                "Radial-Tastatur und rechte Kurzwahlliste",
                "dial.1",
                DialKeys()),
            new(
                ScreenIds.MessagesEmpty,
                "Mitteilungen",
                "messages",
                "Pictures/mitteilungen-keine.jpg",
                "Leere Mitteilungen",
                null,
                [
                    new("messages.hero", "0", Type: "hero", Selectable: false),
                    new("messages.none", "Keine Mitteilungen.", Type: "note", Selectable: false)
                ]),
            List(
                ScreenIds.MediaApps,
                "Apps",
                "Pictures/media-apps-liste.jpg",
                "Audible, Bluetooth, Spotify, YouTube",
                FakeMediaSourceProvider.AudibleId,
                [
                    Row(FakeMediaSourceProvider.AudibleId, "Audible", ScreenIds.AudibleNowPlaying, "audible"),
                    Row(FakeMediaSourceProvider.BluetoothId, "Bluetooth", ScreenIds.BluetoothMedia, "bluetooth"),
                    Row(FakeMediaSourceProvider.SpotifyId, "Spotify", ScreenIds.SpotifyNowPlaying, "spotify"),
                    Row(FakeMediaSourceProvider.YoutubeId, "YouTube", ScreenIds.YoutubeNowPlaying, "youtube")
                ]),
            List(
                ScreenIds.AudibleApps,
                "Audible",
                "Pictures/audible-apps-menue.jpg",
                "Textmenü ohne Zufallswiedergabe",
                "audible.menu.apps",
                [
                    Row("audible.menu.apps", "Apps", ScreenIds.MediaApps, "apps"),
                    Row("audible.menu.browse", "Durchsuchen", ScreenIds.AudibleBrowse, "search"),
                    Row("audible.menu.now", "Aktuelle Wiedergabe", ScreenIds.AudibleNowPlaying, "note"),
                    Row("audible.menu.actions", "Aktionen", ScreenIds.AudibleActions, "broadcast"),
                    new("audible.menu.prev", "Zurück", Type: "action", Icon: "skip-back"),
                    new("audible.menu.next", "Nächster", Type: "action", Icon: "skip-forward")
                ]),
            List(
                ScreenIds.AudibleBrowse,
                "Durchsuchen",
                "Pictures/audible-apps-menue.jpg",
                "Audible-Suche ohne eigenes Foto",
                "audible.browse.stub",
                [
                    new("audible.browse.stub", "nicht simuliert", Type: "value")
                ]),
            List(
                ScreenIds.AudibleActions,
                "Aktionen",
                "Pictures/audible-aktionen-menue.jpg",
                "Rohlabel Skip Backward plus Spur-Sprünge",
                "audible.action.back30",
                [
                    new("audible.action.back30", "Skip Backward_morris_minipla", Type: "action"),
                    new("audible.action.forward", "Vorspringen", Type: "action"),
                    new("audible.action.bookmark", "Lesezeichen", Type: "action"),
                    new("audible.action.back60", "60 Sekunden zurückspulen", Type: "action"),
                    new("audible.action.back10", "10 Sekunden zurückspulen", Type: "action"),
                    new("audible.action.forward10", "10 Sekunden vorspulen", Type: "action")
                ]),
            List(
                ScreenIds.Notice,
                "Hinweis",
                "Pictures/mein-fahrzeug-root-menue.jpg",
                "Zurückgestellte Innenseite",
                "screen.notice.text",
                [
                    new("screen.notice.text", "nicht simuliert", Type: "value")
                ])
        };

        return screens.ToDictionary(screen => screen.Id, StringComparer.Ordinal);
    }

    private static FieldMenuScreen List(
        string id,
        string title,
        string file,
        string notes,
        string? defaultItemId,
        IReadOnlyList<FieldMenuItem> items) =>
        new(id, title, "list", file, notes, defaultItemId, items);

    private static Dictionary<string, string> Corner(string place) =>
        new() { ["corner"] = place, ["unit"] = "bar" };

    private static IReadOnlyList<FieldMenuItem> DialKeys()
    {
        var keys = new List<FieldMenuItem>();
        for (var digit = 1; digit <= 9; digit++)
        {
            keys.Add(Key($"dial.{digit}", digit.ToString(), digit.ToString()));
        }

        keys.Add(Key("dial.star", "*", "*"));
        keys.Add(Key("dial.0", "0", "0"));
        keys.Add(Key("dial.hash", "#", "#"));
        keys.Add(Key("dial.plus", "+", "+"));
        keys.Add(new("dial.call", "Anrufen", Type: "key", Icon: "phone"));
        keys.Add(new("dial.delete", "Löschen", Type: "key", Icon: "back"));
        keys.Add(new("dial.recent.1", "01", Type: "key", Metadata: new Dictionary<string, string> { ["insert"] = "01" }));
        keys.Add(new("dial.recent.2", "08.", Type: "key", Metadata: new Dictionary<string, string> { ["insert"] = "08" }));
        keys.Add(new("dial.recent.3", "08.", Type: "key", Metadata: new Dictionary<string, string> { ["insert"] = "08" }));
        keys.Add(new("dial.recent.4", "08.", Type: "key", Metadata: new Dictionary<string, string> { ["insert"] = "08" }));
        return keys;
    }

    private static FieldMenuItem Key(string id, string label, string digit) =>
        new(id, label, Type: "key", Metadata: new Dictionary<string, string> { ["digit"] = digit });
}
