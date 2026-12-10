using iDriveSim.Core.Communication;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Ui;

namespace iDriveSim.Core.Runtime;

public sealed partial class HuRuntime
{
    private string _dialed = "";
    private string _driverProfileId = "vehicle.profile.driver2";
    private string _tileContentId = "vehicle.tile.computer";
    private string? _noticeTitle;
    private string? _appsCheckId;
    private readonly Stack<string?> _fieldReturn = new();

    private FieldMenuContext FieldContext() =>
        new(_dialed, _driverProfileId, _tileContentId, _noticeTitle, _appsCheckId);

    private ScreenModel? ProjectFieldScreen()
    {
        if (!FieldMenuCatalog.TryGet(_state.Navigation.CurrentScreenId, out var screen))
        {
            return null;
        }

        var parent = _state.Navigation.Stack.Count > 0 ? _state.Navigation.Stack[^1] : null;
        if (screen.Id is ScreenIds.AudibleBrowse or ScreenIds.AudibleActions)
        {
            var role = screen.Id == ScreenIds.AudibleActions ? "actions" : "browse";
            var title = role == "actions" ? "Aktionen" : "Durchsuchen";
            var live = PhoneMusicMenus.PageScreen(state: _state, screen.Id, role, title, ScreenIds.AudibleNowPlaying);
            if (live is not null)
            {
                return live;
            }
        }

        var switcher = ProjectAppSwitcher(screen.Id, parent);
        if (switcher is not null)
        {
            return switcher;
        }

        return FieldMenuCatalog.Project(screen, _state.Navigation.SelectedItemId, parent, FieldContext());
    }

    private IReadOnlyList<(string Id, bool Enabled, bool Selectable)>? FieldEntries()
    {
        if (!FieldMenuCatalog.TryGet(_state.Navigation.CurrentScreenId, out var screen))
        {
            return null;
        }

        var switcher = SwitcherRows();
        if (screen.Id == ScreenIds.MediaApps && switcher.Count > 0)
        {
            return switcher.Select(row => (row.Id, true, true)).ToList();
        }

        if (screen.Id is ScreenIds.AudibleBrowse or ScreenIds.AudibleActions
            && _state.Media.PhoneSession is not null)
        {
            var role = screen.Id == ScreenIds.AudibleActions ? "actions" : "browse";
            var page = PhoneMusicMenus.Page(_state.Media.PhoneSession.Menus, role);
            if (page is not null)
            {
                return page.Rows
                    .Select(row => (screen.Id + ".rhmi." + row.Id, row.Enabled, row.Selectable && row.Enabled))
                    .ToList();
            }

            return [(screen.Id + ".wait", true, false)];
        }

        return screen.Items.Select(item => (item.Id, true, item.Selectable)).ToList();
    }

    private void OpenFieldScreen(ControllerAction action, string screenId, string? selectedOverride)
    {
        if (!FieldMenuCatalog.TryGet(screenId, out var screen))
        {
            return;
        }

        var selected = selectedOverride ?? screen.DefaultItemId;
        if (screenId == ScreenIds.MediaApps && selectedOverride is null)
        {
            var first = SwitcherRows().FirstOrDefault();
            if (first.Id is not null)
            {
                selected = first.Id;
            }
        }
        var focus = 0;
        if (selected is null)
        {
            for (var i = 0; i < screen.Items.Count; i++)
            {
                if (screen.Items[i].Selectable)
                {
                    selected = screen.Items[i].Id;
                    focus = i;
                    break;
                }
            }
        }
        else
        {
            for (var i = 0; i < screen.Items.Count; i++)
            {
                if (screen.Items[i].Id == selected)
                {
                    focus = i;
                    break;
                }
            }
        }

        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != before)
        {
            stack = stack.Append(before).ToList();
        }

