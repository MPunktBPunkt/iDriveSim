using iDriveSim.Core.Communication;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;
using iDriveSim.Core.Home;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Time;
using iDriveSim.Core.Ui;

namespace iDriveSim.Core.Runtime;

/// <summary>
/// Phase-2 vertical slice: ControllerAction → Navigation/Media state → ScreenModel + diagnostics.
/// Does not touch BCL/transport. List edge semantics: clamp (no wrap) — UNKNOWN on real HU.
/// </summary>
public sealed partial class HuRuntime
{
    private readonly IClock _clock;
    private readonly IDiagnosticEventSink _diagnostics;
    private readonly Func<string> _nextDiagnosticId;
    private readonly IBluetoothPairingBackend? _pairingBackend;
    private readonly IPhoneAvControl? _phoneAv;
    private readonly object _gate = new();
    private string? _phoneMenuSignature;
    private string? _openedPhoneAppLabel;
    private string? _pinnedSourceId;

    private HuRuntimeState _state;

    /// <summary>Phone PNGs and JPEGs. Not part of the polled runtime state.</summary>
    public PhoneGraphicStore Graphics { get; } = new();

    /// <summary>Last RHMI IMAGEDATA / screen-mirror frame for debug preview.</summary>
    public RhmiLiveFrameStore RhmiLive { get; } = new();

    /// <summary>Received RHMI layouts for the model preview, rejected ones included.</summary>
    public RhmiPreviewStore RhmiPreview { get; } = new();

    public HuRuntime(
        IClock clock,
        IDiagnosticEventSink diagnostics,
        Func<string>? nextDiagnosticId = null,
        HuRuntimeState? initial = null,
        IBluetoothPairingBackend? pairingBackend = null,
        IPhoneAvControl? phoneAv = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _nextDiagnosticId = nextDiagnosticId ?? (() => $"diag-{Guid.NewGuid():N}");
        _pairingBackend = pairingBackend;
        _phoneAv = phoneAv;
        _state = initial ?? CreateDefaultState(clock.UtcNow);
    }

    /// <summary>True when a real BT backend drives pairing (no Nearby timer stub).</summary>
    public bool UsesRealBluetoothPairing => _pairingBackend is { IsEnabled: true };

    public HuRuntimeState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    /// <summary>Settle time for HU automatic BT coupling (lab).</summary>
    public static readonly TimeSpan BluetoothPairingSettle = TimeSpan.FromMilliseconds(1200);

    public ScreenModel ProjectMediaSources()
    {
        lock (_gate)
        {
            return MediaSourcesScreenProjector.Project(_state);
        }
    }

    /// <summary>
    /// Advances time-based lab transitions (BT auto-pair success/fail). Safe to call on every poll.
    /// </summary>
    public void Tick()
    {
        lock (_gate)
        {
            AdvanceBluetoothPairingIfDue();
            AdvanceNowPlayingLab();
        }
    }

    /// <summary>
    /// Projects the current screen when a projector exists; otherwise null (UNKNOWN/unimplemented screens).
    /// </summary>
    public ScreenModel? ProjectCurrentScreen()
    {
        lock (_gate)
        {
            AdvanceBluetoothPairingIfDue();
            AdvanceNowPlayingLab();
            ExpireLabReply();
            return _state.Navigation.CurrentScreenId switch
            {
                ScreenIds.HomeTiles => HomeTilesScreenProjector.Project(_state),
                ScreenIds.MediaSources => MediaSourcesScreenProjector.Project(_state),
                ScreenIds.MediaFmStations => FmStationListScreenProjector.Project(_state),
                ScreenIds.MediaNowPlaying when _state.Media.NowPlaying is not null =>
                    MediaNowPlayingScreenProjector.Project(_state),
                ScreenIds.SpotifyNowPlaying or ScreenIds.SpotifyRoot =>
                    SpotifyNowPlayingScreenProjector.Project(_state, ToolbarMenuItems()),
                ScreenIds.SpotifyApps or ScreenIds.SpotifyBrowse
                    or ScreenIds.SpotifyActions or ScreenIds.SpotifyShuffle =>
                    SpotifySubmenuScreenProjector.Project(_state),
                ScreenIds.YoutubeNowPlaying => ProjectAppShellOrLayout(
                    ScreenIds.YoutubeNowPlaying,
                    "YouTube",
                    "YouTube",
                    ConnectedAppShellScreenProjector.YoutubeNav,
                    "youtube.nav.now",
                    EvidenceMetadata.Field(
                        "Pictures/media-radio-screen-mirroring-auswahl.jpg",
                        notes: "YouTube AAIdrive shell (Partial)")),
                ScreenIds.YoutubeBrowse => ProjectMusicPage(
                    ScreenIds.YoutubeBrowse, "browse", "Durchsuchen", ScreenIds.YoutubeNowPlaying),
                ScreenIds.YoutubeActions => ProjectMusicPage(
                    ScreenIds.YoutubeActions, "actions", "Aktionen", ScreenIds.YoutubeNowPlaying),
                ScreenIds.AudibleNowPlaying => ProjectAppShellOrLayout(
                    ScreenIds.AudibleNowPlaying,
                    "Audible",
                    "Audible",
                    ConnectedAppShellScreenProjector.AudibleNav,
                    "audible.nav.now",
                    EvidenceMetadata.Field(
                        "Pictures/audible-now-playing.jpg",
                        notes: "Audible-Hülle, Kapitel aus dem Foto bis das Handy liefert"),
                    ConnectedAppShellScreenProjector.AudiblePhotoTrack),
                ScreenIds.BluetoothMedia => ProjectAppShellOrLayout(
                    ScreenIds.BluetoothMedia,
                    "Bluetooth",
                    "Bluetooth",
                    ConnectedAppShellScreenProjector.BluetoothNav,
                    "bluetooth.nav.now",
                    EvidenceMetadata.Field(
                        "Pictures/media-radio-screen-mirroring-auswahl.jpg",
                        notes: "Bluetooth AAIdrive shell (Partial)")),
                ScreenIds.BluetoothMediaDevices => ProjectBluetoothMediaDevices(),
                ScreenIds.PhoneApp => ProjectAppShellOrLayout(
                    ScreenIds.PhoneApp,
                    _openedPhoneAppLabel ?? "App",
                    _openedPhoneAppLabel ?? "App",
                    ConnectedAppShellScreenProjector.PhoneAppNav,
                    "phone.app.now",
                    EvidenceMetadata.Inference(
                        "am_onAppEvent AM_APP_START",
                        0.5,
                        "Preview shell; the F20 screen after an app start is not measured (F20-AM-002)")),
                ScreenIds.BluetoothConnecting => BluetoothConnectingScreenProjector.Project(_state),
                ScreenIds.BluetoothNewDeviceHint => NewDeviceDisconnectHintScreenProjector.Project(_state),
                ScreenIds.MediaDevices => ManageDevicesScreenProjector.Project(_state),
                ScreenIds.Communication => CommunicationScreenProjector.Project(_state),
                ScreenIds.LabMenu => ProjectLabMenu(),
                ScreenIds.PhoneMusic => PhoneMusicScreenProjector.Project(_state),
                ScreenIds.PhonePlaylist => PhoneMusicScreenProjector.ProjectPlaylist(_state),
                _ => ProjectFieldScreen()
            };
        }
    }

