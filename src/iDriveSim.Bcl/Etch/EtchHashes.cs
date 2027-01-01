namespace iDriveSim.Bcl.Etch;

/// <summary>F20-verified Etch type/field hashes (sdbm seed 5381).</summary>
public static class EtchHashes
{
    public static readonly uint SasCertificate = EtchSdbm.BmwRemoting("sas_certificate");
    public static readonly uint ResultSasCertificate = EtchSdbm.BmwRemoting("_result_sas_certificate");
    public static readonly uint SecurityException = EtchSdbm.BmwRemoting("SecurityException");
    public static readonly uint ServiceException = EtchSdbm.BmwRemoting("ServiceException");
    public static readonly uint ErrorCode = EtchSdbm.Hash("errorCode");
    public static readonly uint DetailMessage = EtchSdbm.Hash("detailMessage");
    public static readonly uint FieldId = EtchSdbm.Hash("id");
    public static readonly uint FieldType = EtchSdbm.Hash("type");
    public static readonly uint SasLogin = EtchSdbm.BmwRemoting("sas_login");
    public static readonly uint ResultSasLogin = EtchSdbm.BmwRemoting("_result_sas_login");
    public static readonly uint SasPermission = EtchSdbm.BmwRemoting("sas_permission");
    public static readonly uint ResultSasPermission = EtchSdbm.BmwRemoting("_result_sas_permission");

    public static readonly uint RhmiGetCapabilities = EtchSdbm.BmwRemoting("rhmi_getCapabilities");
    public static readonly uint ResultRhmiGetCapabilities = EtchSdbm.BmwRemoting("_result_rhmi_getCapabilities");
    public static readonly uint RhmiCheckResource = EtchSdbm.BmwRemoting("rhmi_checkResource");
    public static readonly uint ResultRhmiCheckResource = EtchSdbm.BmwRemoting("_result_rhmi_checkResource");
    public static readonly uint RhmiSetResource = EtchSdbm.BmwRemoting("rhmi_setResource");
    public static readonly uint ResultRhmiSetResource = EtchSdbm.BmwRemoting("_result_rhmi_setResource");
    public static readonly uint RhmiResourceType = EtchSdbm.BmwRemoting("RHMIResourceType");
    public static readonly uint RhmiResourceData = EtchSdbm.BmwRemoting("RHMIResourceData");
    public static readonly uint RhmiResourceIdentifier = EtchSdbm.BmwRemoting("RHMIResourceIdentifier");
    public static readonly uint ResourceImageData = EtchSdbm.Hash("IMAGEDATA");
    public static readonly uint ResourceImageId = EtchSdbm.Hash("IMAGEID");
    public static readonly uint ResourceTextId = EtchSdbm.Hash("TEXTID");
    public static readonly uint ResourceDescription = EtchSdbm.Hash("DESCRIPTION");
    public static readonly uint ResourceTextDb = EtchSdbm.Hash("TEXTDB");
    public static readonly uint ResourceImageDb = EtchSdbm.Hash("IMAGEDB");
    public static readonly uint RhmiSetData = EtchSdbm.BmwRemoting("rhmi_setData");
    public static readonly uint ResultRhmiSetData = EtchSdbm.BmwRemoting("_result_rhmi_setData");
    public static readonly uint RhmiSetProperty = EtchSdbm.BmwRemoting("rhmi_setProperty");
    public static readonly uint ResultRhmiSetProperty = EtchSdbm.BmwRemoting("_result_rhmi_setProperty");
    public static readonly uint RhmiInitialize = EtchSdbm.BmwRemoting("rhmi_initialize");
    public static readonly uint ResultRhmiInitialize = EtchSdbm.BmwRemoting("_result_rhmi_initialize");
    public static readonly uint RhmiGetState = EtchSdbm.BmwRemoting("rhmi_getState");
    public static readonly uint ResultRhmiGetState = EtchSdbm.BmwRemoting("_result_rhmi_getState");
    public static readonly uint RhmiSetState = EtchSdbm.BmwRemoting("rhmi_setState");
    public static readonly uint ResultRhmiSetState = EtchSdbm.BmwRemoting("_result_rhmi_setState");
    public static readonly uint RhmiCreateVersion = EtchSdbm.BmwRemoting("rhmi_create_version");
    public static readonly uint ResultRhmiCreateVersion = EtchSdbm.BmwRemoting("_result_rhmi_create_version");
    public static readonly uint RhmiAckActionEvent = EtchSdbm.BmwRemoting("rhmi_ackActionEvent");
    public static readonly uint ResultRhmiAckActionEvent = EtchSdbm.BmwRemoting("_result_rhmi_ackActionEvent");
    public static readonly uint RhmiTriggerEvent = EtchSdbm.BmwRemoting("rhmi_triggerEvent");
    public static readonly uint ResultRhmiTriggerEvent = EtchSdbm.BmwRemoting("_result_rhmi_triggerEvent");
    public static readonly uint RhmiOnActionEvent = EtchSdbm.BmwRemoting("rhmi_onActionEvent");
    public static readonly uint RhmiAddActionEventHandler = EtchSdbm.BmwRemoting("rhmi_addActionEventHandler");
    public static readonly uint ResultRhmiAddActionEventHandler =
        EtchSdbm.BmwRemoting("_result_rhmi_addActionEventHandler");
    public static readonly uint RhmiAddHmiEventHandler = EtchSdbm.BmwRemoting("rhmi_addHmiEventHandler");
    public static readonly uint ResultRhmiAddHmiEventHandler =
        EtchSdbm.BmwRemoting("_result_rhmi_addHmiEventHandler");

