namespace iDriveSim.Bcl;

/// <summary>
/// Desk/field command IDs from bt-analyzer bcl_framer / technology-audit bmw-bcl.
/// EvidenceStatus: FACT (desk code enum) — wire semantics tagged per usage site.
/// </summary>
public enum BclCommand : ushort
{
    Open = 1,
    Data = 2,
    Close = 3,
    Handshake = 4,
    SelectProto = 5,
    DataAck = 6,
    Ack = 7,
    Knock = 8,
    Launch = 9,
    Hangup = 10,
    Broadcast = 11,
    Register = 12,
    Unknown = 0xFFFF
}

public static class BclDestinations
{
    /// <summary>MEASURED / desk: Etch channel id 4004 (0x0FA4).</summary>
    public const ushort Etch = 0x0FA4;

    /// <summary>MEASURED / desk: Watchdog channel id 5001 (0x1389).</summary>
    public const ushort Watchdog = 0x1389;
}

public static class BclConstants
{
    public const int HeaderSize = 8;

    /// <summary>Desk practical limit (BclCarLink). Field PDUs may exceed — see MaxPayloadStrict.</summary>
    public const int MaxPayloadDesk = 4000;

    /// <summary>F20 HS bufferSize 0x4000 — HU→Phone Etch can be plen 5306 (C-BT36).</summary>
    public const int MaxPayloadField = 0x4000;

    /// <summary>INIT magic hex4 — FACT desk / MEASURED field. NOT ASCII "12345678".</summary>
    public static readonly byte[] InitMagic = [0x12, 0x34, 0x56, 0x78];

    /// <summary>Watchdog ping payload — desk FACT / field MEASURED shape.</summary>
    public static readonly byte[] WatchdogPing = [0x13, 0x37, 0x13, 0x37];

    /// <summary>
    /// Silent-HU / MyBMW 56-B bootstrap envelope (LAB_SILENT_HU_INIT_KNOCK).
    /// Not a BclPacket cmd=8 frame — deadbeef…UUID…deadbeefbeef.
    /// </summary>
    public static readonly byte[] KnockEnvelopeMagic = [0xDE, 0xAD, 0xBE, 0xEF];

    public static readonly byte[] KnockEnvelopeTag = [0xDE, 0xAD];

    public static readonly byte[] KnockEnvelopeTrailer = [0xDE, 0xAD, 0xBE, 0xEF, 0xBE, 0xEF];

    /// <summary>UUID-serial inside wire_v5 / Silent-HU knock envelope — LAB FACT.</summary>
    public static readonly byte[] KnockUuidSerial =
        "0e9b90c4-cbe1-4742-8283-d367e9a56619"u8.ToArray();

    public const int KnockEnvelopeSize = 56;
}
