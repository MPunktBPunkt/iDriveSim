using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Ui;

namespace iDriveSim.Core.Runtime;

public sealed partial class HuRuntime
{
    private static long _nextLabRequest;
    private const string LabSourcePrefix = "lab.menu.";
    private static readonly TimeSpan LabReplyTimeout = TimeSpan.FromSeconds(10);
    private LabRegistration? _lab;

    private sealed class LabRegistration
    {
        public required Guid Token { get; init; }
        public required string AppId { get; init; }
        public required string Label { get; set; }
        public required Action<LabMenuInput> OnInput { get; init; }
        public string SourceId => LabSourcePrefix + AppId;
        public long NextRequestId { get; set; } = 1;
        public long? PendingRequestId { get; set; }
        public DateTimeOffset? PendingSince { get; set; }
        public LabMenuPage? Page { get; set; }
    }

    public bool RegisterLabMenu(Guid token, string appId, string label, Action<LabMenuInput> onInput)
    {
        ArgumentNullException.ThrowIfNull(onInput);
        lock (_gate)
        {
            if (_lab is not null)
            {
                return false;
            }

            _lab = new LabRegistration
            {
                Token = token,
                AppId = appId,
                Label = label,
                OnInput = onInput
            };
            _state = _state with
            {
                Media = _state.Media with { Sources = WithLabMenu(CurrentCatalogWithoutLab()) },
                LastUpdate = _clock.UtcNow
            };
            Publish("lab-menu-registered", "lab-menu", DiagnosticSeverity.Info,
                trigger: appId, payloadSummary: label, implementation: ImplementationStatus.Implemented);
            return true;
        }
    }

    public void UnregisterLabMenu(Guid token)
    {
        lock (_gate)
        {
            if (_lab is null || _lab.Token != token)
            {
                return;
            }

            var sourceId = _lab.SourceId;
            _lab = null;
            var sources = _state.Media.Sources.Where(source => source.Id != sourceId).ToList();
            var nav = _state.Navigation;
            if (nav.CurrentScreenId == ScreenIds.LabMenu
                || string.Equals(nav.SelectedItemId, sourceId, StringComparison.Ordinal))
            {
                nav = NavigationState.ForMediaSources(
                    FakeMediaSourceProvider.FmId,
                    Math.Max(IndexOfSelectable(sources, FakeMediaSourceProvider.FmId), 0));
            }

            _state = _state with
            {
                Media = _state.Media with { Sources = sources },
                Navigation = nav,
                LastUpdate = _clock.UtcNow
            };
            Publish("lab-menu-disconnected", "lab-menu", DiagnosticSeverity.Info,
                trigger: sourceId, implementation: ImplementationStatus.Implemented);
        }
    }

    public bool ApplyLabMenuReply(Guid token, long requestId, LabMenuPage? page)
    {
        lock (_gate)
        {
            if (_lab is null || _lab.Token != token || _lab.PendingRequestId != requestId)
            {
                return false;
            }

            _lab.PendingRequestId = null;
            _lab.PendingSince = null;
            if (page is null)
            {
                _lab.Page = null;
                FocusLabSource();
                return true;
            }

            _lab.Page = page;
            var stack = _state.Navigation.Stack;
            if (stack.Count == 0 || stack[^1] != ScreenIds.MediaSources)
            {
                stack = stack.Append(ScreenIds.MediaSources).ToList();
            }

            _state = _state with
            {
                Navigation = _state.Navigation with
                {
                    CurrentScreenId = ScreenIds.LabMenu,
                    Stack = stack,
                    SelectedItemId = page.FocusId,
                    FocusIndex = 0,
                    ActiveArea = "media"
                },
                LastUpdate = _clock.UtcNow
            };
            Publish("lab-menu-screen", "lab-menu", DiagnosticSeverity.Info,
                stateAfter: page.PageId,
                payloadSummary: $"pageId={page.PageId} title={page.Title}",
                implementation: ImplementationStatus.Implemented);
            return true;
        }
    }

