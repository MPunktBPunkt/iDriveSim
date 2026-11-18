namespace iDriveSim.Core.Events;

public abstract record DomainEvent(
    DateTimeOffset Timestamp,
    string EventType,
    string? SessionId,
    string Source);

public sealed record StateTransitionRequested(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source,
    State.HuState Target,
    string Trigger) : DomainEvent(Timestamp, nameof(StateTransitionRequested), SessionId, Source);

public sealed record ConnectedAppsSelected(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(ConnectedAppsSelected), SessionId, Source);

public sealed record MediaSelected(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(MediaSelected), SessionId, Source);

public sealed record PhoneSelected(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(PhoneSelected), SessionId, Source);

public sealed record NavigationSelected(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(NavigationSelected), SessionId, Source);

public sealed record BackPressed(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(BackPressed), SessionId, Source);

public sealed record MenuPressed(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(MenuPressed), SessionId, Source);

public sealed record ResetRequested(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(ResetRequested), SessionId, Source);

public sealed record DisconnectRequested(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(DisconnectRequested), SessionId, Source);

public sealed record BluetoothBecameDiscoverable(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(BluetoothBecameDiscoverable), SessionId, Source);

public sealed record BluetoothPeerConnected(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(BluetoothPeerConnected), SessionId, Source);

public sealed record SessionNegotiationStarted(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(SessionNegotiationStarted), SessionId, Source);

public sealed record BclSessionReady(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(BclSessionReady), SessionId, Source);

public sealed record TransportDisconnected(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source,
    string? Reason) : DomainEvent(Timestamp, nameof(TransportDisconnected), SessionId, Source);

public sealed record SessionTimedOut(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(SessionTimedOut), SessionId, Source);

public sealed record ErrorOccurred(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source,
    string Message) : DomainEvent(Timestamp, nameof(ErrorOccurred), SessionId, Source);

public sealed record ShutdownRequested(
    DateTimeOffset Timestamp,
    string? SessionId,
    string Source) : DomainEvent(Timestamp, nameof(ShutdownRequested), SessionId, Source);