    public void Apply(ControllerAction action)
    {
        lock (_gate)
        {
            var before = _state;
            Publish(
                "controller-action",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: SummarizeNavigation(before.Navigation),
                trigger: action.ToString(),
                payloadSummary: action.ToString(),
                implementation: ImplementationStatus.Implemented);

            if (TryHandleLab(action))
            {
                _state = _state with { LastUpdate = _clock.UtcNow };
                return;
            }

            switch (action)
            {
                case ControllerAction.RotateClockwise:
                    MoveSelection(+1, action);
                    break;
                case ControllerAction.RotateCounterClockwise:
                    MoveSelection(-1, action);
                    break;
                case ControllerAction.Press:
                    ActivateSelected(action);
                    break;
                case ControllerAction.Back:
                    NavigateBack(action);
                    break;
                case ControllerAction.Menu:
                    NavigateHome(action);
                    break;
                case ControllerAction.Media:
                    EnsureMediaSources(action);
                    break;
                case ControllerAction.Com:
                    EnsureCommunication(action);
                    break;
                case ControllerAction.Left:
                    MoveSelection(-1, action);
                    break;
                case ControllerAction.Right:
                    MoveSelection(+1, action);
                    break;
                case ControllerAction.BluetoothPairingContinue:
                    CompleteBluetoothPairing(action);
                    break;
                case ControllerAction.BluetoothPairingFailed:
                    FailBluetoothPairing(action, "Pairing failed / peer not available");
                    break;
                case ControllerAction.AaidriveConnected:
                    SetAaidriveConnected(true, action);
                    break;
                case ControllerAction.AaidriveDisconnected:
                    SetAaidriveConnected(false, action);
                    break;
                case ControllerAction.Option:
                    Publish(
                        "controller-action-ignored",
                        "runtime",
                        DiagnosticSeverity.Debug,
                        trigger: action.ToString(),
                        reason: "No navigation binding for this action yet",
                        implementation: ImplementationStatus.NotImplemented);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(action), action, null);
            }

            _state = _state with { LastUpdate = _clock.UtcNow };
        }
    }

    /// <summary>
    /// Appends a media source for dynamic-list tests / fake providers without projector changes.
    /// </summary>
    public void AddMediaSource(MediaSource source, bool selectIfEmpty = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        lock (_gate)
        {
            if (_state.Media.Sources.Any(s => s.Id == source.Id))
            {
                throw new InvalidOperationException($"Media source id '{source.Id}' already exists.");
            }

            var sources = _state.Media.Sources.Append(source).ToList();
            var navigation = _state.Navigation;
            if (selectIfEmpty && navigation.SelectedItemId is null && source.Selectable && source.Enabled)
            {
                navigation = navigation with
                {
                    SelectedItemId = source.Id,
                    FocusIndex = sources.Count - 1
                };
            }

            _state = _state with
            {
                LastUpdate = _clock.UtcNow,
                Media = _state.Media with { Sources = sources },
                Navigation = navigation
            };

            Publish(
                "media-source-added",
                "runtime",
                DiagnosticSeverity.Info,
                payloadSummary: source.Id,
                implementation: ImplementationStatus.TestOnly);
        }
    }

    public static HuRuntimeState CreateDefaultState(DateTimeOffset now)
    {
        var sources = FakeMediaSourceProvider.CreateDefaultSources();
        var fmIndex = IndexOfSelectable(sources, FakeMediaSourceProvider.FmId);
        return new HuRuntimeState(
            LastUpdate: now,
            Navigation: NavigationState.ForMediaSources(FakeMediaSourceProvider.FmId, fmIndex),
            Media: new MediaState(
                sources,
                ActiveSourceId: FakeMediaSourceProvider.FmId,
                NowPlaying: FakeFmStationProvider.CreateDefaultNowPlaying(),
                FmStations: FakeFmStationProvider.CreateDefaultStations(),
                ActiveStationId: FakeFmStationProvider.AntenneId,
                Devices: FakeManageDevicesProvider.CreateDevices()),
            Communication: new CommunicationState(FakeCommunicationProvider.CreateDefaultItems()),
            Home: new HomeState(FakeHomeTileProvider.CreateDefaultTiles()));
    }

    private void MoveSelection(int delta, ControllerAction action)
    {
        if (TryCycleNowPlayingDisplayOnRotate(action))
        {
            return;
        }

        var entries = CurrentListEntries();
        if (entries is null)
        {
            Publish(
                "selection-unchanged",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: $"Rotate ignored on {_state.Navigation.CurrentScreenId}",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        var selectable = new List<int>();
        for (var i = 0; i < entries.Count; i++)
        {
            if (entries[i].Selectable && entries[i].Enabled)
            {
                selectable.Add(i);
            }
        }

        if (selectable.Count == 0)
        {
            var cleared = _state.Navigation with { SelectedItemId = null, FocusIndex = 0 };
            if (!Equals(cleared, _state.Navigation))
            {
                EmitSelectionChanged(_state.Navigation.SelectedItemId, null, action);
                _state = _state with { Navigation = cleared };
            }

            return;
        }

        var currentId = _state.Navigation.SelectedItemId;
        var currentPos = selectable.FindIndex(i =>
            string.Equals(entries[i].Id, currentId, StringComparison.Ordinal));

        if (currentPos < 0)
        {
            currentPos = delta > 0 ? 0 : selectable.Count - 1;
        }
        else
        {
            // Simulator assumption: clamp at list edges (no wrap). BMW wrap UNKNOWN.
            currentPos = Math.Clamp(currentPos + delta, 0, selectable.Count - 1);
        }

        var focusIndex = selectable[currentPos];
        var nextId = entries[focusIndex].Id;
        if (string.Equals(nextId, currentId, StringComparison.Ordinal))
        {
            Publish(
                "selection-unchanged",
                "runtime",
                DiagnosticSeverity.Debug,
                stateBefore: currentId,
                stateAfter: nextId,
                trigger: action.ToString(),
                reason: "Clamped at list edge",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        EmitSelectionChanged(currentId, nextId, action);
        _state = _state with
        {
            Navigation = _state.Navigation with
            {
                SelectedItemId = nextId,
                FocusIndex = focusIndex
            }
        };
    }

    private IReadOnlyList<(string Id, bool Enabled, bool Selectable)>? CurrentListEntries() =>
        _state.Navigation.CurrentScreenId switch
        {
            ScreenIds.MediaSources => _state.Media.Sources
                .Select(s => (s.Id, s.Enabled, s.Selectable))
                .ToList(),
            ScreenIds.MediaFmStations => (_state.Media.FmStations ?? Array.Empty<RadioStation>())
                .Select(s => (s.Id, true, true))
                .ToList(),
            ScreenIds.MediaDevices => (_state.Media.Devices ?? Array.Empty<MobileDevice>())
                .Select(d => (d.Id, d.Enabled, d.Selectable))
                .ToList(),
            ScreenIds.BluetoothNewDeviceHint =>
            [
                (NewDeviceDisconnectHintScreenProjector.OkId, true, true)
            ],
            ScreenIds.Communication => _state.Communication.Items
                .Select(s => (s.Id, s.Enabled, s.Selectable))
                .ToList(),
            ScreenIds.HomeTiles => _state.Home.Tiles
                .Select(t => (t.Id, true, true))
                .ToList(),
            ScreenIds.SpotifyNowPlaying or ScreenIds.SpotifyRoot =>
                ToolbarEntries()
                ?? SpotifyNowPlayingScreenProjector.CreateNavItems(_state.Media.NowPlaying)
                    .Where(i => i.Selectable)
                    .Select(i => (i.Id, i.Enabled, i.Selectable))
                    .ToList(),
            ScreenIds.SpotifyApps or ScreenIds.SpotifyBrowse
                or ScreenIds.SpotifyActions or ScreenIds.SpotifyShuffle =>
                SpotifySubmenuScreenProjector.ListEntries(_state)
                    .Select(i => (i.Id, i.Enabled, i.Selectable))
                    .ToList(),
            ScreenIds.YoutubeNowPlaying =>
                RenderedEntries(ScreenIds.YoutubeNowPlaying, "YouTube")
                ?? ToolbarEntries()
                ?? ConnectedAppShellScreenProjector.SelectableNav(ConnectedAppShellScreenProjector.YoutubeNav),
            ScreenIds.AudibleNowPlaying =>
                RenderedEntries(ScreenIds.AudibleNowPlaying, "Audible")
                ?? ToolbarEntries()
                ?? ConnectedAppShellScreenProjector.SelectableNav(ConnectedAppShellScreenProjector.AudibleNav),
            ScreenIds.YoutubeBrowse => ProjectMusicPage(
                    ScreenIds.YoutubeBrowse, "browse", "Durchsuchen", ScreenIds.YoutubeNowPlaying).Items
                .Select(i => (i.Id, i.Enabled, i.Selectable))
                .ToList(),
            ScreenIds.YoutubeActions => ProjectMusicPage(
                    ScreenIds.YoutubeActions, "actions", "Aktionen", ScreenIds.YoutubeNowPlaying).Items
                .Select(i => (i.Id, i.Enabled, i.Selectable))
                .ToList(),
            ScreenIds.BluetoothMedia =>
                RenderedEntries(ScreenIds.BluetoothMedia, "Bluetooth")
                ?? ToolbarEntries()
                ?? ConnectedAppShellScreenProjector.SelectableNav(ConnectedAppShellScreenProjector.BluetoothNav),
            ScreenIds.BluetoothMediaDevices => ProjectBluetoothMediaDevices().Items
                .Select(i => (i.Id, i.Enabled, i.Selectable))
                .ToList(),
            ScreenIds.PhoneApp =>
                RenderedEntries(ScreenIds.PhoneApp, _openedPhoneAppLabel ?? "App")
                ?? ToolbarEntries()
                ?? ConnectedAppShellScreenProjector.SelectableNav(ConnectedAppShellScreenProjector.PhoneAppNav),
            ScreenIds.LabMenu => LabEntries(),
            ScreenIds.PhoneMusic =>
            [
                (PhoneMusicScreenProjector.ListId, true, true),
                (PhoneMusicScreenProjector.TrackId, true, true)
            ],
            ScreenIds.PhonePlaylist => PhoneMusicScreenProjector.ProjectPlaylist(_state).Items
                .Select(item => (item.Id, item.Enabled, item.Selectable))
                .ToList(),
            _ => FieldEntries()
        };

    private void ActivateSelected(ControllerAction action)
    {
        if (_state.Navigation.CurrentScreenId == ScreenIds.HomeTiles)
        {
            ActivateHomeTile(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.MediaFmStations)
        {
            ActivateFmStation(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId is ScreenIds.SpotifyNowPlaying or ScreenIds.SpotifyRoot)
        {
            ActivateSpotifyNav(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId is ScreenIds.SpotifyApps or ScreenIds.SpotifyBrowse
            or ScreenIds.SpotifyActions or ScreenIds.SpotifyShuffle)
        {
            ActivateSpotifySubmenu(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.YoutubeNowPlaying)
        {
            if (PublishRenderedRow(action))
            {
                return;
            }

            ActivateYoutubeNav(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId is ScreenIds.YoutubeBrowse or ScreenIds.YoutubeActions)
        {
            if (PublishRenderedRow(action))
            {
                return;
            }

            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: _state.Navigation.SelectedItemId,
                trigger: action.ToString(),
                reason: "YouTube browse item (Partial stub)",
                payloadSummary: _state.Navigation.SelectedItemId,
                implementation: ImplementationStatus.Partial);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.BluetoothMedia)
        {
            if (PublishRenderedRow(action))
            {
                return;
            }

            ActivateBluetoothMediaNav(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.PhoneApp)
        {
            if (PublishRenderedRow(action))
            {
                return;
            }

            ActivatePhoneAppNav(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.AudibleNowPlaying)
        {
            if (PublishRenderedRow(action))
            {
                return;
            }

            ActivateAudibleNav(action);
            return;
        }

        if (FieldMenuCatalog.TryGet(_state.Navigation.CurrentScreenId, out _))
        {
            ActivateFieldScreen(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.Communication)
        {
            ActivateCommunicationItem(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.BluetoothMediaDevices)
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: _state.Navigation.SelectedItemId,
                trigger: action.ToString(),
                reason: "Bluetooth media device list (Partial)",
                payloadSummary: _state.Navigation.SelectedItemId,
                implementation: ImplementationStatus.Partial);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.BluetoothConnecting)
        {
            // FIELD: Abbrechen → back one menu step (peer stays focused).
            NavigateBack(action);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.BluetoothNewDeviceHint)
        {
            // FIELD: OK acknowledges disconnect warning; discovery flow still Partial.
            NavigateBack(action);
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                trigger: action.ToString(),
                reason: "OK on new-device disconnect hint (discovery UNKNOWN)",
                implementation: ImplementationStatus.Partial);
            return;
        }

        if (_state.Navigation.CurrentScreenId == ScreenIds.MediaDevices)
        {
            ActivateManageDevicesItem(action);
            return;
        }

        if (TryOpenPhonePlaylist(action))
        {
            return;
        }

        if (_state.Navigation.CurrentScreenId != ScreenIds.MediaSources)
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Debug,
                stateBefore: _state.Navigation.SelectedItemId,
                trigger: action.ToString(),
                reason: $"Press not bound on {_state.Navigation.CurrentScreenId}",
                implementation: ImplementationStatus.NotImplemented);
            return;
        }

        var selectedId = _state.Navigation.SelectedItemId;
        var source = _state.Media.Sources.FirstOrDefault(s =>
            string.Equals(s.Id, selectedId, StringComparison.Ordinal));
        if (source is null)
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: "No selected media item",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        if (string.Equals(source.Id, FakeMediaSourceProvider.ManageDevicesId, StringComparison.Ordinal))
        {
            OpenManageDevices(action);
            return;
        }

        if (string.Equals(source.Id, FakeMediaSourceProvider.AppsMenuId, StringComparison.Ordinal))
        {
            OpenFieldScreen(action, ScreenIds.MediaApps, null);
            return;
        }

        if (string.Equals(source.Kind, "menu", StringComparison.Ordinal))
        {
            _noticeTitle = source.Label;
            OpenFieldScreen(action, ScreenIds.Notice, null);
            return;
        }

        if (string.Equals(source.Id, FakeMediaSourceProvider.FmId, StringComparison.Ordinal))
        {
            OpenFmStationList(action, source);
            return;
        }

        if (TryOpenPhoneMusic(action))
        {
            return;
        }

        // am_registerApp rows (app.youtube, …). source.youtube is the manual catalog entry below.
        if (source.Id.StartsWith("app.", StringComparison.Ordinal))
        {
            OpenRegisteredPhoneApp(action, source.Id);
            return;
        }

        if (string.Equals(source.Id, FakeMediaSourceProvider.SpotifyId, StringComparison.Ordinal))
        {
            OpenSpotifyNowPlaying(action);
            return;
        }

        // Wire-registered PiDrive (am_registerApp) → Now Playing / menu shell, not BT pairing.
        if (string.Equals(source.Id, FakeMediaSourceProvider.PiDriveId, StringComparison.Ordinal))
        {
            OpenNowPlaying(action, source);
            return;
        }

        if (string.Equals(source.Id, FakeMediaSourceProvider.YoutubeId, StringComparison.Ordinal))
        {
            OpenConnectedAppShell(
                action,
                ScreenIds.YoutubeNowPlaying,
                FakeMediaSourceProvider.YoutubeId,
                "youtube.nav.now");
            return;
        }

        if (string.Equals(source.Id, FakeMediaSourceProvider.BluetoothId, StringComparison.Ordinal))
        {
            OpenConnectedAppShell(
                action,
                ScreenIds.BluetoothMedia,
                FakeMediaSourceProvider.BluetoothId,
                "bluetooth.nav.now");
            return;
        }

        // Operator: Press BT device → HU starts automatic pairing/coupling.
        if (FakeNowPlayingProvider.IsBluetoothAudio(source))
        {
            BeginBluetoothPairing(action, source);
            return;
        }

        OpenNowPlaying(action, source);
    }

    private void BeginBluetoothPairing(ControllerAction action, MediaSource source)
    {
        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack.Append(before).ToList();
        var realBt = UsesRealBluetoothPairing;
        _state = _state with
        {
            Media = _state.Media with
            {
                PairingPeerId = source.Id,
                PairingPeerLabel = source.Label,
                PairingStartedAt = _clock.UtcNow
            },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = ScreenIds.BluetoothConnecting,
                Stack = stack,
                SelectedItemId = "bt.cancel",
                ActiveArea = "media"
            }
        };

        Publish(
            "bt-pairing-started",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: source.Id,
            trigger: action.ToString(),
            reason: realBt
                ? "HU real BT connect (ACL + BCL/AAIdrive session)"
                : source.Nearby
                    ? "HU automatic Bluetooth coupling when peer nearby"
                    : "HU attempts coupling; peer not in range (lab)",
            payloadSummary: source.Label,
            implementation: realBt ? ImplementationStatus.Partial : ImplementationStatus.Partial);

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.BluetoothConnecting,
            trigger: action.ToString(),
            reason: "Verbindung über Bluetooth…",
            payloadSummary: source.Label,
            implementation: ImplementationStatus.Partial);

        if (realBt)
        {
            // Outside lock would be nicer, but BeginConnect is fire-and-forget; call while still held
            // is OK if backend only schedules work.
            _pairingBackend!.BeginConnect(source.Id, source.Label);
        }
    }

    /// <summary>
    /// After settle: nearby → now-playing; not available → back one menu step (Media/Radio list).
    /// Skipped when a real BT backend owns the outcome.
    /// Must run under <see cref="_gate"/>.
    /// </summary>
    private void AdvanceBluetoothPairingIfDue()
    {
        if (UsesRealBluetoothPairing)
        {
            return;
        }

        if (_state.Navigation.CurrentScreenId != ScreenIds.BluetoothConnecting
            || _state.Media.PairingPeerId is null
            || _state.Media.PairingStartedAt is null)
        {
            return;
        }

        if (_clock.UtcNow - _state.Media.PairingStartedAt.Value < BluetoothPairingSettle)
        {
            return;
        }

        var peerId = _state.Media.PairingPeerId;
        var source = _state.Media.Sources.FirstOrDefault(s =>
            string.Equals(s.Id, peerId, StringComparison.Ordinal));
        if (source is null)
        {
            FailBluetoothPairing(ControllerAction.BluetoothPairingFailed, "Pairing peer missing from catalog");
            return;
        }

        if (source.Nearby)
        {
            CompleteBluetoothPairing(ControllerAction.BluetoothPairingContinue);
        }
        else
        {
            FailBluetoothPairing(
                ControllerAction.BluetoothPairingFailed,
                "Peer not available / pairing failed → back one menu step");
        }
    }

    private void CompleteBluetoothPairing(ControllerAction action)
    {
        var peerId = _state.Media.PairingPeerId;
        if (_state.Navigation.CurrentScreenId != ScreenIds.BluetoothConnecting
            || string.IsNullOrWhiteSpace(peerId))
        {
            Publish(
                "bt-pairing-ignored",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: "No pending BT pairing",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        var source = _state.Media.Sources.FirstOrDefault(s =>
            string.Equals(s.Id, peerId, StringComparison.Ordinal));
        if (source is null)
        {
            FailBluetoothPairing(action, "Pairing peer missing from catalog");
            return;
        }

        Publish(
            "bt-paired",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: peerId,
            stateAfter: source.Id,
            trigger: action.ToString(),
            reason: UsesRealBluetoothPairing
                ? "Real BT pairing completed (ACL + BCL session)"
                : "Automatic pairing completed (lab stub)",
            payloadSummary: source.Label,
            implementation: ImplementationStatus.Partial);

        var nowPlaying = FakeNowPlayingProvider.ForSource(source);
        // Stay above MediaSources on stack (already pushed when pairing began).
        _state = _state with
        {
            Media = _state.Media with
            {
                ActiveSourceId = source.Id,
                NowPlaying = nowPlaying,
                Devices = FakeManageDevicesProvider.CreateDevices(source.Id),
                PairingPeerId = null,
                PairingPeerLabel = null,
                PairingStartedAt = null
            },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = ScreenIds.MediaNowPlaying,
                SelectedItemId = null,
                ActiveArea = "media"
            },
            LastUpdate = _clock.UtcNow
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: ScreenIds.BluetoothConnecting,
            stateAfter: ScreenIds.MediaNowPlaying,
            trigger: action.ToString(),
            reason: $"Paired → metadata ({source.Label})",
            payloadSummary: nowPlaying.HeaderTitle,
            implementation: ImplementationStatus.Partial);
    }

    /// <summary>
    /// FIELD: device unavailable / pairing fails → leave dialog, Media/Radio list with peer still focused.
    /// </summary>
    private void FailBluetoothPairing(ControllerAction action, string reason)
    {
        var peerId = _state.Media.PairingPeerId;
        var peerLabel = _state.Media.PairingPeerLabel;
        if (_state.Navigation.CurrentScreenId != ScreenIds.BluetoothConnecting
            || string.IsNullOrWhiteSpace(peerId))
        {
            Publish(
                "bt-pairing-ignored",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: "No pending BT pairing to fail",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        // Stop in-flight real connect if UI timed out / failed independently.
        if (UsesRealBluetoothPairing)
        {
            _pairingBackend!.CancelConnect();
        }

        var focus = IndexOfSelectable(_state.Media.Sources, peerId);
        if (focus < 0)
        {
            focus = 0;
        }

        var stack = _state.Navigation.Stack;
        var parent = stack.Count > 0 ? stack[^1] : ScreenIds.MediaSources;
        var remaining = stack.Count > 0 ? stack.Take(stack.Count - 1).ToList() : stack;

        Publish(
            "bt-pairing-failed",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: peerId,
            stateAfter: parent,
            trigger: action.ToString(),
            reason: reason,
            payloadSummary: peerLabel,
            implementation: ImplementationStatus.Partial);

        _state = _state with
        {
            Media = _state.Media with
            {
                Devices = FakeManageDevicesProvider.CreateDevices(null),
                PairingPeerId = null,
                PairingPeerLabel = null,
                PairingStartedAt = null
            },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = parent,
                Stack = remaining,
                SelectedItemId = peerId,
                FocusIndex = focus,
                ActiveArea = "media"
            },
            LastUpdate = _clock.UtcNow
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: ScreenIds.BluetoothConnecting,
            stateAfter: parent,
            trigger: action.ToString(),
            reason: "Pairing failed → back one menu step",
            payloadSummary: peerLabel,
            implementation: ImplementationStatus.Partial);
    }

    private void CancelBluetoothPairing(ControllerAction action, string reason)
    {
        if (UsesRealBluetoothPairing)
        {
            _pairingBackend!.CancelConnect();
        }

        var peer = _state.Media.PairingPeerLabel;
        _state = _state with
        {
            Media = _state.Media with
            {
                Devices = FakeManageDevicesProvider.CreateDevices(ResolveConnectedDeviceId()),
                PairingPeerId = null,
                PairingPeerLabel = null,
                PairingStartedAt = null
            }
        };
        Publish(
            "bt-pairing-cancelled",
            "runtime",
            DiagnosticSeverity.Info,
            trigger: action.ToString(),
            reason: reason,
            payloadSummary: peer,
            implementation: ImplementationStatus.Partial);
    }

    private void OpenNowPlaying(ControllerAction action, MediaSource source)
    {
        var nowPlaying = FakeNowPlayingProvider.ForSource(source);
        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack.Append(ScreenIds.MediaSources).ToList();
        _state = _state with
        {
            Media = _state.Media with
            {
                ActiveSourceId = source.Id,
                NowPlaying = nowPlaying
            },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = ScreenIds.MediaNowPlaying,
                Stack = stack,
                SelectedItemId = null,
                ActiveArea = "media"
            }
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.MediaNowPlaying,
            trigger: action.ToString(),
            reason: $"Activate {source.Label} → metadata/now-playing",
            payloadSummary: nowPlaying.HeaderTitle,
            implementation: ImplementationStatus.Partial);
    }

    /// <summary>
    /// FIELD Spotify shell (left menu + NP). Prefers live Music RHMI NP when present.
    /// </summary>
    private void OpenSpotifyNowPlaying(ControllerAction action)
    {
        var before = _state.Navigation.CurrentScreenId;
        var wireNp = _state.Media.NowPlaying;
        var nowPlaying = wireNp is not null
            && (string.Equals(wireNp.SourceId, FakeMediaSourceProvider.SpotifyId, StringComparison.Ordinal)
                || string.Equals(wireNp.HeaderTitle, "Spotify", StringComparison.OrdinalIgnoreCase))
            ? wireNp
            : FakeNowPlayingProvider.ForSource(new MediaSource(
                FakeMediaSourceProvider.SpotifyId,
                "Spotify",
                "spotify",
                "source"));

        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != ScreenIds.MediaSources)
        {
            stack = stack.Append(ScreenIds.MediaSources).ToList();
        }

        _state = _state with
        {
            Media = _state.Media with
            {
                ActiveSourceId = FakeMediaSourceProvider.SpotifyId,
                NowPlaying = nowPlaying,
                AaidriveConnected = true
            },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = ScreenIds.SpotifyNowPlaying,
                Stack = stack,
                SelectedItemId = SpotifyNowPlayingScreenProjector.NavNowPlaying,
                FocusIndex = 2,
                ActiveArea = "media"
            },
            LastUpdate = _clock.UtcNow
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.SpotifyNowPlaying,
            trigger: action.ToString(),
            reason: "Activate Spotify → left menu + Now Playing (FIELD)",
            payloadSummary: $"{nowPlaying.Artist}|{nowPlaying.TrackTitle}",
            implementation: ImplementationStatus.Partial);
    }

    private void ActivateSpotifyNav(ControllerAction action)
    {
        if (ActivateToolbarRole(action))
        {
            return;
        }

        var id = _state.Navigation.SelectedItemId;
        if (string.Equals(id, SpotifyNowPlayingScreenProjector.NavBack, StringComparison.Ordinal))
        {
            NavigateBack(action);
            return;
        }

        if (string.Equals(id, SpotifyNowPlayingScreenProjector.NavNowPlaying, StringComparison.Ordinal))
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: id,
                trigger: action.ToString(),
                reason: "Spotify Aktuelle Wiedergabe (shell)",
                payloadSummary: id,
                implementation: ImplementationStatus.Partial);
            return;
        }

        var target = id switch
        {
            SpotifyNowPlayingScreenProjector.NavApps => ScreenIds.SpotifyApps,
            SpotifyNowPlayingScreenProjector.NavBrowse => ScreenIds.SpotifyBrowse,
            SpotifyNowPlayingScreenProjector.NavActions => ScreenIds.SpotifyActions,
            SpotifyNowPlayingScreenProjector.NavShuffle => ScreenIds.SpotifyShuffle,
            _ => null
        };
        if (target is null)
        {
            return;
        }

        OpenSpotifySubmenu(action, target);
    }

    private void OpenSpotifySubmenu(ControllerAction action, string screenId)
    {
        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != ScreenIds.SpotifyNowPlaying)
        {
            stack = stack.Append(ScreenIds.SpotifyNowPlaying).ToList();
        }

        // Seed selection from projector defaults.
        var probe = _state with
        {
            Navigation = _state.Navigation with
            {
                CurrentScreenId = screenId,
                Stack = stack,
                SelectedItemId = null
            }
        };
        var projected = SpotifySubmenuScreenProjector.Project(probe);
        _state = _state with
        {
            Navigation = _state.Navigation with
            {
                CurrentScreenId = screenId,
                Stack = stack,
                SelectedItemId = projected.SelectedItemId,
                FocusIndex = 0,
                ActiveArea = "media"
            },
            LastUpdate = _clock.UtcNow
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: screenId,
            trigger: action.ToString(),
            reason: $"Spotify → {projected.Title}",
            payloadSummary: string.Join(",", projected.Items.Select(i => i.Label).Take(6)),
            implementation: ImplementationStatus.Partial);
    }

    private void ActivateSpotifySubmenu(ControllerAction action)
    {
        if (PublishRenderedRow(action))
        {
            return;
        }

        var id = _state.Navigation.SelectedItemId;
        if (id is "spotify.action.next" or "spotify.action.prev")
        {
            var next = id == "spotify.action.next";
            var sent = _phoneAv?.SkipTrack(next) == true;
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: id,
                trigger: action.ToString(),
                reason: sent
                    ? (next
                        ? "av_multimediaButtonEvent AV_EVENT_SKIP_UP"
                        : "av_multimediaButtonEvent AV_EVENT_SKIP_DOWN")
                    : "kein AV-Client für av_multimediaButtonEvent",
                payloadSummary: id,
                implementation: sent ? ImplementationStatus.Implemented : ImplementationStatus.Partial);
            return;
        }

        if (id is not null && IsPhoneMusicRow(id))
        {
            OpenLiveMusicFromApps(action);
            return;
        }

        if (id is not null && id.StartsWith("app.", StringComparison.Ordinal))
        {
            OpenRegisteredPhoneApp(action, id);
            return;
        }

        // Selectable actions: acknowledge; meta rows no-op; no fake wire toggles.
        Publish(
            "item-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: id,
            trigger: action.ToString(),
            reason: "Spotify submenu item (local FIELD stub / live AM list)",
            payloadSummary: id,
            implementation: ImplementationStatus.Partial);
    }

    private bool IsPhoneMusicRow(string id)
    {
        if (string.Equals(id, "app.music", StringComparison.Ordinal))
        {
            return true;
        }

        var music = _state.Media.PhoneSession?.Music;
        return music is not null
            && string.Equals(id, music.SourceId, StringComparison.Ordinal)
            && !id.StartsWith("app.", StringComparison.Ordinal);
    }

    private void OpenLiveMusicFromApps(ControllerAction action)
    {
        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != ScreenIds.SpotifyApps)
        {
            stack = stack.Append(ScreenIds.SpotifyApps).ToList();
        }

        _pinnedSourceId = null;
        var musicId = _state.Media.PhoneSession?.Music?.SourceId ?? _state.Media.ActiveSourceId;
        _state = _state with
        {
            Media = _state.Media with { ActiveSourceId = musicId },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = ScreenIds.SpotifyNowPlaying,
                Stack = stack,
                SelectedItemId = SpotifyNowPlayingScreenProjector.NavNowPlaying,
                FocusIndex = 2,
                ActiveArea = "media"
            },
            LastUpdate = _clock.UtcNow
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.SpotifyNowPlaying,
            trigger: action.ToString(),
            reason: "Handy-Musik → Spotify-Menü mit Cover",
            payloadSummary: _state.Media.NowPlaying?.TrackTitle,
            implementation: ImplementationStatus.Implemented);
    }

    private ScreenModel ProjectAppShellOrLayout(
        string screenId,
        string title,
        string header,
        IReadOnlyList<ConnectedAppShellScreenProjector.NavSpec> shellNav,
        string selectedFallback,
        EvidenceMetadata shellEvidence,
        NowPlayingInfo? fallback = null)
    {
        var menu = MatchMenu(_state.Media.PhoneSession?.Menus, title);
        if (menu is not null && !IsSharedMusicMenu(menu))
        {
            return ProjectRenderedMenu(screenId, title, menu);
        }

        var toolbar = PhoneMusicMenus.Toolbar(_state.Media.PhoneSession?.Menus);
        if (toolbar is not null)
        {
            var nav = PhoneMusicMenus.ToolbarNav(toolbar);
            var selected = nav.FirstOrDefault(item => item.Id.EndsWith(".now", StringComparison.Ordinal))?.Id
                ?? selectedFallback;
            return ConnectedAppShellScreenProjector.Project(
                _state,
                screenId,
                title,
                header,
                nav,
                selected,
                shellEvidence,
                fallback);
        }

        return ConnectedAppShellScreenProjector.Project(
            _state,
            screenId,
            title,
            header,
            shellNav,
            selectedFallback,
            shellEvidence,
            fallback);
    }

    private ScreenModel ProjectRenderedMenu(string screenId, string label, RhmiMenu menu)
    {
        var items = menu.Rows.Select(row => new MenuItem(
            Id: RenderedRowId(screenId, row),
            Label: row.Label,
            Type: row.Selectable ? "rhmi" : "section",
            Enabled: row.Enabled,
            Selectable: row.Selectable && row.Enabled)).ToList();
        var selected = _state.Navigation.SelectedItemId;
        if (items.All(item => item.Id != selected))
        {
            selected = items.FirstOrDefault(item => item.Selectable)?.Id;
        }

        var parent = _state.Navigation.Stack.Count > 0 ? _state.Navigation.Stack[^1] : null;
        return new ScreenModel(
            Id: screenId,
            Title: string.IsNullOrWhiteSpace(menu.Title) ? label : menu.Title,
            Layout: "list",
            ParentScreenId: parent,
            Items: items,
            SelectedItemId: selected,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: EvidenceMetadata.Fact(
                "rhmi_setResource DESCRIPTION",
                "Menü aus dem übertragenen Layout"));
    }

    private IReadOnlyList<(string Id, bool Enabled, bool Selectable)>? RenderedEntries(string screenId, string label)
    {
        var menu = MatchMenu(_state.Media.PhoneSession?.Menus, label);
        if (menu is null)
        {
            return null;
        }

        return menu.Rows
            .Select(row => (RenderedRowId(screenId, row), row.Enabled, row.Selectable && row.Enabled))
            .ToList();
    }

    private NavigationState AlignRenderedSelection(NavigationState nav, PhoneMediaSession session)
    {
        var label = nav.CurrentScreenId switch
        {
            ScreenIds.YoutubeNowPlaying => "YouTube",
            ScreenIds.AudibleNowPlaying => "Audible",
            ScreenIds.BluetoothMedia => "Bluetooth",
            ScreenIds.PhoneApp => _openedPhoneAppLabel,
            _ => null
        };
        var menu = MatchMenu(session.Menus, label);
        if (menu is null)
        {
            return nav;
        }

        var index = IndexOfSelectableRow(menu);
        if (index < 0)
        {
            return nav;
        }

        var rowId = RenderedRowId(nav.CurrentScreenId, menu.Rows[index]);
        if (nav.SelectedItemId is not null
            && menu.Rows.Any(row => RenderedRowId(nav.CurrentScreenId, row) == nav.SelectedItemId))
        {
            return nav;
        }

        return nav with { SelectedItemId = rowId, FocusIndex = index };
    }

    private bool PublishRenderedRow(ControllerAction action)
    {
        var id = _state.Navigation.SelectedItemId;
        if (id is null || !id.Contains(".rhmi.", StringComparison.Ordinal))
        {
            return false;
        }

        var rowId = id[(id.IndexOf(".rhmi.", StringComparison.Ordinal) + ".rhmi.".Length)..];
        RhmiMenuRow? row = null;
        RhmiMenu? menu = null;
        foreach (var candidate in _state.Media.PhoneSession?.Menus ?? Array.Empty<RhmiMenu>())
        {
            row = candidate.Rows.FirstOrDefault(r => r.Id == rowId);
            if (row is not null)
            {
                menu = candidate;
                break;
            }
        }

        var handle = TryParseRhmiHandle(menu?.Key) ?? _state.Media.PhoneSession?.MusicHandle;
        var press = action == ControllerAction.Press;
        var actionId = press ? row?.WirePressActionId : row?.WireSelectActionId;
        int? componentId = TryParseRhmiComponentId(rowId);
        var sent = handle is int h && actionId is int aid
            && _phoneAv?.SendRhmiAction(h, aid, componentId) == true;

        Publish(
            "item-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: id,
            trigger: action.ToString(),
            reason: sent
                ? $"rhmi_onActionEvent actionId={actionId} handle={handle}"
                : "Menüzeile aus dem Handy-Layout" + (actionId is null ? " (keine Wire-Action)" : " (TX nicht gesendet)"),
            payloadSummary: id,
            implementation: sent ? ImplementationStatus.Implemented : ImplementationStatus.Partial);
        return true;
    }

    private static int? TryParseRhmiHandle(string? menuKey)
    {
        if (string.IsNullOrWhiteSpace(menuKey))
        {
            return null;
        }

        var head = menuKey.Split(':', 2)[0];
        return int.TryParse(head, out var handle) ? handle : null;
    }

    private static int? TryParseRhmiComponentId(string rowId)
    {
        var dot = rowId.IndexOf('.', StringComparison.Ordinal);
        if (dot <= 0)
        {
            return int.TryParse(rowId, out var solo) ? solo : null;
        }

        return int.TryParse(rowId[..dot], out var componentId) ? componentId : null;
    }

    private static RhmiMenu? MatchMenu(IReadOnlyList<RhmiMenu>? menus, string? label)
    {
        if (menus is null || menus.Count == 0 || string.IsNullOrWhiteSpace(label))
        {
            return null;
        }

        var needles = label
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(word => word.Length >= 4)
            .ToArray();
        if (needles.Length == 0)
        {
            return null;
        }

        foreach (var menu in menus)
        {
            if (menu.Rows.Count == 0)
            {
                continue;
            }

            if (Hits(menu.Title, needles) || Hits(menu.AppId, needles))
            {
                return menu;
            }
        }

        return null;
    }

    private static bool Hits(string? text, string[] needles)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        if (text.Contains(string.Concat(needles), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        foreach (var needle in needles)
        {
            if (text.Contains(needle, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static int IndexOfSelectableRow(RhmiMenu menu)
    {
        for (var i = 0; i < menu.Rows.Count; i++)
        {
            if (menu.Rows[i].Selectable && menu.Rows[i].Enabled)
            {
                return i;
            }
        }

        return -1;
    }

    private static string RenderedRowId(string screenId, RhmiMenuRow row) =>
        screenId + ".rhmi." + row.Id;

    private void OpenRegisteredPhoneApp(ControllerAction action, string id)
    {
        var label = _state.Media.Sources
            .FirstOrDefault(source => string.Equals(source.Id, id, StringComparison.Ordinal))
            ?.Label ?? id;
        var sent = _phoneAv?.StartApp(id) == true;
        var before = _state.Navigation.CurrentScreenId;
        _pinnedSourceId = id;
        string screenId;
        string selected;
        int focus;
        if (id.Contains("youtube", StringComparison.OrdinalIgnoreCase)
            || label.Contains("youtube", StringComparison.OrdinalIgnoreCase))
        {
            _openedPhoneAppLabel = null;
            screenId = ScreenIds.YoutubeNowPlaying;
            selected = "youtube.nav.now";
            focus = 2;
        }
        else if (id.Contains("audible", StringComparison.OrdinalIgnoreCase)
            || label.Contains("audible", StringComparison.OrdinalIgnoreCase))
        {
            _openedPhoneAppLabel = null;
            screenId = ScreenIds.AudibleNowPlaying;
            selected = "audible.nav.now";
            focus = 2;
        }
        else if (id.Contains("bluetooth", StringComparison.OrdinalIgnoreCase)
            || label.Contains("bluetooth", StringComparison.OrdinalIgnoreCase))
        {
            _openedPhoneAppLabel = null;
            screenId = ScreenIds.BluetoothMedia;
            selected = "bluetooth.nav.now";
            focus = 1;
        }
        else
        {
            _openedPhoneAppLabel = label;
            screenId = ScreenIds.PhoneApp;
            selected = "phone.app.now";
            focus = 0;
        }

        var rendered = MatchMenu(_state.Media.PhoneSession?.Menus, label);
        if (rendered is not null && !IsSharedMusicMenu(rendered))
        {
            var rowIndex = IndexOfSelectableRow(rendered);
            if (rowIndex >= 0)
            {
                selected = RenderedRowId(screenId, rendered.Rows[rowIndex]);
                focus = rowIndex;
            }
        }
        else
        {
            SelectToolbarRow(ref selected, ref focus);
        }

        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != before)
        {
            stack = stack.Append(before).ToList();
        }

        _state = _state with
        {
            Media = _state.Media with { ActiveSourceId = id },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = screenId,
                Stack = stack,
                SelectedItemId = selected,
                FocusIndex = focus,
                ActiveArea = "media"
            },
            LastUpdate = _clock.UtcNow
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: screenId,
            trigger: action.ToString(),
            reason: sent
                ? $"am_onAppEvent AM_APP_START {label}; Folgebildschirm ist Vorschau, F20-Reaktion nicht gemessen"
                : $"App-Ansicht ohne AM-Client ({label})",
            payloadSummary: id,
            implementation: sent ? ImplementationStatus.Implemented : ImplementationStatus.Partial);
    }

    private void ActivatePhoneAppNav(ControllerAction action)
    {
        var id = _state.Navigation.SelectedItemId;
        if (string.Equals(id, "phone.app.back", StringComparison.Ordinal))
        {
            NavigateBack(action);
            return;
        }

        Publish(
            "item-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: id,
            trigger: action.ToString(),
            reason: "Phone-App Wiedergabe (shell)",
            payloadSummary: _openedPhoneAppLabel,
            implementation: ImplementationStatus.Partial);
    }

    private void OpenConnectedAppShell(
        ControllerAction action,
        string screenId,
        string sourceId,
        string defaultNavId)
    {
        var before = _state.Navigation.CurrentScreenId;
        var source = _state.Media.Sources.First(s =>
            string.Equals(s.Id, sourceId, StringComparison.Ordinal));
        var wireNp = _state.Media.NowPlaying;
        var nowPlaying = wireNp is not null
            && string.Equals(wireNp.SourceId, sourceId, StringComparison.Ordinal)
            ? wireNp
            : FakeNowPlayingProvider.ForSource(source);

        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != ScreenIds.MediaSources)
        {
            stack = stack.Append(ScreenIds.MediaSources).ToList();
        }

        _state = _state with
        {
            Media = _state.Media with
            {
                ActiveSourceId = sourceId,
                NowPlaying = nowPlaying,
                AaidriveConnected = true
            },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = screenId,
                Stack = stack,
                SelectedItemId = defaultNavId,
                FocusIndex = 0,
                ActiveArea = "media"
            },
            LastUpdate = _clock.UtcNow
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: screenId,
            trigger: action.ToString(),
            reason: $"Activate {source.Label} → app shell + Now Playing",
            payloadSummary: $"{nowPlaying.Artist}|{nowPlaying.TrackTitle}",
            implementation: ImplementationStatus.Partial);
    }

    private void ActivateYoutubeNav(ControllerAction action)
    {
        if (ActivateToolbarRole(action))
        {
            return;
        }

        var id = _state.Navigation.SelectedItemId;
        if (string.Equals(id, "youtube.nav.back", StringComparison.Ordinal))
        {
            NavigateBack(action);
            return;
        }

        if (string.Equals(id, "youtube.nav.search", StringComparison.Ordinal)
            || string.Equals(id, "youtube.nav.library", StringComparison.Ordinal)
            || string.Equals(id, "youtube.nav.home", StringComparison.Ordinal))
        {
            OpenSimpleSubmenu(
                action,
                ScreenIds.YoutubeBrowse,
                ScreenIds.YoutubeNowPlaying,
                ProjectMusicPage(ScreenIds.YoutubeBrowse, "browse", "Durchsuchen", ScreenIds.YoutubeNowPlaying));
            return;
        }

        Publish(
            "item-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: id,
            trigger: action.ToString(),
            reason: "YouTube Wiedergabe (shell)",
            payloadSummary: id,
            implementation: ImplementationStatus.Partial);
    }

    private void ActivateBluetoothMediaNav(ControllerAction action)
    {
        var id = _state.Navigation.SelectedItemId;
        if (string.Equals(id, "bluetooth.nav.back", StringComparison.Ordinal))
        {
            NavigateBack(action);
            return;
        }

        if (string.Equals(id, "bluetooth.nav.devices", StringComparison.Ordinal)
            || string.Equals(id, "bluetooth.nav.settings", StringComparison.Ordinal))
        {
            OpenSimpleSubmenu(
                action,
                ScreenIds.BluetoothMediaDevices,
                ScreenIds.BluetoothMedia,
                ProjectBluetoothMediaDevices());
            return;
        }

        Publish(
            "item-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: id,
            trigger: action.ToString(),
            reason: "Bluetooth Wiedergabe (shell)",
            payloadSummary: id,
            implementation: ImplementationStatus.Partial);
    }

    private void OpenSimpleSubmenu(
        ControllerAction action,
        string screenId,
        string parentScreenId,
        ScreenModel projected)
    {
        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != parentScreenId)
        {
            stack = stack.Append(parentScreenId).ToList();
        }

        _state = _state with
        {
            Navigation = _state.Navigation with
            {
                CurrentScreenId = screenId,
                Stack = stack,
                SelectedItemId = projected.SelectedItemId,
                FocusIndex = 0,
                ActiveArea = "media"
            },
            LastUpdate = _clock.UtcNow
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: screenId,
            trigger: action.ToString(),
            reason: $"App shell → {projected.Title}",
            payloadSummary: string.Join(",", projected.Items.Select(i => i.Label).Take(6)),
            implementation: ImplementationStatus.Partial);
    }

    private bool ActivateToolbarRole(ControllerAction action)
    {
        var id = _state.Navigation.SelectedItemId;
        if (id is null || !id.StartsWith("music.", StringComparison.Ordinal))
        {
            return false;
        }

        var role = PhoneMusicMenus.Role(id);
        if (role is null)
        {
            return false;
        }

        switch (role)
        {
            case "apps":
                OpenFieldScreen(action, ScreenIds.MediaApps, null);
                return true;
            case "browse":
                OpenMusicPage(action, "browse");
                return true;
            case "actions":
                OpenMusicPage(action, "actions");
                return true;
            case "prev":
                SendSkip(action, next: false);
                return true;
            case "next":
                SendSkip(action, next: true);
                return true;
            default:
                Publish(
                    "item-activated",
                    "runtime",
                    DiagnosticSeverity.Info,
                    stateBefore: id,
                    trigger: action.ToString(),
                    reason: "Eintrag der AAIdrive-Leiste",
                    payloadSummary: role,
                    implementation: ImplementationStatus.Partial);
                return true;
        }
    }

    private void OpenMusicPage(ControllerAction action, string role)
    {
        var current = _state.Navigation.CurrentScreenId;
        if (current == ScreenIds.SpotifyNowPlaying || current == ScreenIds.SpotifyRoot)
        {
            OpenSpotifySubmenu(
                action,
                role == "actions" ? ScreenIds.SpotifyActions : ScreenIds.SpotifyBrowse);
            return;
        }

        var screen = current == ScreenIds.AudibleNowPlaying
            ? role == "actions" ? ScreenIds.AudibleActions : ScreenIds.AudibleBrowse
            : role == "actions" ? ScreenIds.YoutubeActions : ScreenIds.YoutubeBrowse;
        var title = role == "actions" ? "Aktionen" : "Durchsuchen";
        var parent = current == ScreenIds.AudibleNowPlaying
            ? ScreenIds.AudibleNowPlaying
            : ScreenIds.YoutubeNowPlaying;
        if (current == ScreenIds.AudibleNowPlaying)
        {
            OpenFieldScreen(action, screen, null);
            return;
        }

        OpenSimpleSubmenu(action, screen, parent, ProjectMusicPage(screen, role, title, parent));
    }

    private void SendSkip(ControllerAction action, bool next)
    {
        var sent = _phoneAv?.SkipTrack(next) == true;
        Publish(
            "item-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: _state.Navigation.SelectedItemId,
            trigger: action.ToString(),
            reason: sent
                ? (next
                    ? "av_multimediaButtonEvent AV_EVENT_SKIP_UP"
                    : "av_multimediaButtonEvent AV_EVENT_SKIP_DOWN")
                : "Skip ohne AV-Client",
            payloadSummary: _state.Navigation.SelectedItemId,
            implementation: sent ? ImplementationStatus.Implemented : ImplementationStatus.Partial);
    }

    private ScreenModel ProjectMusicPage(string screenId, string role, string title, string parent) =>
        PhoneMusicMenus.PageScreen(_state, screenId, role, title, parent)
        ?? new ScreenModel(
            screenId,
            title,
            "list",
            parent,
            [
                new(screenId + ".wait", "Warte auf die Liste vom Handy", "value", true, false)
            ],
            screenId + ".wait",
            NavigationHints: new ScreenNavigationHints(ShowBack: true));

    private IReadOnlyList<MenuItem>? ToolbarMenuItems()
    {
        var toolbar = PhoneMusicMenus.Toolbar(_state.Media.PhoneSession?.Menus);
        if (toolbar is null)
        {
            return null;
        }

        return PhoneMusicMenus.ToolbarNav(toolbar)
            .Select(item => new MenuItem(item.Id, item.Label, "nav", true, true, Icon: item.Icon))
            .ToList();
    }

    private IReadOnlyList<(string Id, bool Enabled, bool Selectable)>? ToolbarEntries()
    {
        var toolbar = PhoneMusicMenus.Toolbar(_state.Media.PhoneSession?.Menus);
        if (toolbar is null)
        {
            return null;
        }

        return toolbar.Rows
            .Select(row => ("music." + row.Id, row.Enabled, row.Selectable && row.Enabled))
            .ToList();
    }

    private static bool IsSharedMusicMenu(RhmiMenu menu) =>
        string.Equals(menu.AppId, PhoneMusicMenus.MusicAppId, StringComparison.Ordinal)
        || menu.Key.Contains(":toolbar:", StringComparison.Ordinal)
        || menu.Key.Contains(":page:", StringComparison.Ordinal);

    private bool SelectToolbarRow(ref string selected, ref int focus)
    {
        var toolbar = PhoneMusicMenus.Toolbar(_state.Media.PhoneSession?.Menus);
        if (toolbar is null || toolbar.Rows.Count == 0)
        {
            return false;
        }

        var index = 0;
        for (var i = 0; i < toolbar.Rows.Count; i++)
        {
            if (toolbar.Rows[i].Id.EndsWith(".now", StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }

        selected = "music." + toolbar.Rows[index].Id;
        focus = index;
        return true;
    }

    private ScreenModel ProjectBluetoothMediaDevices()
    {
        var evidence = EvidenceMetadata.Field(
            "Pictures/media-radio-screen-mirroring-auswahl.jpg",
            notes: "Bluetooth media helper shell (Partial)");
        var devices = (_state.Media.Devices ?? FakeManageDevicesProvider.CreateDevices(null))
            .Select(d => new MenuItem(
                d.Id,
                d.Label,
                "device",
                d.Enabled,
                d.Selectable,
                Icon: "bluetooth",
                Evidence: evidence))
            .ToList();
        if (devices.Count == 0)
        {
            devices =
            [
                new("bluetooth.media.empty", "Keine Geräte", "meta", true, false, Evidence: evidence)
            ];
        }

        devices.Add(new(
            "bluetooth.media.wire",
            "A2DP-Metadaten vom Phone wenn BCL Active",
            "meta",
            true,
            false,
            Evidence: EvidenceMetadata.Unknown("Bluetooth media metadata Partial")));

        var selected = _state.Navigation.SelectedItemId;
        if (selected is null || devices.All(i => i.Id != selected))
        {
            selected = devices.FirstOrDefault(i => i.Selectable)?.Id ?? devices[0].Id;
        }

        return new ScreenModel(
            ScreenIds.BluetoothMediaDevices,
            "Bluetooth",
            "list",
            ScreenIds.BluetoothMedia,
            devices,
            selected,
            Status: "Bluetooth",
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: evidence);
    }

    private void OpenManageDevices(ControllerAction action)
    {
        var connectedId = ResolveConnectedDeviceId();
        var devices = FakeManageDevicesProvider.CreateDevices(connectedId);
        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack.Append(before).ToList();
        _state = _state with
        {
            Media = _state.Media with { Devices = devices },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = ScreenIds.MediaDevices,
                Stack = stack,
                SelectedItemId = FakeManageDevicesProvider.NewDeviceId,
                FocusIndex = 0,
                ActiveArea = "media"
            }
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.MediaDevices,
            trigger: action.ToString(),
            reason: "Mobile Geräte verwalten",
            payloadSummary: "Neues Gerät verbinden",
            implementation: ImplementationStatus.Partial);
    }

    private void ActivateManageDevicesItem(ControllerAction action)
    {
        var selectedId = _state.Navigation.SelectedItemId;
        if (string.Equals(selectedId, FakeManageDevicesProvider.NewDeviceId, StringComparison.Ordinal))
        {
            OpenNewDeviceDisconnectHint(action);
            return;
        }

        var device = (_state.Media.Devices ?? Array.Empty<MobileDevice>())
            .FirstOrDefault(d => string.Equals(d.Id, selectedId, StringComparison.Ordinal));
        if (device is null || device.Role is "section")
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: "No selectable device",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        // Known/connected peer: same lab auto-pair path as Media/Radio BT Press.
        var source = _state.Media.Sources.FirstOrDefault(s =>
            string.Equals(s.Id, device.Id, StringComparison.Ordinal));
        if (source is not null && FakeNowPlayingProvider.IsBluetoothAudio(source))
        {
            BeginBluetoothPairing(action, source);
            return;
        }

        Publish(
            "item-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: device.Id,
            trigger: action.ToString(),
            reason: "Device detail UNKNOWN (no media source / not BT audio)",
            payloadSummary: device.Label,
            implementation: ImplementationStatus.Partial);
    }

    private void OpenNewDeviceDisconnectHint(ControllerAction action)
    {
        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack.Append(ScreenIds.MediaDevices).ToList();
        _state = _state with
        {
            Navigation = _state.Navigation with
            {
                CurrentScreenId = ScreenIds.BluetoothNewDeviceHint,
                Stack = stack,
                SelectedItemId = NewDeviceDisconnectHintScreenProjector.OkId,
                FocusIndex = 0,
                ActiveArea = "media"
            }
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.BluetoothNewDeviceHint,
            trigger: action.ToString(),
            reason: "Neues Gerät verbinden → disconnect-all hint",
            implementation: ImplementationStatus.Partial);
    }

    /// <summary>
    /// Connected peer for Mobile Geräte = active BT audio source only.
    /// Do not invent a photo-baseline OnePlus when FM/AM/CD (or nothing) is active.
    /// </summary>
    private string? ResolveConnectedDeviceId()
    {
        var active = _state.Media.ActiveSourceId;
        var source = _state.Media.Sources.FirstOrDefault(s =>
            string.Equals(s.Id, active, StringComparison.Ordinal));
        if (source is not null && FakeNowPlayingProvider.IsBluetoothAudio(source))
        {
            return source.Id;
        }

        return null;
    }

    private void OpenFmStationList(ControllerAction action, MediaSource source)
    {
        var stations = _state.Media.FmStations is { Count: > 0 } s
            ? s
            : FakeFmStationProvider.CreateDefaultStations();
        var activeStation = _state.Media.ActiveStationId ?? FakeFmStationProvider.AntenneId;
        var nowPlaying = FakeFmStationProvider.CreateDefaultNowPlaying() with
        {
            StatusLine = stations.FirstOrDefault(x =>
                string.Equals(x.Id, activeStation, StringComparison.Ordinal))?.Label ?? "ANTENNE"
        };
        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack.Append(ScreenIds.MediaSources).ToList();
        var focus = 0;
        for (var i = 0; i < stations.Count; i++)
        {
            if (string.Equals(stations[i].Id, activeStation, StringComparison.Ordinal))
            {
                focus = i;
                break;
            }
        }

        _state = _state with
        {
            Media = _state.Media with
            {
                ActiveSourceId = source.Id,
                NowPlaying = nowPlaying,
                FmStations = stations,
                ActiveStationId = activeStation
            },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = ScreenIds.MediaFmStations,
                Stack = stack,
                SelectedItemId = activeStation,
                FocusIndex = focus,
                ActiveArea = "media"
            }
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.MediaFmStations,
            trigger: action.ToString(),
            reason: "Press FM → senderliste (artist/song + stations)",
            payloadSummary: nowPlaying.TrackTitle,
            implementation: ImplementationStatus.Partial);
    }

    private void ActivateFmStation(ControllerAction action)
    {
        var stationId = _state.Navigation.SelectedItemId;
        var station = (_state.Media.FmStations ?? Array.Empty<RadioStation>())
            .FirstOrDefault(s => string.Equals(s.Id, stationId, StringComparison.Ordinal));
        if (station is null)
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: "No FM station selected",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        var previousStation = _state.Media.ActiveStationId;
        var np = _state.Media.NowPlaying ?? FakeFmStationProvider.CreateDefaultNowPlaying();
        _state = _state with
        {
            Media = _state.Media with
            {
                ActiveSourceId = FakeMediaSourceProvider.FmId,
                ActiveStationId = station.Id,
                NowPlaying = np with { StatusLine = station.Label }
            }
        };

        Publish(
            "station-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: previousStation,
            stateAfter: station.Id,
            trigger: action.ToString(),
            payloadSummary: station.Label,
            implementation: ImplementationStatus.Partial);
    }

    private void NavigateBack(ControllerAction action)
    {
        var stack = _state.Navigation.Stack;
        if (stack.Count == 0)
        {
            Publish(
                "navigation-unchanged",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: "Empty navigation stack",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        string? restorePeerId = null;
        var restoreFocus = 0;
        if (_state.Navigation.CurrentScreenId == ScreenIds.BluetoothConnecting
            && _state.Media.PairingPeerId is not null)
        {
            restorePeerId = _state.Media.PairingPeerId;
            restoreFocus = IndexOfSelectable(_state.Media.Sources, restorePeerId);
            if (restoreFocus < 0)
            {
                restoreFocus = 0;
            }

            CancelBluetoothPairing(
                action,
                action == ControllerAction.Press
                    ? "User cancelled pairing (Abbrechen)"
                    : "Back during pairing");
        }

        var parent = stack[^1];
        var remaining = stack.Take(stack.Count - 1).ToList();
        if (restorePeerId is null && parent == ScreenIds.MediaSources)
        {
            var active = _state.Media.ActiveSourceId;
            var index = active is null ? -1 : IndexOfSelectable(_state.Media.Sources, active);
            if (index >= 0)
            {
                restorePeerId = active;
                restoreFocus = index;
            }
            else
            {
                var apps = IndexOfSelectable(_state.Media.Sources, FakeMediaSourceProvider.AppsMenuId);
                if (apps >= 0)
                {
                    restorePeerId = FakeMediaSourceProvider.AppsMenuId;
                    restoreFocus = apps;
                }
            }
        }

        var before = _state.Navigation.CurrentScreenId;
        RestoreFieldSelection(parent, ref restorePeerId, ref restoreFocus);
        _state = _state with
        {
            Navigation = _state.Navigation with
            {
                CurrentScreenId = parent,
                Stack = remaining,
                SelectedItemId = restorePeerId,
                FocusIndex = restoreFocus,
                ActiveArea = AreaFor(parent)
            }
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: parent,
            trigger: action.ToString(),
            reason: "Back",
            implementation: ImplementationStatus.Partial);
    }

    private void NavigateHome(ControllerAction action)
    {
        ClearFieldReturn();
        var before = _state.Navigation.CurrentScreenId;
        _state = _state with
        {
            Navigation = new NavigationState(
                ScreenIds.HomeTiles,
                SelectedItemId: FakeHomeTileProvider.MediaRadioId,
                Stack: Array.Empty<string>(),
                ActiveArea: "home",
                FocusIndex: 0)
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.HomeTiles,
            trigger: action.ToString(),
            reason: "MENU → home.tiles focus Media/Radio",
            payloadSummary: FakeHomeTileProvider.MediaRadioId,
            implementation: ImplementationStatus.Partial);
    }

    private void ActivateHomeTile(ControllerAction action)
    {
        var tileId = _state.Navigation.SelectedItemId;
        var tile = _state.Home.Tiles.FirstOrDefault(t =>
            string.Equals(t.Id, tileId, StringComparison.Ordinal));
        if (tile is null)
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: "No home tile selected",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        switch (tile.Kind)
        {
            case "media":
                EnsureMediaSources(action);
                return;
            case "communication":
                EnsureCommunication(action);
                return;
            case "vehicle":
                OpenFieldScreen(action, ScreenIds.VehicleRoot, null);
                return;
            case "messages":
                OpenFieldScreen(action, ScreenIds.MessagesEmpty, null);
                return;
            case "connecteddrive":
                _noticeTitle = "ConnectedDrive";
                OpenFieldScreen(action, ScreenIds.Notice, null);
                return;
            default:
                Publish(
                    "item-activated",
                    "runtime",
                    DiagnosticSeverity.Info,
                    stateBefore: tile.Id,
                    trigger: action.ToString(),
                    reason: $"Home tile '{tile.Title}' detail UNKNOWN",
                    payloadSummary: tile.Kind,
                    implementation: ImplementationStatus.NotImplemented);
                return;
        }
    }

    /// <summary>
    /// Wire/AM-driven Media catalog: phone-registered apps (plus optional Now Playing).
    /// Used when Etch <c>am_registerApp</c> / Music RHMI state is projected into the preview.
    /// </summary>
    public void ApplyPhoneConnectedCatalog(
        IReadOnlyList<MediaSource> phoneApps,
        NowPlayingInfo? nowPlaying = null,
        string? activeSourceId = null)
    {
        ArgumentNullException.ThrowIfNull(phoneApps);
        lock (_gate)
        {
            var sources = WithLabMenu(FakeMediaSourceProvider.MergeLabWithPhoneApps(phoneApps));
            var active = activeSourceId
                ?? nowPlaying?.SourceId
                ?? _state.Media.ActiveSourceId;
            if (active is not null && sources.All(s => !string.Equals(s.Id, active, StringComparison.Ordinal)))
            {
                active = sources.FirstOrDefault(s => s.Selectable)?.Id ?? FakeMediaSourceProvider.FmId;
            }

            var selected = active ?? FakeMediaSourceProvider.FmId;
            var focus = IndexOfSelectable(sources, selected);
            var nav = _state.Navigation;
            if (nav.CurrentScreenId == ScreenIds.MediaSources)
            {
                nav = nav with
                {
                    SelectedItemId = selected,
                    FocusIndex = Math.Max(focus, 0)
                };
            }

            _state = _state with
            {
                Media = _state.Media with
                {
                    Sources = sources,
                    ActiveSourceId = active,
                    NowPlaying = nowPlaying ?? _state.Media.NowPlaying,
                    AaidriveConnected = true
                },
                Navigation = nav,
                LastUpdate = _clock.UtcNow
            };

            Publish(
                "phone-am-catalog",
                "runtime",
                DiagnosticSeverity.Info,
                trigger: "wire",
                reason: "Phone AM/RHMI catalog projected into Media/Radio",
                payloadSummary: string.Join(",", phoneApps.Select(a => a.Label)),
                implementation: ImplementationStatus.Partial);
        }
    }

    /// <summary>Update Now Playing from Music RHMI state (Handle 23 spine).</summary>
    public void ApplyMusicNowPlaying(NowPlayingInfo nowPlaying)
    {
        ArgumentNullException.ThrowIfNull(nowPlaying);
        lock (_gate)
        {
            var isSpotify = string.Equals(
                nowPlaying.SourceId,
                FakeMediaSourceProvider.SpotifyId,
                StringComparison.Ordinal);
            var nav = _state.Navigation;
            // When wire NP arrives for Spotify and user is on Media list / generic NP, open Spotify shell.
            if (isSpotify
                && nav.CurrentScreenId is ScreenIds.MediaSources
                    or ScreenIds.MediaNowPlaying
                    or ScreenIds.SpotifyRoot
                    or ScreenIds.SpotifyNowPlaying)
            {
                var stack = nav.Stack;
                if (stack.Count == 0 || stack[^1] != ScreenIds.MediaSources)
                {
                    stack = stack.Append(ScreenIds.MediaSources).ToList();
                }

                nav = nav with
                {
                    CurrentScreenId = ScreenIds.SpotifyNowPlaying,
                    Stack = stack,
                    SelectedItemId = nav.CurrentScreenId is ScreenIds.SpotifyNowPlaying or ScreenIds.SpotifyRoot
                        ? nav.SelectedItemId ?? SpotifyNowPlayingScreenProjector.NavNowPlaying
                        : SpotifyNowPlayingScreenProjector.NavNowPlaying,
                    ActiveArea = "media"
                };
            }

            _state = _state with
            {
                Media = _state.Media with
                {
                    NowPlaying = nowPlaying,
                    ActiveSourceId = nowPlaying.SourceId,
                    AaidriveConnected = true
                },
                Navigation = nav,
                LastUpdate = _clock.UtcNow
            };

            Publish(
                "music-now-playing",
                "runtime",
                DiagnosticSeverity.Info,
                trigger: "rhmi_setData",
                reason: "Music RHMI Now Playing projected",
                payloadSummary: $"{nowPlaying.HeaderTitle}|{nowPlaying.Artist}|{nowPlaying.TrackTitle}",
                implementation: ImplementationStatus.Partial);
        }
    }

    /// <summary>
    /// FIELD: AAIdrive connected → Media/Radio gains Screen Mirroring / Bluetooth / Spotify / YouTube
    /// (<c>media-radio-screen-mirroring-auswahl.jpg</c>). Lab toggle until RHMI drives the catalog.
    /// </summary>
    private void SetAaidriveConnected(bool connected, ControllerAction action)
    {
        if (_state.Media.AaidriveConnected == connected
            && SourcesMatchAaidriveFlag(connected))
        {
            Publish(
                "aaidrive-unchanged",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: connected ? "Already AAIdrive catalog" : "Already lab catalog",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        var sources = WithLabMenu(connected
            ? FakeMediaSourceProvider.CreateAaidriveConnectedSources()
            : FakeMediaSourceProvider.CreateDefaultSources());
        var active = _state.Media.ActiveSourceId;
        if (active is not null && sources.All(s => !string.Equals(s.Id, active, StringComparison.Ordinal)))
        {
            active = FakeMediaSourceProvider.FmId;
        }

        var selected = _state.Navigation.SelectedItemId;
        var focus = IndexOfSelectable(sources, selected ?? FakeMediaSourceProvider.FmId);
        if (focus < 0)
        {
            selected = FakeMediaSourceProvider.FmId;
            focus = IndexOfSelectable(sources, FakeMediaSourceProvider.FmId);
        }

        var nav = _state.Navigation;
        if (nav.CurrentScreenId == ScreenIds.MediaSources)
        {
            nav = nav with
            {
                SelectedItemId = selected,
                FocusIndex = Math.Max(focus, 0)
            };
        }

        _state = _state with
        {
            Media = _state.Media with
            {
                Sources = sources,
                ActiveSourceId = active,
                AaidriveConnected = connected
            },
            Navigation = nav,
            LastUpdate = _clock.UtcNow
        };

        Publish(
            "aaidrive-catalog",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: connected ? "lab" : "aaidrive",
            stateAfter: connected ? "aaidrive" : "lab",
            trigger: action.ToString(),
            reason: connected
                ? "AAIdrive connected → Media/Radio FIELD overlay (Screen Mirroring…YouTube)"
                : "AAIdrive disconnected → lab Media/Radio catalog",
            payloadSummary: string.Join(",", sources.Select(s => s.Label)),
            implementation: ImplementationStatus.Partial);
    }

    private bool SourcesMatchAaidriveFlag(bool connected)
    {
        var hasSpotify = _state.Media.Sources.Any(s =>
            string.Equals(s.Id, FakeMediaSourceProvider.SpotifyId, StringComparison.Ordinal));
        return connected == hasSpotify;
    }

    private void EnsureMediaSources(ControllerAction action)
    {
        if (_state.Navigation.CurrentScreenId == ScreenIds.MediaSources)
        {
            return;
        }

        ClearFieldReturn();
        var before = _state.Navigation.CurrentScreenId;
        var fmIndex = IndexOfSelectable(_state.Media.Sources, FakeMediaSourceProvider.FmId);
        var selected = fmIndex >= 0
            ? _state.Media.Sources[fmIndex].Id
            : _state.Media.Sources.FirstOrDefault(s => s.Selectable && s.Enabled)?.Id;

        _state = _state with
        {
            Navigation = NavigationState.ForMediaSources(
                selected ?? string.Empty,
                Math.Max(fmIndex, 0)) with
            {
                SelectedItemId = string.IsNullOrEmpty(selected) ? null : selected
            }
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.MediaSources,
            trigger: action.ToString(),
            reason: "Media shortcut",
            implementation: ImplementationStatus.Partial);
    }

    private void EnsureCommunication(ControllerAction action)
    {
        if (_state.Navigation.CurrentScreenId == ScreenIds.Communication)
        {
            return;
        }

        ClearFieldReturn();
        var before = _state.Navigation.CurrentScreenId;
        var items = _state.Communication.Items;
        var contactsIndex = 0;
        for (var i = 0; i < items.Count; i++)
        {
            if (string.Equals(items[i].Id, FakeCommunicationProvider.ContactsId, StringComparison.Ordinal))
            {
                contactsIndex = i;
                break;
            }
        }

        var selected = items.Count > 0 ? items[contactsIndex].Id : null;
        _state = _state with
        {
            Navigation = NavigationState.ForCommunication(
                selected ?? string.Empty,
                contactsIndex) with
            {
                SelectedItemId = selected
            }
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.Communication,
            trigger: action.ToString(),
            reason: "COM → Kommunikation",
            implementation: ImplementationStatus.Partial);
    }

    private void EmitSelectionChanged(string? from, string? to, ControllerAction action) =>
        Publish(
            "selection-changed",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: from,
            stateAfter: to,
            trigger: action.ToString(),
            payloadSummary: $"{from ?? "(none)"} → {to ?? "(none)"}",
            implementation: ImplementationStatus.Implemented);

    private void Publish(
        string eventType,
        string source,
        DiagnosticSeverity severity,
        string? sessionId = null,
        string? stateBefore = null,
        string? stateAfter = null,
        string? trigger = null,
        string? reason = null,
        string? payloadSummary = null,
        ImplementationStatus? implementation = null)
    {
        _diagnostics.Publish(new DiagnosticEvent(
            Id: _nextDiagnosticId(),
            Timestamp: _clock.UtcNow,
            EventType: eventType,
            Source: source,
            Severity: severity,
            SessionId: sessionId,
            StateBefore: stateBefore,
            StateAfter: stateAfter,
            Trigger: trigger,
            Reason: reason,
            PayloadSummary: payloadSummary,
            ImplementationStatus: implementation));
    }

    private static string SummarizeNavigation(NavigationState navigation) =>
        $"{navigation.CurrentScreenId}|{navigation.SelectedItemId ?? "(none)"}";

    private static int IndexOfSelectable(IReadOnlyList<MediaSource> sources, string id)
    {
        for (var i = 0; i < sources.Count; i++)
        {
            if (string.Equals(sources[i].Id, id, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }
}
