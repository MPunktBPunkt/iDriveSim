using iDriveSim.Core.Communication;

namespace iDriveSim.Core.Runtime;

public sealed record CommunicationState(IReadOnlyList<CommunicationMenuEntry> Items);