        _fieldReturn.Push(_state.Navigation.SelectedItemId);
        _state = _state with
        {
            Navigation = _state.Navigation with
            {
                CurrentScreenId = screenId,
                Stack = stack,
                SelectedItemId = selected,
                FocusIndex = focus,
                ActiveArea = AreaFor(screenId)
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
            reason: screen.Title,
            payloadSummary: selected,
            implementation: ImplementationStatus.Partial);
    }

    private void ActivateFieldScreen(ControllerAction action)
    {
        if (!FieldMenuCatalog.TryGet(_state.Navigation.CurrentScreenId, out var screen))
        {
            return;
        }

        var selected = _state.Navigation.SelectedItemId;
        if (screen.Id == ScreenIds.MediaApps && TryActivateSwitcher(action, selected))
        {
            return;
        }

        var item = screen.Items.FirstOrDefault(entry =>
            string.Equals(entry.Id, selected, StringComparison.Ordinal));
        if (item is null || !item.Selectable)
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: "Kein Eintrag gewählt",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        if (screen.Id == ScreenIds.CommunicationDial)
        {
            ApplyDialKey(action, item);
            return;
        }

        if (item.Type == "radio")
        {
            if (screen.Id == ScreenIds.VehicleDriverProfiles)
            {
                _driverProfileId = item.Id;
            }
            else if (screen.Id == ScreenIds.VehicleHomeTileContent)
            {
                _tileContentId = item.Id;
            }

            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: selected,
                stateAfter: item.Id,
                trigger: action.ToString(),
                reason: "Auswahl gespeichert",
                payloadSummary: item.Label,
                implementation: ImplementationStatus.Partial);
            return;
        }

