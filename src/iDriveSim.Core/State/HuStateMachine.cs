using iDriveSim.Core.Events;

namespace iDriveSim.Core.State;

/// <summary>
/// Evidence-driven HU UI/session state machine. Transitions are experimental and tagged via context.
/// </summary>
public sealed class HuStateMachine
{
    private readonly object _gate = new();
    private readonly List<HuStateTransition> _history = new();
    private readonly HashSet<(HuState From, HuState To)> _allowed;

    public HuStateMachine(HuState initial = HuState.Boot)
    {
        Current = initial;
        _allowed = BuildDefaultGraph();
    }

    public HuState Current { get; private set; }

    public string? ActiveSessionId { get; private set; }

    public IReadOnlyList<HuStateTransition> History
    {
        get
        {
            lock (_gate)
            {
                return _history.ToList();
            }
        }
    }

    public event Action<HuStateTransition>? Transitioned;

    public event Action<DomainEvent>? EventPublished;

    public bool TryTransition(
        HuState target,
        string trigger,
        string source,
        string? sessionId = null,
        string? evidenceContext = null,
        bool force = false)
    {
        lock (_gate)
        {
            if (Current == target)
            {
                return true;
            }

            if (!force && !_allowed.Contains((Current, target)))
            {
                var invalid = new HuStateTransition(
                    DateTimeOffset.UtcNow,
                    Current,
                    target,
                    trigger,
                    sessionId ?? ActiveSessionId,
                    source,
                    evidenceContext,
                    $"Invalid transition {Current} -> {target}");
                _history.Add(invalid);
                Transitioned?.Invoke(invalid);
                return false;
            }

            var from = Current;
            Current = target;
            if (sessionId is not null)
            {
                ActiveSessionId = sessionId;
            }

            if (target is HuState.Idle or HuState.Boot or HuState.Shutdown or HuState.Error)
            {
                if (trigger is "reset" or "disconnect" or "timeout" or "shutdown" or "error")
                {
                    // keep session id for audit unless hard reset
                }
            }

            if (trigger == "reset")
            {
                ActiveSessionId = null;
            }

            var transition = new HuStateTransition(
                DateTimeOffset.UtcNow,
                from,
                target,
                trigger,
                sessionId ?? ActiveSessionId,
                source,
                evidenceContext,
                null);
            _history.Add(transition);
            Transitioned?.Invoke(transition);
            return true;
        }
    }

    public void Publish(DomainEvent domainEvent)
    {
        EventPublished?.Invoke(domainEvent);
        Apply(domainEvent);
    }

    public void Apply(DomainEvent domainEvent)
    {
        switch (domainEvent)
        {
            case ResetRequested e:
                TryTransition(HuState.Boot, "reset", e.Source, e.SessionId, "UI/CLI reset");
                TryTransition(HuState.Idle, "boot-complete", e.Source, e.SessionId, "auto");
                break;
            case ShutdownRequested e:
                TryTransition(HuState.Shutdown, "shutdown", e.Source, e.SessionId);
                break;
            case BluetoothBecameDiscoverable e:
                TryTransition(HuState.BluetoothDiscoverable, "bt-discoverable", e.Source, e.SessionId);
                break;
            case BluetoothPeerConnected e:
                TryTransition(HuState.BluetoothConnected, "bt-connected", e.Source, e.SessionId);
                break;
            case SessionNegotiationStarted e:
                TryTransition(HuState.SessionNegotiating, "session-negotiating", e.Source, e.SessionId);
                break;
            case BclSessionReady e:
                TryTransition(HuState.BclReady, "bcl-ready", e.Source, e.SessionId);
                break;
            case ConnectedAppsSelected e:
                TryTransition(HuState.ConnectedApps, "ui-connected-apps", e.Source, e.SessionId);
                break;
            case MediaSelected e:
                TryTransition(HuState.Media, "ui-media", e.Source, e.SessionId);
                break;
            case PhoneSelected e:
                TryTransition(HuState.Phone, "ui-phone", e.Source, e.SessionId);
                break;
            case NavigationSelected e:
                TryTransition(HuState.Navigation, "ui-navigation", e.Source, e.SessionId);
                break;
            case MenuPressed e:
                TryTransition(HuState.Idle, "ui-menu", e.Source, e.SessionId);
                break;
            case BackPressed e:
                TryTransition(HuState.Idle, "ui-back", e.Source, e.SessionId);
                break;
            case DisconnectRequested disconnect:
                TryTransition(HuState.Idle, "disconnect", disconnect.Source, disconnect.SessionId);
                break;
            case TransportDisconnected transportDisconnected:
                TryTransition(HuState.Idle, "disconnect", transportDisconnected.Source, transportDisconnected.SessionId);
                break;
            case SessionTimedOut e:
                TryTransition(HuState.Error, "timeout", e.Source, e.SessionId);
                TryTransition(HuState.Idle, "recover", e.Source, e.SessionId, force: true);
                break;
            case ErrorOccurred e:
                TryTransition(HuState.Error, "error", e.Source, e.SessionId, e.Message);
                break;
        }
    }

