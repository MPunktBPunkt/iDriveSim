namespace iDriveSim.Bcl.Etch;

/// <summary>F20-verified Etch type/field hashes (sdbm seed 5381).</summary>
public static class EtchHashes
{
    public static readonly uint SasCertificate = EtchSdbm.BmwRemoting("sas_certificate"); // 0x304ba8bb
    public static readonly uint ResultSasCertificate = EtchSdbm.BmwRemoting("_result_sas_certificate"); // 0x9c6372b8
    public static readonly uint SasLogin = EtchSdbm.BmwRemoting("sas_login"); // 0x7e002a4d
    public static readonly uint ResultSasLogin = EtchSdbm.BmwRemoting("_result_sas_login"); // 0xa6b0ffca
    public static readonly uint RhmiGetCapabilities = EtchSdbm.BmwRemoting("rhmi_getCapabilities"); // 0x06688121
    public static readonly uint ResultRhmiGetCapabilities = EtchSdbm.BmwRemoting("_result_rhmi_getCapabilities"); // 0x19481364

    public static readonly uint MessageId = EtchSdbm.Hash("_messageId"); // 0x6306b468
    public static readonly uint InReplyTo = EtchSdbm.Hash("_inReplyTo"); // 0xeda8c9a6
    public static readonly uint Result = EtchSdbm.Hash("result"); // 0x8104fdc2
    public static readonly uint Data = EtchSdbm.Hash("data"); // 0x144a776f
    public static readonly uint EtchMap = EtchSdbm.Hash("_Etch_Map"); // 0x7feae04b
    public static readonly uint KeysAndValues = EtchSdbm.Hash("keysAndValues"); // 0xee9ff760

    // Bootstrap creates used after AUTHENTICATED
    public static readonly uint CdsCreate = EtchSdbm.BmwRemoting("cds_create");
    public static readonly uint AmCreate = EtchSdbm.BmwRemoting("am_create");
    public static readonly uint RhmiCreate = EtchSdbm.BmwRemoting("rhmi_create");
    public static readonly uint AvCreate = EtchSdbm.BmwRemoting("av_create");
    public static readonly uint ResultCdsCreate = EtchSdbm.BmwRemoting("_result_cds_create");
    public static readonly uint ResultAmCreate = EtchSdbm.BmwRemoting("_result_am_create");
    public static readonly uint ResultRhmiCreate = EtchSdbm.BmwRemoting("_result_rhmi_create");
    public static readonly uint ResultAvCreate = EtchSdbm.BmwRemoting("_result_av_create");
}
