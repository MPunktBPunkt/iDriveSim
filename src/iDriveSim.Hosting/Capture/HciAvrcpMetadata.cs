using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace iDriveSim.Hosting.Capture;

// Bluetooth SIG vendor-dependent AV/C commands on the established AVRCP control channel.
// Each decoded response is self-describing. A transaction label alone is not a request reference.
internal static class HciAvrcpMetadata
{
    private const int MaxAttributes = 32, MaxTextBytes = 256;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static bool Read(HciAnalyzerPacket p, int handle, bool rx, int cid, ReadOnlySpan<byte> b)
    {
        bool response = (b[0] & 2) != 0;
        int pdu = b[9], code = b[3];
        string prefix = $"pdu=0x{pdu:x2} message={(response ? "response" : "command")} "
            + $"label={b[0] >> 4} cid=0x{cid:x4} avc=0x{code:x2}";
        bool Metadata(string fields, bool understood = true)
        {
            p.Emit("AVRCP", "avrcp_metadata", $"{prefix} {fields}", handle, rx);
            return understood;
        }
        bool Open(string reason) => Metadata("fields=undecoded reason=" + reason, false);

        if (b.Length < 13 || BinaryPrimitives.ReadUInt16BigEndian(b[11..]) != b.Length - 13)
            return Open("length");
        if (b[10] != 0) return Open("fragment-or-reserved-bits");
        if (b[4] != 0x48) return Open("not-panel-subunit-0");
        var args = b[13..];
        if (response && code is 0x08 or 0x0a) return Metadata("result=not-implemented-or-rejected");

        if (pdu == 0x20 && response && code == 0x0c) // GetElementAttributes: IMPLEMENTED/STABLE
        {
            if (!TryAttributes(args, out var fields)) return Open("invalid-or-unsupported-attribute-list");
            Metadata($"attributes={args[0]}");
            foreach (var field in fields)
                p.Emit("AVRCP", field.Value == null ? "avrcp_metadata" : "avrcp_element_attribute",
                    $"{prefix} attribute={field.Role} charset={field.Charset} " +
                    (field.Value == null ? $"fields=undecoded reason={field.Reason}" : $"value={field.Value}"), handle, rx);
            return fields.All(field => field.Value != null);
        }
        if (pdu == 0x20 && !response && code == 1) // STATUS request for the current element (all-zero ID)
            return args.Length >= 9 && args.Length == 9 + 4 * args[8] && args[..8].IndexOfAnyExcept((byte)0) == -1
                ? Metadata($"requested-attributes={args[8]}") : Open("invalid-request");
        if (pdu == 0x31)
        {
            bool request = !response && code == 3 && args.Length == 5;
            bool notification = response && code is 0x0d or 0x0f && CompleteNotification(args);
            if (!request && !notification) return Open("invalid-or-unsupported-notification");
            string phase = request ? "register" : code == 0x0f ? "interim" : "changed";
            p.Emit("AVRCP", "avrcp_notification", $"{prefix} eventId=0x{args[0]:x2} phase={phase}", handle, rx);
            return true;
        }
        return Open("unsupported");
    }

    private sealed record Field(string Role, int Charset, string? Value, string? Reason);

    private static bool TryAttributes(ReadOnlySpan<byte> args, out List<Field> fields)
    {
        fields = [];
        if (args.IsEmpty || args[0] > MaxAttributes) return false;
        int count = args[0];
        args = args[1..];
        Span<uint> seen = stackalloc uint[count];
        for (int i = 0; i < count; i++)
        {
            if (args.Length < 8) return false;
            uint id = BinaryPrimitives.ReadUInt32BigEndian(args);
            int charset = BinaryPrimitives.ReadUInt16BigEndian(args[4..]);
            int size = BinaryPrimitives.ReadUInt16BigEndian(args[6..]);
            if (size > args.Length - 8 || seen[..i].Contains(id)) return false;
            seen[i] = id;
            string? role = id switch { 1 => "title", 2 => "artist", 3 => "album", _ => null };
            if (role != null)
            {
                string? value = null;
                string? reason = charset != 106 ? "unsupported-charset" : size > MaxTextBytes ? "text-limit" : null;
                if (reason == null)
                {
                    try
                    {
                        string text = Utf8.GetString(args.Slice(8, size));
                        if (text.Any(char.IsControl)) reason = "non-text";
                        else value = JsonSerializer.Serialize(text); // bounded, single-line, quoted
                    }
                    catch (DecoderFallbackException) { reason = "invalid-utf8"; }
                }
                fields.Add(new(role, charset, value, reason));
            }
            args = args[(8 + size)..];
        }
        return args.IsEmpty;
    }

    // Validate the full event-specific shape; never output track UID, position or other opaque data.
    private static bool CompleteNotification(ReadOnlySpan<byte> args) => !args.IsEmpty && args[0] switch
    {
        0x01 or 0x06 or 0x07 or 0x0d => args.Length == 2,
        0x02 => args.Length == 9,
        0x03 or 0x04 or 0x09 or 0x0a => args.Length == 1,
        0x05 or 0x0b => args.Length == 5,
        0x08 => args.Length >= 2 && args.Length == 2 + 2 * args[1],
        0x0c => args.Length == 3,
        _ => false
    };
}