    public static readonly uint AmRegisterApp = EtchSdbm.BmwRemoting("am_registerApp");
    public static readonly uint ResultAmRegisterApp = EtchSdbm.BmwRemoting("_result_am_registerApp");
    public static readonly uint AmAddAppEventHandler = EtchSdbm.BmwRemoting("am_addAppEventHandler");
    public static readonly uint ResultAmAddAppEventHandler = EtchSdbm.BmwRemoting("_result_am_addAppEventHandler");
    public static readonly uint AmShowLoadingHint = EtchSdbm.BmwRemoting("am_showLoadingHint");
    public static readonly uint ResultAmShowLoadingHint = EtchSdbm.BmwRemoting("_result_am_showLoadingHint");
    public static readonly uint AmShowLoadedSuccessHint = EtchSdbm.BmwRemoting("am_showLoadedSuccessHint");
    public static readonly uint ResultAmShowLoadedSuccessHint = EtchSdbm.BmwRemoting("_result_am_showLoadedSuccessHint");
    public static readonly uint AmShowLoadedFailHint = EtchSdbm.BmwRemoting("am_showLoadedFailHint");
    public static readonly uint ResultAmShowLoadedFailHint = EtchSdbm.BmwRemoting("_result_am_showLoadedFailHint");
    public static readonly uint SasLogout = EtchSdbm.BmwRemoting("sas_logout");
    public static readonly uint ResultSasLogout = EtchSdbm.BmwRemoting("_result_sas_logout");

    public static readonly uint CdsGetPropertyAsync = EtchSdbm.BmwRemoting("cds_getPropertyAsync");
    public static readonly uint ResultCdsGetPropertyAsync = EtchSdbm.BmwRemoting("_result_cds_getPropertyAsync");
    public static readonly uint CdsAddPropertyChangedEventHandler =
        EtchSdbm.BmwRemoting("cds_addPropertyChangedEventHandler");
    public static readonly uint ResultCdsAddPropertyChangedEventHandler =
        EtchSdbm.BmwRemoting("_result_cds_addPropertyChangedEventHandler");
    public static readonly uint CdsOnPropertyChangedEvent =
        EtchSdbm.BmwRemoting("cds_onPropertyChangedEvent");