    public void ApplyPhoneSession(PhoneMediaSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        lock (_gate)
        {
            var sources = WithLabMenu(ComposePhoneSources(session));
            var nav = _state.Navigation;
            if (nav.CurrentScreenId == ScreenIds.MediaSources)
            {
                // A new music row may take the highlight once. Later ticks must leave
                // the cursor where the user moved it, or up/down snaps back to Handy-Musik.
                var previousMusicId = _state.Media.PhoneSession?.Music?.SourceId;
                var nextMusicId = session.Music?.SourceId;
                var followMusic = nextMusicId is not null
                    && !string.Equals(previousMusicId, nextMusicId, StringComparison.Ordinal)
                    && (previousMusicId is null
                        || string.Equals(nav.SelectedItemId, previousMusicId, StringComparison.Ordinal));
                var targetId = followMusic ? nextMusicId : nav.SelectedItemId;
                var focus = targetId is null ? -1 : IndexOfSelectable(sources, targetId);
                if (focus < 0)
                {
                    var held = _pinnedSourceId;
                    targetId = held is not null && IndexOfSelectable(sources, held) >= 0
                        ? held
                        : nextMusicId is not null && IndexOfSelectable(sources, nextMusicId) >= 0
                            ? nextMusicId
                            : FakeMediaSourceProvider.FmId;
                    focus = Math.Max(IndexOfSelectable(sources, targetId), 0);
                }

                if (!string.Equals(nav.SelectedItemId, targetId, StringComparison.Ordinal) || nav.FocusIndex != focus)
                {
                    nav = nav with { SelectedItemId = targetId, FocusIndex = focus };
                }
            }

            nav = AlignRenderedSelection(nav, session);

            var previousTitle = _state.Media.PhoneSession?.Music?.TrackTitle;
            var resetPlayback = !string.Equals(previousTitle, session.Music?.TrackTitle, StringComparison.Ordinal);
            _state = _state with
            {
                Media = _state.Media with
                {
                    Sources = sources,
                    PhoneSession = session,
                    NowPlaying = session.Music,
                    PlaybackSimStartedAt = resetPlayback ? null : _state.Media.PlaybackSimStartedAt,
                    PlaybackSimStartSeconds = resetPlayback ? 0 : _state.Media.PlaybackSimStartSeconds,
                    ActiveSourceId = _pinnedSourceId is { } pinned && sources.Any(source => source.Id == pinned)
                        ? pinned
                        : session.Music?.SourceId ?? _state.Media.ActiveSourceId
                },
                Navigation = nav,
                LastUpdate = _clock.UtcNow
            };
            var signature = PhoneMenuSignature(session);
            if (string.Equals(signature, _phoneMenuSignature, StringComparison.Ordinal))
            {
                return;
            }

            _phoneMenuSignature = signature;
            Publish("phone-menu-input", "runtime", DiagnosticSeverity.Info,
                trigger: session.Origin,
                payloadSummary: session.Music?.HeaderTitle,
                implementation: ImplementationStatus.Implemented);
        }
    }

    /// <summary>
    /// Apps plus the track identity. Position, progress and cover change on every
    /// tick and must not open another diagnostic row.
    /// </summary>
    private static string PhoneMenuSignature(PhoneMediaSession session)
    {
        var music = session.Music;
        var apps = string.Join('\n', session.Apps.Select(app => app.Id));
        var menus = session.Menus is null || session.Menus.Count == 0
            ? ""
            : string.Join(
                '\n',
                session.Menus.Select(menu =>
                    menu.Key + "|" + menu.Title + "|" + string.Join(',', menu.Rows.Select(row => row.Label))));
        return string.Join('\u001e', apps, music?.HeaderTitle, music?.Artist, music?.TrackTitle, music?.Album, menus);
    }

    public void EndPhoneSession(string sessionId, bool inactive = false)
    {
        lock (_gate)
        {
            var current = _state.Media.PhoneSession;
            if (current is null || !string.Equals(current.SessionId, sessionId, StringComparison.Ordinal))
            {
                return;
            }

            var sources = WithLabMenu(FakeMediaSourceProvider.CreateDefaultSources());
            var nav = _state.Navigation;
            if (nav.CurrentScreenId is ScreenIds.PhoneMusic or ScreenIds.PhonePlaylist)
            {
                nav = NavigationState.ForMediaSources(
                    FakeMediaSourceProvider.FmId,
                    Math.Max(IndexOfSelectable(sources, FakeMediaSourceProvider.FmId), 0));
            }

            var active = _state.Media.ActiveSourceId;
            if (active is not null && sources.All(source => source.Id != active))
            {
                active = FakeMediaSourceProvider.FmId;
            }

            _pinnedSourceId = null;
            _state = _state with
            {
                Media = _state.Media with
                {
                    Sources = sources,
                    PhoneSession = null,
                    NowPlaying = null,
                    ActiveSourceId = active
                },
                Navigation = nav,
                LastUpdate = _clock.UtcNow
            };
            _phoneMenuSignature = null;
            Publish(inactive ? "phone-menu-idle" : "phone-menu-disconnected", "runtime", DiagnosticSeverity.Info,
                trigger: current.Origin,
                implementation: ImplementationStatus.Implemented);
        }
    }

    public void ReportBluetoothConnectStep(string peerId, string stage, string description, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return;
        }

