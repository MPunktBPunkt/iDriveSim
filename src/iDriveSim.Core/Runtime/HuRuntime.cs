using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Evidence;
using iDriveSim.Core.Media;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Time;
using iDriveSim.Core.Ui;

namespace iDriveSim.Core.Runtime;

/// <summary>
/// Phase-2 vertical slice: ControllerAction → Navigation/Media state → ScreenModel + diagnostics.
/// Does not touch BCL/transport. List edge semantics: clamp (no wrap) — UNKNOWN on real HU.
/// </summary>
public sealed class HuRuntime
{
    private readonly IClock _clock;
    private readonly IDiagnosticEventSink _diagnostics;
    private readonly Func<string> _nextDiagnosticId;
    private readonly object _gate = new();

    private HuRuntimeState _state;

    public HuRuntime(
        IClock clock,
        IDiagnosticEventSink diagnostics,
        Func<string>? nextDiagnosticId = null,
        HuRuntimeState? initial = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _diagnostics = diagnostics ?? throw new ArgumentNullException(nameof(diagnostics));
        _nextDiagnosticId = nextDiagnosticId ?? (() => $"diag-{Guid.NewGuid():N}");
        _state = initial ?? CreateDefaultState(clock.UtcNow);
    }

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

    public ScreenModel ProjectMediaSources()
    {
        lock (_gate)
        {
            return MediaSourcesScreenProjector.Project(_state);
        }
    }

    /// <summary>
    /// Projects the current screen when a projector exists; otherwise null (UNKNOWN/unimplemented screens).
    /// </summary>
    public ScreenModel? ProjectCurrentScreen()
    {
        lock (_gate)
        {
            return _state.Navigation.CurrentScreenId switch
            {
                ScreenIds.MediaSources => MediaSourcesScreenProjector.Project(_state),
                _ => null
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

            switch (action)
            {
                case ControllerAction.RotateClockwise:
                    MoveSelection(+1, action);
                    break;
                case ControllerAction.RotateCounterClockwise:
                    MoveSelection(-1, action);
                    break;
                case ControllerAction.Press:
                    Publish(
                        "item-activated",
                        "runtime",
                        DiagnosticSeverity.Info,
                        stateBefore: _state.Navigation.SelectedItemId,
                        stateAfter: _state.Navigation.SelectedItemId,
                        trigger: action.ToString(),
                        reason: "Detail screens not implemented (UNKNOWN)",
                        payloadSummary: _state.Navigation.SelectedItemId,
                        implementation: ImplementationStatus.NotImplemented);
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
                case ControllerAction.Option:
                case ControllerAction.Left:
                case ControllerAction.Right:
                    Publish(
                        "controller-action-ignored",
                        "runtime",
                        DiagnosticSeverity.Debug,
                        trigger: action.ToString(),
                        reason: "No Phase-2 navigation binding for this action on media.sources",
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
            Media: new MediaState(sources, ActiveSourceId: FakeMediaSourceProvider.FmId));
    }

    private void MoveSelection(int delta, ControllerAction action)
    {
        if (_state.Navigation.CurrentScreenId != ScreenIds.MediaSources)
        {
            Publish(
                "selection-unchanged",
                "runtime",
                DiagnosticSeverity.Debug,
                trigger: action.ToString(),
                reason: $"Rotate ignored outside {ScreenIds.MediaSources}",
                implementation: ImplementationStatus.Implemented);
            return;
        }

        var selectable = SelectableIndexes(_state.Media.Sources);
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
            string.Equals(_state.Media.Sources[i].Id, currentId, StringComparison.Ordinal));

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
        var nextId = _state.Media.Sources[focusIndex].Id;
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

        var parent = stack[^1];
        var remaining = stack.Take(stack.Count - 1).ToList();
        var before = _state.Navigation.CurrentScreenId;
        _state = _state with
        {
            Navigation = _state.Navigation with
            {
                CurrentScreenId = parent,
                Stack = remaining,
                SelectedItemId = null,
                FocusIndex = 0,
                ActiveArea = parent.StartsWith("media", StringComparison.Ordinal) ? "media" : "home"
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
        var before = _state.Navigation.CurrentScreenId;
        _state = _state with
        {
            Navigation = new NavigationState(
                ScreenIds.HomeTiles,
                SelectedItemId: null,
                Stack: Array.Empty<string>(),
                ActiveArea: "home")
        };

        Publish(
            "navigation-transition",
            "runtime",
            DiagnosticSeverity.Info,
            stateBefore: before,
            stateAfter: ScreenIds.HomeTiles,
            trigger: action.ToString(),
            reason: "Menu → home.tiles (home content Phase-2 stub)",
            implementation: ImplementationStatus.Partial);
    }

    private void EnsureMediaSources(ControllerAction action)
    {
        if (_state.Navigation.CurrentScreenId == ScreenIds.MediaSources)
        {
            return;
        }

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

    private static List<int> SelectableIndexes(IReadOnlyList<MediaSource> sources)
    {
        var indexes = new List<int>();
        for (var i = 0; i < sources.Count; i++)
        {
            if (sources[i].Enabled && sources[i].Selectable)
            {
                indexes.Add(i);
            }
        }

        return indexes;
    }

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