    public static readonly uint VerGetVersion = EtchSdbm.BmwRemoting("ver_getVersion");
    public static readonly uint ResultVerGetVersion = EtchSdbm.BmwRemoting("_result_ver_getVersion");
    public static readonly uint CdsGetVersion = EtchSdbm.BmwRemoting("cds_getVersion");
    public static readonly uint ResultCdsGetVersion = EtchSdbm.BmwRemoting("_result_cds_getVersion");
    public static readonly uint VersionInfo = EtchSdbm.BmwRemoting("VersionInfo");
    public static readonly uint InfoGetSystemInfo = EtchSdbm.BmwRemoting("info_getSystemInfo");
    public static readonly uint ResultInfoGetSystemInfo = EtchSdbm.BmwRemoting("_result_info_getSystemInfo");
    public static readonly uint AvRequestConnection = EtchSdbm.BmwRemoting("av_requestConnection");
    public static readonly uint ResultAvRequestConnection = EtchSdbm.BmwRemoting("_result_av_requestConnection");
    public static readonly uint AvConnectionGranted = EtchSdbm.BmwRemoting("av_connectionGranted");
    public static readonly uint AvPlayerStateChanged = EtchSdbm.BmwRemoting("av_playerStateChanged");
    public static readonly uint AvRequestPlayerState = EtchSdbm.BmwRemoting("av_requestPlayerState");
    public static readonly uint ResultAvRequestPlayerState =
        EtchSdbm.BmwRemoting("_result_av_requestPlayerState");
    public static readonly uint AvMultimediaButtonEvent = EtchSdbm.BmwRemoting("av_multimediaButtonEvent");
    public static readonly uint ResultAvMultimediaButtonEvent =
        EtchSdbm.BmwRemoting("_result_av_multimediaButtonEvent");
    public static readonly uint AvButtonEvent = EtchSdbm.BmwRemoting("AVButtonEvent");
    public static readonly uint AvEventSkipDown = EtchSdbm.Hash("AV_EVENT_SKIP_DOWN");
    public static readonly uint AvEventSkipUp = EtchSdbm.Hash("AV_EVENT_SKIP_UP");
    public static readonly uint AmOnAppEvent = EtchSdbm.BmwRemoting("am_onAppEvent");
    public static readonly uint ResultAmOnAppEvent = EtchSdbm.BmwRemoting("_result_am_onAppEvent");
    public static readonly uint AmEvent = EtchSdbm.BmwRemoting("AMEvent");
    public static readonly uint AmAppStart = EtchSdbm.Hash("AM_APP_START");

    public static readonly uint MessageId = EtchSdbm.Hash("_messageId");
    public static readonly uint InReplyTo = EtchSdbm.Hash("_inReplyTo");
    public static readonly uint Result = EtchSdbm.Hash("result");
    public static readonly uint Data = EtchSdbm.Hash("data");
    public static readonly uint Hash = EtchSdbm.Hash("hash");
    public static readonly uint PropertyName = EtchSdbm.Hash("propertyName");
    public static readonly uint PropertyValue = EtchSdbm.Hash("propertyValue");
    public static readonly uint Handle = EtchSdbm.Hash("handle");
    public static readonly uint State = EtchSdbm.Hash("state");
    public static readonly uint ModelId = EtchSdbm.Hash("modelId");
    public static readonly uint Value = EtchSdbm.Hash("value");
    public static readonly uint ComponentId = EtchSdbm.Hash("componentId");
    public static readonly uint PropertyId = EtchSdbm.Hash("propertyId");
    public static readonly uint ActionId = EtchSdbm.Hash("actionId");
    public static readonly uint EventId = EtchSdbm.Hash("eventId");
    public static readonly uint Event = EtchSdbm.Hash("event");
    public static readonly uint Ident = EtchSdbm.Hash("ident");
    public static readonly uint Args = EtchSdbm.Hash("args");
    public static readonly uint AppId = EtchSdbm.Hash("appId");
    public static readonly uint Major = EtchSdbm.Hash("major");
    public static readonly uint Minor = EtchSdbm.Hash("minor");
    public static readonly uint Revision = EtchSdbm.Hash("revision");
    public static readonly uint EtchMap = EtchSdbm.Hash("_Etch_Map");
    public static readonly uint KeysAndValues = EtchSdbm.Hash("keysAndValues");

    public static readonly uint CdsCreate = EtchSdbm.BmwRemoting("cds_create");
    public static readonly uint AmCreate = EtchSdbm.BmwRemoting("am_create");
    public static readonly uint RhmiCreate = EtchSdbm.BmwRemoting("rhmi_create");
    public static readonly uint AvCreate = EtchSdbm.BmwRemoting("av_create");
    public static readonly uint MapCreate = EtchSdbm.BmwRemoting("map_create");
    public static readonly uint ResultCdsCreate = EtchSdbm.BmwRemoting("_result_cds_create");
    public static readonly uint ResultAmCreate = EtchSdbm.BmwRemoting("_result_am_create");
    public static readonly uint ResultRhmiCreate = EtchSdbm.BmwRemoting("_result_rhmi_create");
    public static readonly uint ResultAvCreate = EtchSdbm.BmwRemoting("_result_av_create");
    public static readonly uint ResultMapCreate = EtchSdbm.BmwRemoting("_result_map_create");
}
