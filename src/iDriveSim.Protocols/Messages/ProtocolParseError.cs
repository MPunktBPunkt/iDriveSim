namespace iDriveSim.Protocols.Messages;

public enum ProtocolParseErrorKind
{
    None,
    Truncated,
    InvalidLength,
    PayloadTooLarge,
    UnknownCommand
}

public sealed record ProtocolParseError(
    ProtocolParseErrorKind Kind,
    string Detail,
    byte[]? RawSnippet = null);
