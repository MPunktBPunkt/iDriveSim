using iDriveSim.Core.Evidence;

namespace iDriveSim.Bcl;

public sealed record BclFrame(
    BclCommand Command,
    ushort Src,
    ushort Dest,
    ushort Length,
    byte[] Payload,
    byte[] Raw,
    EvidenceMetadata Evidence,
    ushort RawCommand = 0)
{
    public string CommandName =>
        Command != BclCommand.Unknown && Enum.IsDefined(typeof(BclCommand), Command)
            ? Command.ToString().ToUpperInvariant()
            : $"UNKNOWN(0x{(RawCommand != 0 ? RawCommand : (ushort)Command):X4})";

    public string? DestLabel => Dest switch
    {
        BclDestinations.Etch => "Etch",
        BclDestinations.Watchdog => "Watchdog",
        _ => null
    };

    public bool IsUnknownCommand => Command == BclCommand.Unknown;
}