        lock (_gate)
        {
            if (!string.Equals(_state.Media.PairingPeerId, peerId, StringComparison.Ordinal))
            {
                return;
            }

            Publish("bt-connect-step", "bluetooth", DiagnosticSeverity.Info,
                stateAfter: stage,
                trigger: peerId,
                reason: description,
                payloadSummary: _state.Media.PairingPeerLabel,
                implementation: ImplementationStatus.Implemented);
        }
    }

    private bool TryHandleLab(ControllerAction action)
    {
        if (action is ControllerAction.Menu or ControllerAction.Com or ControllerAction.Media)
        {
            DiscardLabPending();
        }

        if (_lab is null)
        {
            return false;
        }

        var waitingForFirst = _lab.PendingRequestId is not null && _lab.Page is null;
        if (waitingForFirst && action is ControllerAction.Press or ControllerAction.Back
            or ControllerAction.RotateClockwise or ControllerAction.RotateCounterClockwise
            or ControllerAction.Left or ControllerAction.Right)
        {
            return true;
        }

        if (_lab.PendingRequestId is not null
            && action is ControllerAction.Press or ControllerAction.Back
            && _state.Navigation.CurrentScreenId == ScreenIds.LabMenu)
        {
            return true;
        }

        if (action == ControllerAction.Back && _state.Navigation.CurrentScreenId == ScreenIds.LabMenu)
        {
            SendLab("back", _lab.Page?.PageId, _state.Navigation.SelectedItemId);
            return true;
        }

        if (action == ControllerAction.Press && _state.Navigation.CurrentScreenId == ScreenIds.LabMenu)
        {
            var selected = _state.Navigation.SelectedItemId;
            var item = _lab.Page?.Items.FirstOrDefault(entry => entry.Id == selected);
            if (item is { Enabled: true })
            {
                SendLab("activate", _lab.Page!.PageId, item.Id);
            }

            return true;
        }

        if (action == ControllerAction.Press
            && _state.Navigation.CurrentScreenId == ScreenIds.MediaSources
            && string.Equals(_state.Navigation.SelectedItemId, _lab.SourceId, StringComparison.Ordinal))
        {
            SendLab("open", null, null);
            return true;
        }

        return false;
    }

    private void SendLab(string action, string? pageId, string? itemId)
    {
        if (_lab is null || _lab.PendingRequestId is not null)
        {
            return;
        }

        var input = new LabMenuInput(Interlocked.Increment(ref _nextLabRequest), action, pageId, itemId);
        _lab.PendingRequestId = input.RequestId;
        _lab.PendingSince = _clock.UtcNow;
        Publish("lab-menu-input-sent", "lab-menu", DiagnosticSeverity.Info,
            payloadSummary: $"action={action} pageId={pageId} itemId={itemId}",
            implementation: ImplementationStatus.Implemented);
        _lab.OnInput(input);
    }

    private void DiscardLabPending()
    {
        if (_lab is null)
        {
            return;
        }

        _lab.PendingRequestId = null;
        _lab.PendingSince = null;
    }

    private void ExpireLabReply()
    {
        if (_lab?.PendingSince is not DateTimeOffset since || _clock.UtcNow - since <= LabReplyTimeout)
        {
            return;
        }

        _lab.PendingRequestId = null;
        _lab.PendingSince = null;
        _lab.Page = null;
        FocusLabSource();
        Publish("lab-menu-reply-timeout", "lab-menu", DiagnosticSeverity.Info,
            implementation: ImplementationStatus.Implemented);
    }

    private void FocusLabSource()
    {
        if (_lab is null)
        {
            return;
        }

        var sources = _state.Media.Sources;
        var focus = IndexOfSelectable(sources, _lab.SourceId);
        _state = _state with
        {
            Navigation = NavigationState.ForMediaSources(
                _lab.SourceId,
                Math.Max(focus, 0))
        };
    }

    private ScreenModel ProjectLabMenu()
    {
        var page = _lab?.Page;
        var items = (page?.Items ?? Array.Empty<LabMenuItem>())
            .Select(item => new MenuItem(item.Id, item.Label, "item", item.Enabled, item.Enabled))
            .ToList();
        return new ScreenModel(
            Id: ScreenIds.LabMenu,
            Title: page?.Title ?? "Menü",
            Layout: "list",
            ParentScreenId: ScreenIds.MediaSources,
            Items: items,
            SelectedItemId: _state.Navigation.SelectedItemId,
            Subtitle: page?.Status,
            NavigationHints: new ScreenNavigationHints(ShowBack: true));
    }

    private IReadOnlyList<(string Id, bool Enabled, bool Selectable)> LabEntries() =>
        (_lab?.Page?.Items ?? Array.Empty<LabMenuItem>())
            .Select(item => (item.Id, item.Enabled, item.Enabled))
            .ToList();

    private bool TryOpenPhoneMusic(ControllerAction action)
    {
        var music = _state.Media.PhoneSession?.Music;
        if (music is null || !string.Equals(_state.Navigation.SelectedItemId, music.SourceId, StringComparison.Ordinal))
        {
            return false;
        }

        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != ScreenIds.MediaSources)
        {
            stack = stack.Append(ScreenIds.MediaSources).ToList();
        }

        _pinnedSourceId = null;
        // Older phone sessions supply model 458 rows without a structured toolbar.
        // Use the phone's own title/list in that case, not a synthetic Spotify page.
        var plainList = music.MenuRows is { Count: > 0 }
            && _state.Media.PhoneSession?.Menus is not { Count: > 0 };
        var screen = plainList ? ScreenIds.PhoneMusic : ScreenIds.SpotifyNowPlaying;
        var selected = plainList ? PhoneMusicScreenProjector.TrackId : SpotifyNowPlayingScreenProjector.NavNowPlaying;
        var focus = plainList ? 1 : 2;
        if (!plainList) SelectToolbarRow(ref selected, ref focus);
        _state = _state with
        {
            Media = _state.Media with
            {
                ActiveSourceId = music.SourceId,
                NowPlaying = music
            },
            Navigation = _state.Navigation with
            {
                CurrentScreenId = screen,
                Stack = stack,
                SelectedItemId = selected,
                FocusIndex = focus,
                ActiveArea = "media"
            }
        };
        _lastNowPlayingAutoCycleUtc = _clock.UtcNow;
        Publish("navigation-transition", "runtime", DiagnosticSeverity.Info,
            stateBefore: ScreenIds.MediaSources,
            stateAfter: screen,
            trigger: action.ToString(),
            reason: plainList ? "Handy-Musik → Titelliste" : "Handy-Musik → Spotify-Menü mit Cover",
            payloadSummary: music.TrackTitle,
            implementation: ImplementationStatus.Implemented);
        return true;
    }

    private bool TryOpenPhonePlaylist(ControllerAction action)
    {
        if (_state.Navigation.CurrentScreenId != ScreenIds.PhoneMusic
            || _state.Navigation.SelectedItemId != PhoneMusicScreenProjector.ListId)
        {
            return false;
        }

        var stack = _state.Navigation.Stack;
        if (stack.Count == 0 || stack[^1] != ScreenIds.PhoneMusic)
        {
            stack = stack.Append(ScreenIds.PhoneMusic).ToList();
        }

        var first = _state.Media.NowPlaying?.MenuRows?.FirstOrDefault();
        _state = _state with
        {
            Navigation = _state.Navigation with
            {
                CurrentScreenId = ScreenIds.PhonePlaylist,
                Stack = stack,
                SelectedItemId = first is null ? null : "row-0",
                FocusIndex = 0
            }
        };
        Publish("navigation-transition", "runtime", DiagnosticSeverity.Info,
            stateAfter: ScreenIds.PhonePlaylist,
            trigger: action.ToString(),
            implementation: ImplementationStatus.Implemented);
        return true;
    }

    private IReadOnlyList<MediaSource> WithLabMenu(IReadOnlyList<MediaSource> sources)
    {
        if (_lab is null || sources.Any(source => source.Id == _lab.SourceId))
        {
            return sources;
        }

        var list = sources.ToList();
        var footer = list.FindIndex(source => source.Id == FakeMediaSourceProvider.SoundId);
        var entry = new MediaSource(_lab.SourceId, _lab.Label, "lab-menu", "source");
        if (footer >= 0)
        {
            list.Insert(footer, entry);
        }
        else
        {
            list.Add(entry);
        }

        return list;
    }

    private IReadOnlyList<MediaSource> CurrentCatalogWithoutLab() =>
        _state.Media.Sources.Where(source => _lab is null || source.Id != _lab.SourceId).ToList();

    private static List<MediaSource> ComposePhoneSources(PhoneMediaSession session)
    {
        var list = FakeMediaSourceProvider.CreateDefaultSources().ToList();
        var footer = list.FindIndex(source => source.Id == FakeMediaSourceProvider.SoundId);
        if (footer < 0)
        {
            footer = list.Count;
        }

        var insert = new List<MediaSource>();
        foreach (var app in session.Apps)
        {
            if (list.All(source => source.Id != app.Id) && insert.All(source => source.Id != app.Id))
            {
                insert.Add(app);
            }
        }

        if (session.Music is { } music
            && list.All(source => source.Id != music.SourceId)
            && insert.All(source => source.Id != music.SourceId))
        {
            insert.Add(new MediaSource(music.SourceId, music.HeaderTitle, "note", "source"));
        }

        list.InsertRange(footer, insert);
        if (session.Music is { } titled)
        {
            var index = list.FindIndex(source => source.Id == titled.SourceId);
            if (index >= 0)
            {
                list[index] = list[index] with { Label = titled.HeaderTitle };
            }
        }

        return list;
    }
}