    public void Reset(string source = "system")
    {
        Publish(new ResetRequested(DateTimeOffset.UtcNow, ActiveSessionId, source));
    }

    private static HashSet<(HuState From, HuState To)> BuildDefaultGraph()
    {
        var edges = new HashSet<(HuState, HuState)>
        {
            (HuState.Boot, HuState.Idle),
            (HuState.Idle, HuState.BluetoothDiscoverable),
            (HuState.Idle, HuState.ConnectedApps),
            (HuState.Idle, HuState.Media),
            (HuState.Idle, HuState.Phone),
            (HuState.Idle, HuState.Navigation),
            (HuState.Idle, HuState.Shutdown),
            (HuState.Idle, HuState.Error),
            (HuState.Idle, HuState.Boot),
            (HuState.BluetoothDiscoverable, HuState.BluetoothConnected),
            (HuState.BluetoothDiscoverable, HuState.Idle),
            (HuState.BluetoothDiscoverable, HuState.Error),
            (HuState.BluetoothConnected, HuState.SessionNegotiating),
            (HuState.BluetoothConnected, HuState.Idle),
            (HuState.BluetoothConnected, HuState.Error),
            (HuState.SessionNegotiating, HuState.BclReady),
            (HuState.SessionNegotiating, HuState.Idle),
            (HuState.SessionNegotiating, HuState.Error),
            (HuState.BclReady, HuState.ConnectedApps),
            (HuState.BclReady, HuState.Media),
            (HuState.BclReady, HuState.Phone),
            (HuState.BclReady, HuState.Navigation),
            (HuState.BclReady, HuState.Idle),
            (HuState.BclReady, HuState.Error),
            (HuState.ConnectedApps, HuState.Idle),
            (HuState.ConnectedApps, HuState.Media),
            (HuState.ConnectedApps, HuState.Phone),
            (HuState.ConnectedApps, HuState.Navigation),
            (HuState.ConnectedApps, HuState.BclReady),
            (HuState.ConnectedApps, HuState.Error),
            (HuState.Media, HuState.Idle),
            (HuState.Media, HuState.ConnectedApps),
            (HuState.Media, HuState.Phone),
            (HuState.Media, HuState.Navigation),
            (HuState.Media, HuState.Error),
            (HuState.Phone, HuState.Idle),
            (HuState.Phone, HuState.ConnectedApps),
            (HuState.Phone, HuState.Media),
            (HuState.Phone, HuState.Navigation),
            (HuState.Phone, HuState.Error),
            (HuState.Navigation, HuState.Idle),
            (HuState.Navigation, HuState.ConnectedApps),
            (HuState.Navigation, HuState.Media),
            (HuState.Navigation, HuState.Phone),
            (HuState.Navigation, HuState.Error),
            (HuState.Error, HuState.Idle),
            (HuState.Error, HuState.Boot),
            (HuState.Error, HuState.Shutdown),
            (HuState.Shutdown, HuState.Boot),
        };
        return edges;
    }
}