        if (item.Type is "action" or "value" or "key")
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: item.Id,
                trigger: action.ToString(),
                reason: "Eintrag ohne weitere Seite",
                payloadSummary: item.Label,
                implementation: ImplementationStatus.Partial);
            return;
        }

        if (item.Type == "rail" && item.Id.EndsWith(".pressure", StringComparison.Ordinal))
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: item.Id,
                trigger: action.ToString(),
                reason: "Reifendruck-Seite",
                payloadSummary: item.Label,
                implementation: ImplementationStatus.Partial);
            return;
        }

        var child = item.ChildScreenId;
        if (child is null)
        {
            _noticeTitle = item.Label;
            child = ScreenIds.Notice;
        }

        var parent = _state.Navigation.Stack.Count > 0 ? _state.Navigation.Stack[^1] : null;
        if (child == parent)
        {
            NavigateBack(action);
            return;
        }

        switch (child)
        {
            case ScreenIds.SpotifyNowPlaying:
                OpenShellFromApps(action, ScreenIds.SpotifyNowPlaying, SpotifyNowPlayingScreenProjector.NavNowPlaying, FakeMediaSourceProvider.SpotifyId, adoptSpotifyTrack: true);
                return;
            case ScreenIds.YoutubeNowPlaying:
                OpenShellFromApps(action, ScreenIds.YoutubeNowPlaying, "youtube.nav.now", FakeMediaSourceProvider.YoutubeId, adoptSpotifyTrack: false);
                return;
            case ScreenIds.BluetoothMedia:
                OpenShellFromApps(action, ScreenIds.BluetoothMedia, "bluetooth.nav.now", FakeMediaSourceProvider.BluetoothId, adoptSpotifyTrack: false);
                return;
            case ScreenIds.AudibleNowPlaying:
                OpenAudibleFromApps(action);
                return;
            case ScreenIds.MediaDevices:
                OpenManageDevices(action);
                return;
            default:
                OpenFieldScreen(action, child, null);
                return;
        }
    }

    private void OpenAudibleFromApps(ControllerAction action)
    {
        var live = _state.Media.Sources.FirstOrDefault(source =>
            source.Id.Contains("audible", StringComparison.OrdinalIgnoreCase)
            || source.Label.Contains("Audible", StringComparison.OrdinalIgnoreCase));
        if (live is not null && live.Id.StartsWith("app.", StringComparison.Ordinal))
        {
            _appsCheckId = live.Id;
            _fieldReturn.Push(_state.Navigation.SelectedItemId);
            OpenRegisteredPhoneApp(action, live.Id);
            return;
        }

        OpenShellFromApps(
            action,
            ScreenIds.AudibleNowPlaying,
            "audible.nav.now",
            FakeMediaSourceProvider.AudibleId,
            adoptSpotifyTrack: false);
    }

    private void OpenShellFromApps(
        ControllerAction action,
        string screenId,
        string navId,
        string sourceId,
        bool adoptSpotifyTrack)
    {
        _appsCheckId = sourceId;
        _fieldReturn.Push(_state.Navigation.SelectedItemId);
        var before = _state.Navigation.CurrentScreenId;
        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != before)
        {
            stack = stack.Append(before).ToList();
        }

        var media = _state.Media;
        if (media.Sources.Any(source => source.Id == sourceId))
        {
            media = media with { ActiveSourceId = sourceId };
        }

        if (adoptSpotifyTrack)
        {
            var wire = media.NowPlaying;
            var nowPlaying = wire is not null
                && (string.Equals(wire.SourceId, FakeMediaSourceProvider.SpotifyId, StringComparison.Ordinal)
                    || string.Equals(wire.HeaderTitle, "Spotify", StringComparison.OrdinalIgnoreCase))
                ? wire
                : FakeNowPlayingProvider.ForSource(new MediaSource(
                    FakeMediaSourceProvider.SpotifyId,
                    "Spotify",
                    "spotify",
                    "source"));
            media = media with
            {
                ActiveSourceId = FakeMediaSourceProvider.SpotifyId,
                NowPlaying = nowPlaying
            };
        }

        var focus = 0;
        if (screenId == ScreenIds.AudibleNowPlaying)
        {
            focus = 2;
        }

        SelectToolbarRow(ref navId, ref focus);

        _state = _state with
        {
            Media = media,
            Navigation = _state.Navigation with
            {
                CurrentScreenId = screenId,
                Stack = stack,
                SelectedItemId = navId,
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
            reason: "Apps → " + screenId,
            payloadSummary: sourceId,
            implementation: ImplementationStatus.Partial);
    }

    private void ApplyDialKey(ControllerAction action, FieldMenuItem item)
    {
        if (item.Id == "dial.call")
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: _dialed,
                trigger: action.ToString(),
                reason: "Anruf nicht simuliert",
                payloadSummary: _dialed,
                implementation: ImplementationStatus.Partial);
            return;
        }

        var before = _dialed;
        if (item.Id == "dial.delete")
        {
            if (_dialed.Length > 0)
            {
                _dialed = _dialed[..^1];
            }
        }
        else if (item.Metadata is not null && item.Metadata.TryGetValue("insert", out var recent))
        {
            _dialed = recent;
        }
        else if (item.Metadata is not null
            && item.Metadata.TryGetValue("digit", out var digit)
            && _dialed.Length < 24)
        {
            _dialed += digit;
        }

        _state = _state with { LastUpdate = _clock.UtcNow };
        Publish(
            "item-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: _dialed,
            trigger: action.ToString(),
            reason: "Nummer wählen",
            payloadSummary: _dialed,
            implementation: ImplementationStatus.Partial);
    }

    private void ActivateCommunicationItem(ControllerAction action)
    {
        var selected = _state.Navigation.SelectedItemId;
        if (string.Equals(selected, FakeCommunicationProvider.DialId, StringComparison.Ordinal))
        {
            OpenFieldScreen(action, ScreenIds.CommunicationDial, null);
            return;
        }

        if (string.Equals(selected, FakeCommunicationProvider.ManageDevicesId, StringComparison.Ordinal))
        {
            OpenManageDevices(action);
            return;
        }

        var label = _state.Communication.Items
            .FirstOrDefault(item => item.Id == selected)?.Label ?? "Kommunikation";
        _noticeTitle = label;
        OpenFieldScreen(action, ScreenIds.Notice, null);
    }

    private List<(string Id, string Label)> SwitcherRows()
    {
        var page = PhoneMusicMenus.Page(_state.Media.PhoneSession?.Menus, "apps");
        if (page is not null)
        {
            return page.Rows.Select(row => ("media.apps." + row.Id, row.Label)).ToList();
        }

        var apps = _state.Media.PhoneSession?.Apps;
        if (apps is { Count: > 0 })
        {
            return apps.Select(app => (app.Id, app.Label)).ToList();
        }

        return [];
    }

    private ScreenModel? ProjectAppSwitcher(string screenId, string? parent)
    {
        if (screenId != ScreenIds.MediaApps)
        {
            return null;
        }

        var rows = SwitcherRows();
        if (rows.Count == 0)
        {
            return null;
        }

        var items = rows.Select(row => new MenuItem(
            row.Id,
            row.Label,
            "app",
            true,
            true,
            Icon: "apps",
            Evidence: EvidenceMetadata.Fact("am_registerApp", "Apps von AAIdrive"))).ToList();
        var selected = _state.Navigation.SelectedItemId;
        if (selected is null || items.All(item => item.Id != selected))
        {
            selected = items[0].Id;
        }

        var title = PhoneMusicMenus.Page(_state.Media.PhoneSession?.Menus, "apps")?.Title;
        return new ScreenModel(
            ScreenIds.MediaApps,
            string.IsNullOrWhiteSpace(title) ? "Apps" : title,
            "list",
            parent,
            items,
            selected,
            NavigationHints: new ScreenNavigationHints(ShowBack: true),
            Evidence: EvidenceMetadata.Fact("am_registerApp", "Apps von AAIdrive"));
    }

    private bool TryActivateSwitcher(ControllerAction action, string? selected)
    {
        var rows = SwitcherRows();
        if (rows.Count == 0 || selected is null)
        {
            return false;
        }

        var index = rows.FindIndex(row => row.Id == selected);
        if (index < 0)
        {
            return false;
        }

        var label = rows[index].Label;
        var source = _state.Media.Sources.FirstOrDefault(entry =>
                entry.Id.StartsWith("app.", StringComparison.Ordinal)
                && string.Equals(entry.Label, label, StringComparison.OrdinalIgnoreCase))
            ?? _state.Media.Sources.FirstOrDefault(entry =>
                string.Equals(entry.Id, rows[index].Id, StringComparison.Ordinal)
                || string.Equals(entry.Label, label, StringComparison.OrdinalIgnoreCase));
        if (source is not null && source.Id.StartsWith("app.", StringComparison.Ordinal))
        {
            OpenRegisteredPhoneApp(action, source.Id);
            return true;
        }

        if (label.Contains("youtube", StringComparison.OrdinalIgnoreCase))
        {
            OpenShellFromApps(action, ScreenIds.YoutubeNowPlaying, "youtube.nav.now", FakeMediaSourceProvider.YoutubeId, false);
            return true;
        }

        if (label.Contains("audible", StringComparison.OrdinalIgnoreCase))
        {
            OpenAudibleFromApps(action);
            return true;
        }

        if (label.Contains("spotify", StringComparison.OrdinalIgnoreCase))
        {
            OpenShellFromApps(action, ScreenIds.SpotifyNowPlaying, SpotifyNowPlayingScreenProjector.NavNowPlaying, FakeMediaSourceProvider.SpotifyId, true);
            return true;
        }

        if (label.Contains("bluetooth", StringComparison.OrdinalIgnoreCase))
        {
            OpenShellFromApps(action, ScreenIds.BluetoothMedia, "bluetooth.nav.now", FakeMediaSourceProvider.BluetoothId, false);
            return true;
        }

        Publish(
            "item-activated",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: selected,
            trigger: action.ToString(),
            reason: "App-Zeile ohne lokale Seite",
            payloadSummary: label,
            implementation: ImplementationStatus.Partial);
        return true;
    }

    private void ActivateAudibleNav(ControllerAction action)
    {
        if (ActivateToolbarRole(action))
        {
            return;
        }

        var id = _state.Navigation.SelectedItemId;
        if (id is "audible.nav.prev" or "audible.nav.next")
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: id,
                trigger: action.ToString(),
                reason: "Kapitelwechsel lokal, ohne AV-Client",
                payloadSummary: id,
                implementation: ImplementationStatus.Partial);
            return;
        }

        if (id == "audible.nav.now")
        {
            Publish(
                "item-activated",
                "runtime",
                DiagnosticSeverity.Info,
                stateBefore: id,
                trigger: action.ToString(),
                reason: "Audible Aktuelle Wiedergabe",
                payloadSummary: id,
                implementation: ImplementationStatus.Partial);
            return;
        }

        var target = id switch
        {
            "audible.nav.apps" => ScreenIds.MediaApps,
            "audible.nav.browse" => ScreenIds.AudibleBrowse,
            "audible.nav.actions" => ScreenIds.AudibleActions,
            _ => null
        };
        if (target is null)
        {
            return;
        }

        OpenFieldScreen(action, target, null);
    }

    private static string AreaFor(string screenId)
    {
        if (screenId.StartsWith("media", StringComparison.Ordinal)
            || screenId.StartsWith("spotify", StringComparison.Ordinal)
            || screenId.StartsWith("youtube", StringComparison.Ordinal)
            || screenId.StartsWith("bluetooth", StringComparison.Ordinal)
            || screenId.StartsWith("audible", StringComparison.Ordinal)
            || screenId.StartsWith("phone", StringComparison.Ordinal))
        {
            return "media";
        }

        if (screenId.StartsWith("communication", StringComparison.Ordinal))
        {
            return "com";
        }

        if (screenId.StartsWith("vehicle", StringComparison.Ordinal))
        {
            return "vehicle";
        }

        return "home";
    }

    private void ClearFieldReturn() => _fieldReturn.Clear();

    private bool RestoreFieldSelection(string parent, ref string? restorePeerId, ref int restoreFocus)
    {
        var leaving = _state.Navigation.CurrentScreenId;
        var fromField = FieldMenuCatalog.TryGet(leaving, out _)
            || leaving is ScreenIds.AudibleNowPlaying
                or ScreenIds.YoutubeNowPlaying
                or ScreenIds.SpotifyNowPlaying
                or ScreenIds.BluetoothMedia;
        if (!fromField || _fieldReturn.Count == 0)
        {
            return false;
        }

        var remembered = _fieldReturn.Pop();
        if (restorePeerId is not null || remembered is null)
        {
            return false;
        }

        restorePeerId = remembered;
        restoreFocus = FocusOf(parent, remembered);
        return true;
    }

    private int FocusOf(string parent, string id)
    {
        if (parent == ScreenIds.HomeTiles)
        {
            var tiles = _state.Home.Tiles;
            for (var i = 0; i < tiles.Count; i++)
            {
                if (tiles[i].Id == id)
                {
                    return i;
                }
            }
        }

        if (parent == ScreenIds.Communication)
        {
            var items = _state.Communication.Items;
            for (var i = 0; i < items.Count; i++)
            {
                if (items[i].Id == id)
                {
                    return i;
                }
            }
        }

        if (parent == ScreenIds.MediaSources)
        {
            var index = IndexOfSelectable(_state.Media.Sources, id);
            return index < 0 ? 0 : index;
        }

        if (FieldMenuCatalog.TryGet(parent, out var screen))
        {
            for (var i = 0; i < screen.Items.Count; i++)
            {
                if (screen.Items[i].Id == id)
                {
                    return i;
                }
            }
        }

        return 0;
    }
}
