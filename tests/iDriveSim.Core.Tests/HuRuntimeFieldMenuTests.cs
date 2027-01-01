using FluentAssertions;
using iDriveSim.Core.Communication;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Home;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Time;
using iDriveSim.Core.Ui;

namespace iDriveSim.Core.Tests;

public class HuRuntimeFieldMenuTests
{
    private static HuRuntime CreateSut()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 12, 10, 11, 28, 0, TimeSpan.Zero));
        var diagnostics = new DiagnosticEventCollector();
        return new HuRuntime(clock, diagnostics, () => diagnostics.NextId());
    }

    [Fact]
    public void Vehicle_tile_opens_the_photographed_root_and_tire_page()
    {
        var runtime = CreateSut();
        runtime.Apply(ControllerAction.Menu);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeHomeTileProvider.VehicleId);

        runtime.Apply(ControllerAction.Press);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.VehicleRoot);
        var root = runtime.ProjectCurrentScreen();
        root!.Title.Should().Be("Mein Fahrzeug");
        root.Items.Select(item => item.Label).Should().ContainInOrder(
            "Fahrzeugeinstellungen",
            "iDrive Einstellungen",
            "Inhalte Hauptmenü",
            "Fahrerprofile",
            "Fahrzeugstatus",
            "Technik erleben");

        while (runtime.State.Navigation.SelectedItemId != "vehicle.status")
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.VehicleStatusTires);
        var tires = runtime.ProjectCurrentScreen();
        tires!.Layout.Should().Be("vehicle-status");
        tires.Title.Should().Be("Reifendruck-Kontrolle");
        tires.Items.Where(item => item.Type == "pressure").Select(item => item.Label)
            .Should().AllBe("2.5");
        tires.Items.Should().Contain(item => item.Label == "Reifeneinstellungen");
        tires.SelectedItemId.Should().Be("vehicle.tires.settings");
    }

    [Fact]
    public void Idrive_settings_open_the_software_version_from_the_photo()
    {
        var runtime = CreateSut();
        runtime.Apply(ControllerAction.Menu);
        for (var i = 0; i < 3; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be("vehicle.idrive");
        runtime.Apply(ControllerAction.Press);
        runtime.ProjectCurrentScreen()!.Items.Select(item => item.Label).Should().Contain(
            "Mobile Geräte", "Sprache:", "Software-Update", "Datenschutz");
        runtime.ProjectCurrentScreen()!.Items.Single(item => item.Id == "vehicle.idrive.language")
            .SecondaryLabel.Should().Be("Deutsch");

        while (runtime.State.Navigation.SelectedItemId != "vehicle.idrive.update")
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.Apply(ControllerAction.Press);
        var version = runtime.ProjectCurrentScreen();
        version!.Title.Should().Be("Aktuelle Version");
        version.Items.Should().Contain(item => item.SecondaryLabel == "VSIM0001");
        version.Items.Should().Contain(item => item.SecondaryLabel == "TT-002.162.001");
        version.Items.Should().Contain(item => item.SecondaryLabel == "MT-002.162.001");
        version.SelectedItemId.Should().Be("vehicle.version.phone");
    }

    [Fact]
    public void Deferred_vehicle_row_opens_a_notice()
    {
        var runtime = CreateSut();
        runtime.Apply(ControllerAction.Menu);
        for (var i = 0; i < 3; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.VehicleSettings);
        runtime.Apply(ControllerAction.Press);
        var notice = runtime.ProjectCurrentScreen();
        notice!.Id.Should().Be(ScreenIds.Notice);
        notice.Title.Should().Be("Außenbeleuchtung");
        notice.Items.Single().Label.Should().Be("nicht simuliert");
    }

    [Fact]
    public void Driver_profile_press_selects_the_radio()
    {
        var runtime = CreateSut();
        OpenVehicle(runtime);
        while (runtime.State.Navigation.SelectedItemId != "vehicle.profiles")
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        var profiles = runtime.ProjectCurrentScreen();
        profiles!.Items.Single(item => item.Id == "vehicle.profile.driver2").Status.Should().Be("active");
        runtime.Apply(ControllerAction.RotateCounterClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be("vehicle.profile.martin");
        runtime.Apply(ControllerAction.Press);
        runtime.ProjectCurrentScreen()!.Items.Single(item => item.Status == "active").Label.Should().Be("MARTIN");
    }

    [Fact]
    public void Messages_tile_shows_the_empty_state()
    {
        var runtime = CreateSut();
        runtime.Apply(ControllerAction.Menu);
        for (var i = 0; i < 4; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.State.Navigation.SelectedItemId.Should().Be(FakeHomeTileProvider.MessagesId);
        runtime.Apply(ControllerAction.Press);
        var screen = runtime.ProjectCurrentScreen();
        screen!.Id.Should().Be(ScreenIds.MessagesEmpty);
        screen.Layout.Should().Be("messages");
        screen.Items.Select(item => item.Label).Should().Contain("0", "Keine Mitteilungen.");
    }

    [Fact]
    public void Dial_pad_collects_digits_and_deletes_the_last_one()
    {
        var runtime = CreateSut();
        runtime.Apply(ControllerAction.Com);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeCommunicationProvider.DialId);
        runtime.Apply(ControllerAction.Press);

        var dial = runtime.ProjectCurrentScreen();
        dial!.Id.Should().Be(ScreenIds.CommunicationDial);
        dial.Layout.Should().Be("dial-pad");
        dial.SelectedItemId.Should().Be("dial.1");
        dial.Subtitle.Should().Be("–");

        runtime.Apply(ControllerAction.Press);
        runtime.ProjectCurrentScreen()!.Subtitle.Should().Be("1");
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be("dial.2");
        runtime.Apply(ControllerAction.Press);
        runtime.ProjectCurrentScreen()!.Subtitle.Should().Be("12");

        while (runtime.State.Navigation.SelectedItemId != "dial.delete")
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.ProjectCurrentScreen()!.Subtitle.Should().Be("1");

        runtime.Apply(ControllerAction.Back);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.Communication);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeCommunicationProvider.DialId);
    }

    [Fact]
    public void Apps_row_opens_audible_bluetooth_spotify_and_youtube()
    {
        var runtime = CreateSut();
        runtime.Apply(ControllerAction.Media);
        while (runtime.State.Navigation.SelectedItemId != FakeMediaSourceProvider.AppsMenuId)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        var apps = runtime.ProjectCurrentScreen();
        apps!.Id.Should().Be(ScreenIds.MediaApps);
        apps.Items.Select(item => item.Label).Should().Equal("Audible", "Bluetooth", "Spotify", "YouTube");
        apps.Items.Single(item => item.Label == "Spotify").Status.Should().Be("active");

        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.AudibleNowPlaying);
        var audible = runtime.ProjectCurrentScreen();
        audible!.Layout.Should().Be("app-shell");
        audible.Title.Should().Be("Audible");
        audible.Items.Select(item => item.Label).Should().Contain(
            "Apps", "Durchsuchen", "Aktuelle Wiedergabe", "Aktionen", "Zurück", "Nächster");
        audible.Items.Select(item => item.Label).Should().NotContain("Zufallswiedergabe");
        audible.Items.Should().Contain(item => item.Type == "track" && item.Label == "Spanisch ganz leicht:");
        audible.Items.Should().Contain(item => item.SecondaryLabel == "Kapitel 32");

        runtime.Apply(ControllerAction.Back);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaApps);
        while (runtime.State.Navigation.SelectedItemId != FakeMediaSourceProvider.YoutubeId)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.YoutubeNowPlaying);
    }

    [Fact]
    public void Audible_shell_shows_the_phone_music_spine_instead_of_the_photo()
    {
        var runtime = CreateSut();
        runtime.ApplyMusicNowPlaying(new NowPlayingInfo(
            "app.music",
            "Handy-Musik",
            Artist: "Kapitel 16",
            TrackTitle: "Erbarmen",
            Album: "Jussi Adler-Olsen",
            Position: "0:34",
            Duration: "11:55",
            Progress: 0.04,
            ArtworkUrl: "/api/phone-graphics/4c98d687ebea40d2"));

        runtime.Apply(ControllerAction.Media);
        while (runtime.State.Navigation.SelectedItemId != FakeMediaSourceProvider.AppsMenuId)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.Apply(ControllerAction.Press);

        var audible = runtime.ProjectCurrentScreen();
        audible!.Id.Should().Be(ScreenIds.AudibleNowPlaying);
        var track = audible.Items.Should().ContainSingle(item => item.Type == "track").Subject;
        track.Label.Should().Be("Erbarmen");
        track.SecondaryLabel.Should().Be("Kapitel 16");
        track.Metadata.Should().ContainKey("artwork")
            .WhoseValue.Should().Be("/api/phone-graphics/4c98d687ebea40d2");
        track.Metadata.Should().ContainKey("position").WhoseValue.Should().Be("0:34");
    }

    [Fact]
    public void Audible_actions_keep_the_field_labels()
    {
        var runtime = CreateSut();
        runtime.Apply(ControllerAction.Media);
        while (runtime.State.Navigation.SelectedItemId != FakeMediaSourceProvider.AppsMenuId)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.Apply(ControllerAction.Press);
        while (runtime.State.Navigation.SelectedItemId != "audible.nav.actions")
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        var actions = runtime.ProjectCurrentScreen();
        actions!.Title.Should().Be("Aktionen");
        actions.Items.Select(item => item.Label).Should().Contain(
            "Skip Backward_morris_minipla",
            "Vorspringen",
            "Lesezeichen",
            "60 Sekunden zurückspulen");
    }

    [Fact]
    public void Back_from_vehicle_returns_to_the_vehicle_tile()
    {
        var runtime = CreateSut();
        OpenVehicle(runtime);
        runtime.Apply(ControllerAction.Back);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.HomeTiles);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeHomeTileProvider.VehicleId);
    }

    private static void OpenVehicle(HuRuntime runtime)
    {
        runtime.Apply(ControllerAction.Menu);
        for (var i = 0; i < 3; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
    }
}
