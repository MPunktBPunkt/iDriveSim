namespace iDriveSim.Core.Runtime;

/// <summary>
/// Aggregated UI/runtime snapshot. Distinct from session/protocol <c>enum HuState</c>.
/// </summary>
public sealed record HuRuntimeState(
    DateTimeOffset LastUpdate,
    NavigationState Navigation,
    MediaState Media);
