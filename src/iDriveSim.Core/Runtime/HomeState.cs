using iDriveSim.Core.Home;

namespace iDriveSim.Core.Runtime;

public sealed record HomeState(IReadOnlyList<HomeTile> Tiles);
