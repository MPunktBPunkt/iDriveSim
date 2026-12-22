using FluentAssertions;
using iDriveSim.Core.Communication;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;
using iDriveSim.Core.Home;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Time;
using iDriveSim.Core.Ui;

namespace iDriveSim.Core.Tests;

public class HuRuntimeMediaSourcesTests
{
    private static (HuRuntime Runtime, DiagnosticEventCollector Diagnostics, FakeClock Clock) CreateSut()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 19, 14, 52, 0, TimeSpan.Zero));
        var diagnostics = new DiagnosticEventCollector();
        var runtime = new HuRuntime(clock, diagnostics, () => diagnostics.NextId());
        return (runtime, diagnostics, clock);
    }

    [Fact]
    public void Initial_state_projects_lab_media_list_with_fm_active_and_selected()
    {
        var (runtime, _, _) = CreateSut();
        var state = runtime.State;
        var screen = runtime.ProjectMediaSources();

        state.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaSources);
        state.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);
        state.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.FmId);

        state.Media.Sources.Select(s => s.Label).Should().Equal(
            "FM", "AM", "CD", "BT-Analyzer-Phone", "OnePlus 7T",
            "Klang", "Mobile Geräte verwalten", "Menü anpassen", "Apps");

        screen.Id.Should().Be(ScreenIds.MediaSources);
        screen.Items.Should().HaveCount(9);
        screen.SelectedItemId.Should().Be(FakeMediaSourceProvider.FmId);
        screen.Items.Single(i => i.Id == FakeMediaSourceProvider.FmId).Status.Should().Be("active");
        screen.Items.Where(i => i.Status == "active").Should().ContainSingle();
        screen.Items.Count(i => i.Type == "menu").Should().Be(4);
    }

    [Fact]
    public void RotateClockwise_moves_selection_fm_to_am_keeps_active_fm()
    {
        var (runtime, diagnostics, _) = CreateSut();

        runtime.Apply(ControllerAction.RotateClockwise);

        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.AmId);
        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);

        var screen = runtime.ProjectMediaSources();
        screen.SelectedItemId.Should().Be(FakeMediaSourceProvider.AmId);
        screen.Items.Single(i => i.Id == FakeMediaSourceProvider.FmId).Status.Should().Be("active");
        screen.Items.Single(i => i.Id == FakeMediaSourceProvider.AmId).Status.Should().BeNull();

        var events = diagnostics.Snapshot();
        events.Should().Contain(e => e.EventType == "controller-action" && e.Trigger == nameof(ControllerAction.RotateClockwise));
        events.Should().Contain(e =>
            e.EventType == "selection-changed"
            && e.StateBefore == FakeMediaSourceProvider.FmId
            && e.StateAfter == FakeMediaSourceProvider.AmId);
    }

    [Fact]
    public void RotateCounterClockwise_from_fm_clamps_at_first_selectable()
    {
        var (runtime, diagnostics, _) = CreateSut();
        // FM is first; counter-clockwise clamps.
        runtime.Apply(ControllerAction.RotateCounterClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.FmId);
        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);

        diagnostics.Snapshot().Should().Contain(e =>
            e.EventType == "selection-unchanged" && e.Reason == "Clamped at list edge");
    }

    [Fact]
    public void RotateClockwise_sequence_reaches_customize_menu_then_clamps()
    {
        var (runtime, _, _) = CreateSut();

        // FM → AM → CD → BT-Analyzer-Phone → OnePlus 12 → Klang → Geräte → Menü anpassen → Apps → clamp
        for (var i = 0; i < 7; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.CustomizeMenuId);

        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.AppsMenuId);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.AppsMenuId);
        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);
    }

    [Fact]
    public void Dynamic_source_is_projected_and_selectable_without_projector_change()
    {
        var (runtime, _, _) = CreateSut();
        var extra = new MediaSource(
            "source.test-extra",
            "Test Extra",
            "usb",
            "source",
            Evidence: EvidenceMetadata.Field("test"));

        runtime.AddMediaSource(extra);

        // Move selection to appended end (lab list length 9 → index 9)
        for (var i = 0; i < 9; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.State.Navigation.SelectedItemId.Should().Be("source.test-extra");
        var screen = runtime.ProjectMediaSources();
        screen.Items.Should().Contain(i => i.Id == "source.test-extra" && i.Label == "Test Extra");
        screen.SelectedItemId.Should().Be("source.test-extra");
        screen.Items.Should().HaveCount(10);
    }

    [Fact]
    public void Diagnostic_events_have_timestamp_type_source_and_preserve_order()
    {
        var (runtime, diagnostics, clock) = CreateSut();

        runtime.Apply(ControllerAction.RotateClockwise);
        clock.Advance(TimeSpan.FromMilliseconds(10));
        runtime.Apply(ControllerAction.RotateClockwise);

        var events = diagnostics.Snapshot();
        events.Should().NotBeEmpty();
        events.Should().OnlyContain(e =>
            !string.IsNullOrWhiteSpace(e.Id)
            && e.Timestamp != default
            && !string.IsNullOrWhiteSpace(e.EventType)
            && !string.IsNullOrWhiteSpace(e.Source));

        var selectionEvents = events.Where(e => e.EventType == "selection-changed").ToList();
        selectionEvents.Should().HaveCount(2);
        selectionEvents[0].StateBefore.Should().Be(FakeMediaSourceProvider.FmId);
        selectionEvents[0].StateAfter.Should().Be(FakeMediaSourceProvider.AmId);
        selectionEvents[1].StateBefore.Should().Be(FakeMediaSourceProvider.AmId);
        selectionEvents[1].StateAfter.Should().Be(FakeMediaSourceProvider.CdId);

        // controller-action precedes selection-changed for each Apply
        var eventList = events.ToList();
        var firstActionIndex = eventList.FindIndex(e => e.EventType == "controller-action");
        var firstSelectionIndex = eventList.FindIndex(e => e.EventType == "selection-changed");
        firstActionIndex.Should().BeLessThan(firstSelectionIndex);
    }

    [Fact]
    public void Active_source_and_selection_remain_independent()
    {
        var (runtime, _, _) = CreateSut();
        runtime.Apply(ControllerAction.RotateClockwise);

        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.FmId);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.AmId);

        var screen = runtime.ProjectMediaSources();
        screen.Items.Single(i => i.Status == "active").Id.Should().Be(FakeMediaSourceProvider.FmId);
        screen.SelectedItemId.Should().Be(FakeMediaSourceProvider.AmId);
    }

    [Fact]
    public void Rotate_skips_non_selectable_entries()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var diagnostics = new DiagnosticEventCollector();
        var sources = new List<MediaSource>
        {
            new("source.a", "A", "radio", "source"),
            new("source.b", "B", "radio", "source", Selectable: false),
            new("source.c", "C", "radio", "source")
        };
        var initial = new HuRuntimeState(
            clock.UtcNow,
            NavigationState.ForMediaSources("source.a", 0),
            new MediaState(sources, ActiveSourceId: "source.a"),
            new CommunicationState(FakeCommunicationProvider.CreateDefaultItems()),
            new HomeState(FakeHomeTileProvider.CreateDefaultTiles()));
        var runtime = new HuRuntime(clock, diagnostics, () => diagnostics.NextId(), initial);

        runtime.Apply(ControllerAction.RotateClockwise);

        runtime.State.Navigation.SelectedItemId.Should().Be("source.c");
    }

    [Fact]
    public void Evidence_status_field_is_available_for_photo_backed_sources()
    {
        var sources = FakeMediaSourceProvider.CreateDefaultSources();
        sources.Should().OnlyContain(s => s.Evidence != null);
        sources.Select(s => s.Evidence!.Status).Should().OnlyContain(s => s == EvidenceStatus.Field);
    }

    [Fact]
    public void Aaidrive_connected_catalog_matches_field_photo_scroll_and_lab_footer()
    {
        var sources = FakeMediaSourceProvider.CreateAaidriveConnectedSources();
        // FIELD frame: CD → OnePlus 12 → Screen Mirroring → Bluetooth → Spotify → YouTube
        var fromCd = sources.SkipWhile(s => s.Id != FakeMediaSourceProvider.CdId).Take(6)
            .Select(s => s.Label).ToList();
        fromCd.Should().Equal(
            "CD", "OnePlus 12", "Screen Mirroring", "Bluetooth", "Spotify", "YouTube");
        sources.Select(s => s.Id).Should().Contain(FakeMediaSourceProvider.CustomizeMenuId);
        sources.Should().OnlyContain(s => s.Evidence!.Status == EvidenceStatus.Field);
    }

    [Fact]
    public void AaidriveConnected_action_swaps_media_catalog_to_field_overlay()
    {
        var (runtime, diagnostics, _) = CreateSut();
        runtime.Apply(ControllerAction.AaidriveConnected);

        runtime.State.Media.AaidriveConnected.Should().BeTrue();
        runtime.State.Media.Sources.Select(s => s.Label).Should().Contain(
            "Screen Mirroring", "Bluetooth", "Spotify", "YouTube");
        diagnostics.Snapshot().Should().Contain(e => e.EventType == "aaidrive-catalog");

        runtime.Apply(ControllerAction.Media);
        // Scroll to Screen Mirroring (FM AM CD OnePlus = 4 steps)
        for (var i = 0; i < 4; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.ScreenMirroringId);
        runtime.ProjectCurrentScreen()!.Items.Should().Contain(i => i.Label == "Spotify");

        runtime.Apply(ControllerAction.AaidriveDisconnected);
        runtime.State.Media.AaidriveConnected.Should().BeFalse();
        runtime.State.Media.Sources.Select(s => s.Label).Should().NotContain("Spotify");
    }

    [Fact]
    public void Press_Handy_Musik_opens_the_spotify_shell_with_the_phone_cover()
    {
        var (runtime, _, _) = CreateSut();
        const string cover = "/api/phone-graphics/0123456789abcdef";
        runtime.ApplyPhoneSession(new PhoneMediaSession(
            "session",
            "test",
            "Authenticated",
            "VALID",
            1,
            [],
            1,
            1,
            15,
            1,
            456,
            new NowPlayingInfo(
                "app.music",
                "Handy-Musik",
                Artist: "Foo Fighters",
                TrackTitle: "The Pretender",
                ArtworkUrl: cover)));

        runtime.State.Navigation.SelectedItemId.Should().Be("app.music");
        runtime.Apply(ControllerAction.Press);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.SpotifyNowPlaying);
        var screen = runtime.ProjectCurrentScreen();
        screen.Should().NotBeNull();
        screen!.Layout.Should().Be("app-shell");
        screen.Items.Select(i => i.Label).Should().Contain("Apps", "Durchsuchen", "Aktuelle Wiedergabe");
        var track = screen.Items.Should().ContainSingle(i => i.Type == "track").Subject;
        track.Label.Should().Be("The Pretender");
        track.SecondaryLabel.Should().Be("Foo Fighters");
        track.Metadata.Should().ContainKey("artwork").WhoseValue.Should().Be(cover);
        runtime.State.Media.NowPlaying!.ArtworkUrl.Should().Be(cover);
    }

    [Fact]
    public void Press_Spotify_opens_field_left_menu_now_playing_shell()
    {
        var (runtime, _, _) = CreateSut();
        runtime.Apply(ControllerAction.AaidriveConnected);
        runtime.Apply(ControllerAction.Media);
        // FM AM CD OnePlus ScreenMirroring Bluetooth Spotify = 6 CW
        for (var i = 0; i < 6; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.SpotifyId);
        runtime.Apply(ControllerAction.Press);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.SpotifyNowPlaying);
        var screen = runtime.ProjectCurrentScreen();
        screen.Should().NotBeNull();
        screen!.Layout.Should().Be("app-shell");
        screen.Items.Select(i => i.Label).Should().Contain(
            "Apps", "Durchsuchen", "Aktuelle Wiedergabe", "Zurück");
        screen.Items.Should().Contain(i => i.Type == "track" && i.Label!.Contains("dark", StringComparison.OrdinalIgnoreCase));
        screen.Status.Should().Be("Spotify");

        // Submenu must show content (not empty NotImplemented).
        runtime.Apply(ControllerAction.RotateCounterClockwise); // to Apps (from Aktuelle Wiedergabe focus index 2)
        // Focus Apps explicitly
        while (runtime.State.Navigation.SelectedItemId != SpotifyNowPlayingScreenProjector.NavApps)
        {
            runtime.Apply(ControllerAction.RotateCounterClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.SpotifyApps);
        var apps = runtime.ProjectCurrentScreen();
        apps!.Items.Should().NotBeEmpty();
        apps.Items.Select(i => i.Label).Should().Contain("Spotify");
    }

    [Fact]
    public void Photo_baseline_catalog_keeps_usb_hu_probe()
    {
        var sources = FakeMediaSourceProvider.CreatePhotoBaselineSources();
        sources.Select(s => s.Label).Should().Equal(
            "Gespeicherte Sender", "FM", "AM", "CD", "hu-probe", "PiDrive");
        sources.Single(s => s.Id == FakeMediaSourceProvider.HuProbeId).Icon.Should().Be("usb");
    }

    [Fact]
    public void Press_bt_analyzer_phone_starts_automatic_pairing_dialog()
    {
        var (runtime, diagnostics, _) = CreateSut();
        // FM → AM → CD → BT-Analyzer-Phone
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.BtAnalyzerPhoneId);

        runtime.Apply(ControllerAction.Press);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.BluetoothConnecting);
        runtime.State.Media.PairingPeerId.Should().Be(FakeMediaSourceProvider.BtAnalyzerPhoneId);
        runtime.State.Media.PairingPeerLabel.Should().Be("BT-Analyzer-Phone");

        var screen = runtime.ProjectCurrentScreen();
        screen!.Layout.Should().Be("dialog");
        screen.Title.Should().Be("Verbindung über Bluetooth");
        screen.Items.Should().Contain(i => i.Label == "Verbindung wird aufgebaut...");
        screen.Items.Should().Contain(i => i.Label == "Abbrechen");

        diagnostics.Snapshot().Should().Contain(e => e.EventType == "bt-pairing-started");
    }

    [Fact]
    public void Bluetooth_pairing_continue_opens_metadata_with_device_header()
    {
        var (runtime, diagnostics, _) = CreateSut();
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.Press);
        runtime.Apply(ControllerAction.BluetoothPairingContinue);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaNowPlaying);
        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.BtAnalyzerPhoneId);
        runtime.State.Media.PairingPeerId.Should().BeNull();
        runtime.State.Media.NowPlaying!.HeaderTitle.Should().Be("BT-Analyzer-Phone");

        var screen = runtime.ProjectCurrentScreen();
        screen!.Layout.Should().Be("now-playing");
        screen.Title.Should().Be("BT-Analyzer-Phone");

        diagnostics.Snapshot().Should().Contain(e => e.EventType == "bt-paired");
    }

    [Fact]
    public void Nearby_peer_auto_completes_pairing_after_settle_on_tick()
    {
        var (runtime, diagnostics, clock) = CreateSut();
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.BluetoothConnecting);

        clock.Advance(HuRuntime.BluetoothPairingSettle);
        var screen = runtime.ProjectCurrentScreen();

        screen!.Id.Should().Be(ScreenIds.MediaNowPlaying);
        screen.Title.Should().Be("BT-Analyzer-Phone");
        diagnostics.Snapshot().Should().Contain(e => e.EventType == "bt-paired");
    }

    [Fact]
    public void Unavailable_peer_auto_returns_one_menu_step_after_settle()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 20, 19, 0, 0, TimeSpan.Zero));
        var diagnostics = new DiagnosticEventCollector();
        var sources = new List<MediaSource>
        {
            new(FakeMediaSourceProvider.FmId, "FM", "radio", "source"),
            new(
                FakeMediaSourceProvider.BtAnalyzerPhoneId,
                "BT-Analyzer-Phone",
                "bluetooth-music",
                "source",
                Nearby: false)
        };
        var initial = new HuRuntimeState(
            clock.UtcNow,
            NavigationState.ForMediaSources(FakeMediaSourceProvider.BtAnalyzerPhoneId, 1),
            new MediaState(sources, ActiveSourceId: FakeMediaSourceProvider.FmId),
            new CommunicationState(FakeCommunicationProvider.CreateDefaultItems()),
            new HomeState(FakeHomeTileProvider.CreateDefaultTiles()));
        var runtime = new HuRuntime(clock, diagnostics, () => diagnostics.NextId(), initial);

        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.BluetoothConnecting);

        clock.Advance(HuRuntime.BluetoothPairingSettle);
        runtime.Tick();

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaSources);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.BtAnalyzerPhoneId);
        runtime.State.Media.PairingPeerId.Should().BeNull();
        diagnostics.Snapshot().Should().Contain(e => e.EventType == "bt-pairing-failed");
    }

    [Fact]
    public void Press_fm_opens_station_list_with_artist_song_and_stations()
    {
        var (runtime, _, _) = CreateSut();
        runtime.Apply(ControllerAction.Press);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaFmStations);
        var screen = runtime.ProjectCurrentScreen();
        screen!.Title.Should().Be("FM");
        screen.Layout.Should().Be("list");
        screen.Items.Select(i => (i.Type, i.Label)).Should().Equal(
            ("meta-artist", "Deep Blue Something"),
            ("meta-track", "Breakfast At Tiffany's"),
            ("station", "ANTENNE"),
            ("station", "ANTENNEV"),
            ("station", "Bayern 2"),
            ("station", "BAYERN 1"));
        screen.SelectedItemId.Should().Be(FakeFmStationProvider.AntenneId);
        screen.Items.Single(i => i.Id == FakeFmStationProvider.AntenneId).Status.Should().Be("active");
    }

    [Fact]
    public void Back_from_fm_stations_returns_to_media_list()
    {
        var (runtime, _, _) = CreateSut();
        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaFmStations);

        runtime.Apply(ControllerAction.Back);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaSources);
        runtime.ProjectCurrentScreen()!.Title.Should().Be("Media/Radio");
    }

    [Fact]
    public void Menu_opens_home_tiles_focused_on_media_radio()
    {
        var (runtime, _, _) = CreateSut();
        runtime.Apply(ControllerAction.Menu);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.HomeTiles);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeHomeTileProvider.MediaRadioId);
        runtime.State.Navigation.FocusIndex.Should().Be(0);

        var screen = runtime.ProjectCurrentScreen();
        screen!.Layout.Should().Be("tiles");
        screen.Items.Select(i => i.Label).Should().Equal(
            "Media/Radio",
            "Kommunikation",
            "ConnectedDrive",
            "Mein Fahrzeug",
            "Mitteilungen");
        screen.SelectedItemId.Should().Be(FakeHomeTileProvider.MediaRadioId);
        screen.NavigationHints!.ShowRight.Should().BeTrue();
        screen.NavigationHints.ShowLeft.Should().BeFalse();
        var media = screen.Items.Single(i => i.Id == FakeHomeTileProvider.MediaRadioId);
        media.Metadata!["line1"].Should().Be("Deep Blue Something");
        media.Metadata["line2"].Should().Be("Breakfast At Tiffany's");
        media.Metadata.Should().NotContainKey("artwork");
    }

    [Fact]
    public void Home_media_tile_shows_the_current_track_and_cover()
    {
        var (runtime, _, _) = CreateSut();
        runtime.ApplyMusicNowPlaying(new NowPlayingInfo(
            "app.music",
            "Handy-Musik",
            Artist: "Halestorm",
            TrackTitle: "Darkness Always Wins",
            ArtworkTag: "cover",
            ArtworkUrl: "/api/phone-graphics/1ed8920f677305fc"));
        runtime.Apply(ControllerAction.Menu);

        var tile = runtime.ProjectCurrentScreen()!.Items
            .Single(i => i.Id == FakeHomeTileProvider.MediaRadioId);
        tile.Metadata!["line1"].Should().Be("Halestorm");
        tile.Metadata["line2"].Should().Be("Darkness Always Wins");
        tile.Metadata["artworkUrl"].Should().Be("/api/phone-graphics/1ed8920f677305fc");
        tile.Metadata.Should().NotContainKey("artwork");
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.HomeTiles);
    }

    [Fact]
    public void Home_right_then_press_opens_kommunikation()
    {
        var (runtime, _, _) = CreateSut();
        runtime.Apply(ControllerAction.Menu);
        runtime.Apply(ControllerAction.Right);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeHomeTileProvider.CommunicationId);

        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.Communication);
    }

    [Fact]
    public void Com_opens_kommunikation_list_with_kontakte_selected()
    {
        var (runtime, diagnostics, _) = CreateSut();
        runtime.Apply(ControllerAction.Com);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.Communication);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeCommunicationProvider.ContactsId);
        runtime.State.Navigation.ActiveArea.Should().Be("com");

        var screen = runtime.ProjectCurrentScreen();
        screen.Should().NotBeNull();
        screen!.Title.Should().Be("Kommunikation");
        screen.Layout.Should().Be("list");
        screen.Items.Select(i => i.Label).Should().Equal(
            "Kontakte",
            "Letzte Anrufe",
            "Nummer wählen",
            "Mobile Geräte verwalten",
            "BMW Assistance",
            "BMW Nachrichten");
        screen.SelectedItemId.Should().Be(FakeCommunicationProvider.ContactsId);

        diagnostics.Snapshot().Should().Contain(e =>
            e.EventType == "navigation-transition" && e.StateAfter == ScreenIds.Communication);
    }

    [Fact]
    public void Press_manage_devices_opens_mobile_geraete_without_fake_connected_peer()
    {
        var (runtime, _, _) = CreateSut();
        // Default active = FM → no BT peer connected above Bekannte Geräte.
        for (var i = 0; i < 6; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.ManageDevicesId);
        runtime.Apply(ControllerAction.Press);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaDevices);
        runtime.State.Navigation.SelectedItemId.Should().Be(FakeManageDevicesProvider.NewDeviceId);

        var screen = runtime.ProjectCurrentScreen();
        screen!.Title.Should().Be("Mobile Geräte");
        screen.Items.Select(i => (i.Type, i.Label)).Should().Equal(
            ("action", "Neues Gerät verbinden"),
            ("section", "Bekannte Geräte"),
            ("known", "OnePlus 7T"),
            ("known", "BT-Analyzer-Phone"),
            ("known", "PiDrive"),
            ("known", "iPhone"));
        screen.Items.Should().NotContain(i => i.Type == "connected");
        screen.Items.Single(i => i.Id == FakeManageDevicesProvider.OnePlus12Id)
            .Metadata.Should().ContainKeys("capPhone", "capMusic", "capScreen");
    }

    [Fact]
    public void Manage_devices_shows_active_bt_peer_as_connected()
    {
        var (runtime, _, _) = CreateSut();
        // Pair BT-Analyzer-Phone → ActiveSourceId = that peer.
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.Press);
        runtime.Apply(ControllerAction.BluetoothPairingContinue);
        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.BtAnalyzerPhoneId);

        runtime.Apply(ControllerAction.Back);
        // Media/Radio: focus Manage Devices (index 6) from FM default order.
        while (runtime.State.Navigation.SelectedItemId != FakeMediaSourceProvider.ManageDevicesId)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        var screen = runtime.ProjectCurrentScreen();
        screen!.Items.Select(i => (i.Type, i.Label)).Should().Equal(
            ("action", "Neues Gerät verbinden"),
            ("connected", "BT-Analyzer-Phone"),
            ("section", "Bekannte Geräte"),
            ("known", "OnePlus 7T"),
            ("known", "PiDrive"),
            ("known", "iPhone"));
    }

    [Fact]
    public void Press_new_device_shows_disconnect_hint_ok_returns()
    {
        var (runtime, diagnostics, _) = CreateSut();
        for (var i = 0; i < 6; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.Apply(ControllerAction.Press);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.BluetoothNewDeviceHint);
        var hint = runtime.ProjectCurrentScreen();
        hint!.Title.Should().Be("Neues Gerät verbinden");
        hint.Items.Should().Contain(i =>
            i.Label.Contains("vorübergehend alle Geräte getrennt", StringComparison.Ordinal));

        runtime.Apply(ControllerAction.Press);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaDevices);
        diagnostics.Snapshot().Should().Contain(e =>
            e.EventType == "navigation-transition" && e.StateAfter == ScreenIds.BluetoothNewDeviceHint);
    }

    [Fact]
    public void Bluez_progress_only_describes_the_pending_attempt_and_never_completes_pairing()
    {
        var diagnostics = new DiagnosticEventCollector();
        var runtime = new HuRuntime(new FakeClock(DateTimeOffset.UnixEpoch), diagnostics,
            pairingBackend: new FakeBluetoothPairingBackend());
        var id = FakeMediaSourceProvider.OnePlus12Id;
        for (int i = 0; i < 4; i++) runtime.Apply(ControllerAction.RotateClockwise);
        runtime.Apply(ControllerAction.Press);
        runtime.ReportBluetoothConnectStep(id, "acl-connected", "BlueZ meldet verbunden.", CancellationToken.None);
        runtime.ReportBluetoothConnectStep("anderes Gerät", "stray", "Ignorieren", CancellationToken.None);
        runtime.ReportBluetoothConnectStep(id, "stale", "Ignorieren", new CancellationToken(canceled: true));
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.BluetoothConnecting);
        runtime.State.Media.Devices.Should().NotContain(d => d.Role == "connected");
        runtime.Apply(ControllerAction.Back);
        runtime.ReportBluetoothConnectStep(id, "late", "Ignorieren", CancellationToken.None);
        var step = Assert.Single(diagnostics.Snapshot(), e => e.EventType == "bt-connect-step");
        Assert.Equal("acl-connected", step.StateAfter);
        Assert.Equal("OnePlus 7T", step.PayloadSummary);
        Assert.DoesNotContain(diagnostics.Snapshot(), e => e.EventType == "bt-paired");
    }

    [Fact]
    public void Real_bt_backend_skips_nearby_timer_until_continue_or_fail()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 21, 16, 0, 0, TimeSpan.Zero));
        var diagnostics = new DiagnosticEventCollector();
        var backend = new FakeBluetoothPairingBackend(enabled: true);
        var runtime = new HuRuntime(clock, diagnostics, () => diagnostics.NextId(), pairingBackend: backend);

        // FM → … → OnePlus 12 (index 4)
        for (var i = 0; i < 4; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.State.Navigation.SelectedItemId.Should().Be(FakeMediaSourceProvider.OnePlus12Id);
        runtime.Apply(ControllerAction.Press);

        backend.BeginCount.Should().Be(1);
        backend.LastPeerId.Should().Be(FakeMediaSourceProvider.OnePlus12Id);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.BluetoothConnecting);

        clock.Advance(HuRuntime.BluetoothPairingSettle + TimeSpan.FromSeconds(5));
        runtime.Tick();
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.BluetoothConnecting);

        runtime.Apply(ControllerAction.BluetoothPairingContinue);
        runtime.State.Media.ActiveSourceId.Should().Be(FakeMediaSourceProvider.OnePlus12Id);
        runtime.State.Media.Devices!.Should().Contain(d =>
            d.Id == FakeMediaSourceProvider.OnePlus12Id && d.Role == "connected");
    }

    [Fact]
    public void Real_bt_backend_fail_keeps_all_peers_under_bekannte_geraete()
    {
        var clock = new FakeClock(new DateTimeOffset(2026, 11, 21, 16, 0, 0, TimeSpan.Zero));
        var diagnostics = new DiagnosticEventCollector();
        var backend = new FakeBluetoothPairingBackend(enabled: true);
        var runtime = new HuRuntime(clock, diagnostics, () => diagnostics.NextId(), pairingBackend: backend);

        for (var i = 0; i < 4; i++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.Apply(ControllerAction.Press);
        runtime.Apply(ControllerAction.BluetoothPairingFailed);

        backend.CancelCount.Should().BeGreaterThan(0);
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaSources);
        runtime.State.Media.Devices!.Should().NotContain(d => d.Role == "connected");
        runtime.State.Media.Devices.Should().Contain(d =>
            d.Id == FakeMediaSourceProvider.OnePlus12Id && d.Role == "known");
    }

    [Theory]
    [InlineData("spotify.action.next", true)]
    [InlineData("spotify.action.prev", false)]
    public void Press_on_track_skip_asks_the_phone_av_client(string itemId, bool next)
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var diagnostics = new DiagnosticEventCollector();
        var av = new RecordingAv();
        var runtime = new HuRuntime(
            clock,
            diagnostics,
            () => diagnostics.NextId(),
            ActionsState(clock, itemId),
            phoneAv: av);

        runtime.Apply(ControllerAction.Press);

        av.Calls.Should().Equal(next);
    }

    [Fact]
    public void Press_on_play_pause_does_not_send_a_skip()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var av = new RecordingAv();
        var runtime = new HuRuntime(
            clock,
            new DiagnosticEventCollector(),
            phoneAv: av,
            initial: ActionsState(clock, "spotify.action.play-pause"));

        runtime.Apply(ControllerAction.Press);

        av.Calls.Should().BeEmpty();
        av.Apps.Should().BeEmpty();
    }

    [Fact]
    public void Press_on_youtube_app_asks_the_phone_and_opens_the_shell()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var av = new RecordingAv();
        var music = new NowPlayingInfo(
            "app.music",
            "Handy-Musik",
            Artist: "Halestorm",
            TrackTitle: "Darkness Always Wins");
        var runtime = new HuRuntime(
            clock,
            new DiagnosticEventCollector(),
            phoneAv: av,
            initial: AppsListState(clock, "app.youtube", music));

        runtime.Apply(ControllerAction.Press);

        av.Apps.Should().Equal("app.youtube");
        av.Calls.Should().BeEmpty();
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.YoutubeNowPlaying);
        runtime.State.Navigation.Stack.Should().Contain(ScreenIds.SpotifyApps);
        runtime.State.Media.NowPlaying!.TrackTitle.Should().Be("Darkness Always Wins");
        runtime.State.Media.ActiveSourceId.Should().Be("app.youtube");
        var screen = runtime.ProjectCurrentScreen()!;
        screen.Title.Should().Be("YouTube");
        screen.Items.Select(item => item.Label).Should().Contain("Warte auf das Menü vom Handy");
        screen.Items.Select(item => item.Label).Should().NotContain("Startseite");
        screen.Items.Should().Contain(item => item.Type == "track" && item.Label == "Darkness Always Wins");
        screen.Subtitle.Should().Be("Halestorm");
    }

    [Fact]
    public void Connected_app_shell_uses_the_phone_toolbar_and_its_browse_page()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var youtube = FakeMediaSourceProvider.FromConnectedApp("YouTube", null, "Multimedia");
        var toolbar = new RhmiMenu(
            "9:toolbar:24",
            "Menü",
            PhoneMusicMenus.MusicAppId,
            [
                new("644.apps", "Apps", true),
                new("645.browse", "Bibliothek", true),
                new("647.actions", "Mehr", true)
            ]);
        var browse = new RhmiMenu(
            "9:page:browse",
            "Bibliothek",
            PhoneMusicMenus.MusicAppId,
            [new("84.0", "Abos", true), new("84.1", "Verlauf", true)]);
        var sources = FakeMediaSourceProvider.CreateDefaultSources().ToList();
        sources.Insert(3, youtube);
        var runtime = new HuRuntime(
            clock,
            new DiagnosticEventCollector(),
            initial: new HuRuntimeState(
                clock.UtcNow,
                new NavigationState(ScreenIds.YoutubeNowPlaying, "music.645.browse", [ScreenIds.MediaSources], "media"),
                new MediaState(
                    sources,
                    youtube.Id,
                    PhoneSession: new PhoneMediaSession(
                        "session", "test", "Authenticated", null, 1,
                        [youtube], 1, 1, 9, 1, null, null, [toolbar, browse])),
                new CommunicationState(FakeCommunicationProvider.CreateDefaultItems()),
                new HomeState(FakeHomeTileProvider.CreateDefaultTiles())));

        var shell = runtime.ProjectCurrentScreen()!;
        shell.Items.Select(item => item.Label).Should().Contain("Apps", "Bibliothek", "Mehr");
        shell.Items.Select(item => item.Label).Should().NotContain("Startseite");

        runtime.Apply(ControllerAction.Press);
        var page = runtime.ProjectCurrentScreen()!;
        page.Id.Should().Be(ScreenIds.YoutubeBrowse);
        page.Title.Should().Be("Bibliothek");
        page.Items.Select(item => item.Label).Should().Equal("Abos", "Verlauf");
    }

    [Fact]
    public void Press_youtube_on_the_media_list_stays_there_after_a_phone_tick_and_back()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var av = new RecordingAv();
        var runtime = new HuRuntime(clock, new DiagnosticEventCollector(), phoneAv: av);
        var session = PhoneSession("Halestorm", "Darkness Always Wins", position: "0:10");
        runtime.ApplyPhoneSession(session);
        runtime.Apply(ControllerAction.RotateCounterClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be("app.youtube");

        runtime.Apply(ControllerAction.Press);

        av.Apps.Should().Equal("app.youtube");
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.YoutubeNowPlaying);
        runtime.ProjectCurrentScreen()!.Items.Select(item => item.Label)
            .Should().Contain("Warte auf das Menü vom Handy");

        runtime.ApplyPhoneSession(session with
        {
            Music = session.Music! with { Position = "0:12", Progress = 0.2 }
        });

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.YoutubeNowPlaying);
        runtime.State.Media.ActiveSourceId.Should().Be("app.youtube");
        runtime.ProjectCurrentScreen()!.Title.Should().Be("YouTube");

        runtime.Apply(ControllerAction.Back);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.MediaSources);
        runtime.State.Navigation.SelectedItemId.Should().Be("app.youtube");
        runtime.State.Media.ActiveSourceId.Should().Be("app.youtube");
    }

    [Fact]
    public void Press_on_audible_shows_rows_from_the_phone_layout()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var runtime = new HuRuntime(clock, new DiagnosticEventCollector());
        var audible = FakeMediaSourceProvider.FromConnectedApp(
            "Audible", "com.audible.application", "Multimedia");
        var menu = new RhmiMenu(
            "40:0:1",
            "Bibliothek",
            "androidautoidrive.com.audible.application",
            [
                new RhmiMenuRow("3.0", "Weiterhören", true),
                new RhmiMenuRow("3.1", "Meine Bibliothek", true),
            ]);
        runtime.ApplyPhoneSession(new PhoneMediaSession(
            "session", "test", "Authenticated", null, 1,
            [audible], 1, 1, null, 0, null, null, [menu]));

        for (var step = 0; step < 12 && runtime.State.Navigation.SelectedItemId != audible.Id; step++)
        {
            runtime.Apply(ControllerAction.RotateClockwise);
        }

        runtime.State.Navigation.SelectedItemId.Should().Be(audible.Id);
        runtime.Apply(ControllerAction.Press);

        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.AudibleNowPlaying);
        var screen = runtime.ProjectCurrentScreen()!;
        screen.Layout.Should().Be("list");
        screen.Title.Should().Be("Bibliothek");
        screen.Items.Select(item => item.Label).Should().Equal("Weiterhören", "Meine Bibliothek");
        screen.NavigationHints!.ShowBack.Should().BeTrue();
        screen.SelectedItemId.Should().Be(screen.Items[0].Id);
    }

    [Fact]
    public void Press_on_handy_musik_in_the_apps_list_returns_without_an_am_event()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var av = new RecordingAv();
        var runtime = new HuRuntime(
            clock,
            new DiagnosticEventCollector(),
            phoneAv: av,
            initial: AppsListState(clock, "app.music", new NowPlayingInfo(
                "app.music", "Handy-Musik", Artist: "Halestorm", TrackTitle: "Darkness Always Wins")));

        runtime.Apply(ControllerAction.Press);

        av.Apps.Should().BeEmpty();
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.SpotifyNowPlaying);
        runtime.State.Media.NowPlaying!.Artist.Should().Be("Halestorm");
    }

    [Fact]
    public void Press_on_another_phone_app_opens_a_titled_shell()
    {
        var clock = new FakeClock(DateTimeOffset.UtcNow);
        var av = new RecordingAv();
        var runtime = new HuRuntime(
            clock,
            new DiagnosticEventCollector(),
            phoneAv: av,
            initial: AppsListState(clock, "app.amazon-alexa"));

        runtime.Apply(ControllerAction.Press);

        av.Apps.Should().Equal("app.amazon-alexa");
        runtime.State.Navigation.CurrentScreenId.Should().Be(ScreenIds.PhoneApp);
        var screen = runtime.ProjectCurrentScreen();
        screen!.Title.Should().Be("Amazon Alexa");
        screen.Items.Select(item => item.Label).Should().Contain("Wiedergabe", "Zurück");
    }

    [Fact]
    public void ApplyPhoneSession_progress_tick_does_not_repeat_phone_menu_input()
    {
        var (runtime, diagnostics, _) = CreateSut();
        var first = PhoneSession("Halestorm", "Darkness Always Wins", position: "0:10");
        runtime.ApplyPhoneSession(first);
        runtime.ApplyPhoneSession(first with
        {
            Music = first.Music! with { Position = "0:11", Progress = 0.2 }
        });

        diagnostics.Snapshot().Count(e => e.EventType == "phone-menu-input").Should().Be(1);
        runtime.State.Media.NowPlaying!.Position.Should().Be("0:11");

        runtime.ApplyPhoneSession(first with
        {
            Music = first.Music! with { TrackTitle = "I Miss the Misery", Position = "0:01" }
        });
        diagnostics.Snapshot().Count(e => e.EventType == "phone-menu-input").Should().Be(2);
    }

    [Fact]
    public void Phone_session_ticks_leave_the_media_list_cursor_where_the_user_moved_it()
    {
        var (runtime, _, _) = CreateSut();
        var first = PhoneSession("Halestorm", "Darkness Always Wins", position: "0:10");
        runtime.ApplyPhoneSession(first);
        runtime.State.Navigation.SelectedItemId.Should().Be("app.music");

        runtime.Apply(ControllerAction.RotateCounterClockwise);
        var moved = runtime.State.Navigation.SelectedItemId;
        moved.Should().NotBe("app.music");

        runtime.ApplyPhoneSession(first with
        {
            Music = first.Music! with { Position = "0:11", Progress = 0.2 }
        });

        runtime.State.Navigation.SelectedItemId.Should().Be(moved);
        runtime.State.Media.ActiveSourceId.Should().Be("app.music");
        runtime.Apply(ControllerAction.RotateClockwise);
        runtime.State.Navigation.SelectedItemId.Should().Be("app.music");
    }

    private static PhoneMediaSession PhoneSession(string artist, string title, string position) =>
        new(
            "session",
            "test",
            "Authenticated",
            null,
            1,
            [FakeMediaSourceProvider.FromConnectedApp("YouTube", null, "Multimedia")],
            1,
            1,
            15,
            1,
            null,
            new NowPlayingInfo("app.music", "Handy-Musik", Artist: artist, TrackTitle: title, Position: position));

    private static HuRuntimeState AppsListState(FakeClock clock, string itemId, NowPlayingInfo? music = null)
    {
        var youtube = FakeMediaSourceProvider.FromConnectedApp("YouTube", null, "Multimedia");
        var alexa = FakeMediaSourceProvider.FromConnectedApp("Amazon Alexa", null, "OnlineServices");
        var handy = new MediaSource("app.music", "Handy-Musik", "note", "source");
        var sources = FakeMediaSourceProvider.CreateDefaultSources().ToList();
        sources.InsertRange(3, [youtube, alexa, handy]);
        return new HuRuntimeState(
            clock.UtcNow,
            new NavigationState(ScreenIds.SpotifyApps, itemId, [ScreenIds.SpotifyNowPlaying], "media"),
            new MediaState(
                sources,
                music?.SourceId ?? "app.music",
                NowPlaying: music,
                PhoneSession: new PhoneMediaSession(
                    "session", "test", "Authenticated", null, 1,
                    [youtube, alexa], 2, 1, 15, 1, null, music)),
            new CommunicationState(FakeCommunicationProvider.CreateDefaultItems()),
            new HomeState(FakeHomeTileProvider.CreateDefaultTiles()));
    }

    private static HuRuntimeState ActionsState(FakeClock clock, string itemId) =>
        new(
            clock.UtcNow,
            new NavigationState(ScreenIds.SpotifyActions, itemId, [ScreenIds.SpotifyNowPlaying], "media"),
            new MediaState(FakeMediaSourceProvider.CreateDefaultSources(), FakeMediaSourceProvider.FmId),
            new CommunicationState(FakeCommunicationProvider.CreateDefaultItems()),
            new HomeState(FakeHomeTileProvider.CreateDefaultTiles()));

    private sealed class RecordingAv : IPhoneAvControl
    {
        public List<bool> Calls { get; } = [];
        public List<string> Apps { get; } = [];

        public bool SkipTrack(bool next)
        {
            Calls.Add(next);
            return true;
        }

        public bool StartApp(string previewId)
        {
            Apps.Add(previewId);
            return true;
        }

        public bool SendRhmiAction(int handle, int actionId, int? componentId = null) => true;
    }
}
