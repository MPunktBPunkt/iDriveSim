using FluentAssertions;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class EtchSasStubTests
{
    private static readonly byte[] FixedChallenge =
        [0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F];

    [Fact]
    public void Sdbm_hashes_match_field_verified_constants()
    {
        EtchHashes.SasCertificate.Should().Be(0x304ba8bb);
        EtchHashes.ResultSasCertificate.Should().Be(0x9c6372b8);
        EtchHashes.SasLogin.Should().Be(0x7e002a4d);
        EtchHashes.ResultSasLogin.Should().Be(0xa6b0ffca);
        EtchHashes.RhmiGetCapabilities.Should().Be(0x06688121);
        EtchHashes.ResultRhmiGetCapabilities.Should().Be(0x19481364);
        EtchHashes.MessageId.Should().Be(0x6306b468);
        EtchHashes.InReplyTo.Should().Be(0xeda8c9a6);
        EtchHashes.Result.Should().Be(0x8104fdc2);
    }

    [Fact]
    public void Challenge_payload_is_wire_exact_67_bytes()
    {
        var expected = Convert.FromHexString(
            "deadbeef0000003b03869c6372b803868104fdc28b10000102030405060708090a0b0c0d0e0f86eda8c9a6870000000000000001866306b46887000000000000000181");
        var actual = EtchSasStub.BuildSasChallengePayload(FixedChallenge, inReplyTo: 1, msgId: 1);
        actual.Should().Equal(expected);
    }

    [Fact]
    public void Login_ok_payload_is_wire_exact_44_bytes()
    {
        var expected = Convert.FromHexString(
            "deadbeef000000240386a6b0ffca0286eda8c9a6870000000000000002866306b46887000000000000000381");
        var actual = EtchSasStub.BuildSasLoginOkPayload(inReplyTo: 2, msgId: 3);
        actual.Should().Equal(expected);
    }

    [Fact]
    public void Open_etch_is_silent_f20_full()
    {
        var stub = new EtchSasStub(FixedChallenge);
        stub.OnEtchOpen(10).Should().BeEmpty();
        stub.OpensSeen.Should().Be(1);
    }

    [Fact]
    public void Cert_then_login_then_caps_session()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var certReq = MinimalRequest(EtchHashes.SasCertificate, msgId: 10);
        var loginReq = MinimalRequest(EtchHashes.SasLogin, msgId: 11);
        var capsReq = MinimalRequest(EtchHashes.RhmiGetCapabilities, msgId: 12);

        var r1 = stub.OnEtchData(10, certReq);
        r1.Should().HaveCount(1);
        EtchCodec.TryExtractTypeHash(r1[0]).Should().Be(EtchHashes.ResultSasCertificate);
        stub.ChallengesSent.Should().Be(1);

        var r2 = stub.OnEtchData(10, loginReq);
        r2.Should().HaveCount(1);
        EtchCodec.TryExtractTypeHash(r2[0]).Should().Be(EtchHashes.ResultSasLogin);
        stub.LoginsSeen.Should().Be(1);

        var r3 = stub.OnEtchData(10, capsReq);
        r3.Should().HaveCount(1);
        EtchCodec.TryExtractTypeHash(r3[0]).Should().Be(EtchHashes.ResultRhmiGetCapabilities);
        stub.CapsSent.Should().Be(1);
    }

    [Fact]
    public void Session_handler_etch_replies_use_phone_src_4004()
    {
        var hu = new BclSessionHandler(etchStub: new EtchSasStub(FixedChallenge));
        hu.Ingest(BclConstants.InitMagic);
        hu.DrainOutbound();

        var enc = new BclEncoder(BclConstants.MaxPayloadField);
        var open = enc.Encode(BclCommand.Open, 10, BclDestinations.Etch, ReadOnlySpan<byte>.Empty);
        hu.Ingest(open);
        var afterOpen = hu.DrainOutbound();
        afterOpen.Should().ContainSingle(); // DATAACK only
        new BclDecoder(BclConstants.MaxPayloadField).Feed(afterOpen[0]).Single().Command
            .Should().Be(BclCommand.DataAck);

        var certReq = MinimalRequest(EtchHashes.SasCertificate, msgId: 1);
        var data = enc.Encode(BclCommand.Data, 10, BclDestinations.Etch, certReq);
        hu.Ingest(data);
        var chunks = hu.DrainOutbound();
        chunks.Should().HaveCount(2); // DATAACK + Etch DATA
        var frames = new BclDecoder(BclConstants.MaxPayloadField)
            .Feed(chunks[0].Concat(chunks[1]).ToArray());
        var etch = frames.Single(f => f.Command == BclCommand.Data);
        etch.Src.Should().Be(10);
        etch.Dest.Should().Be(BclDestinations.Etch);
        EtchCodec.TryExtractTypeHash(etch.Payload).Should().Be(EtchHashes.ResultSasCertificate);
        hu.EtchRepliesSent.Should().Be(1);
    }

    [Fact]
    public void Knock_cmd_gets_no_dataack()
    {
        var hu = new BclSessionHandler();
        hu.Ingest(BclConstants.InitMagic);
        hu.DrainOutbound();
        var knock = new BclEncoder().Encode(BclCommand.Knock, 0, 0, new byte[4]);
        hu.Ingest(knock);
        hu.DrainOutbound().Should().BeEmpty();
        hu.LastTransportEvent.Should().Be("knock_rx");
    }

    [Fact]
    public void Fragmented_cert_is_reassembled()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var full = MinimalRequest(EtchHashes.SasCertificate, msgId: 7);
        var a = full.AsSpan(0, 20).ToArray();
        var b = full.AsSpan(20).ToArray();
        stub.OnEtchData(12, a).Should().BeEmpty();
        var replies = stub.OnEtchData(12, b);
        replies.Should().HaveCount(1);
        stub.ChallengesSent.Should().Be(1);
    }

    [Fact]
    public void Default_stub_loads_f20_cds_profile()
    {
        FieldCapabilities.ClearCache();
        FieldCdsProfile.ClearCache();
        CdsPropertyIdents.ClearCache();
        var stub = new EtchSasStub(FixedChallenge);
        stub.CdsValues.Count.Should().BeGreaterThan(40);
        stub.CdsValues["engine.RPMSpeed"].Should().Be("""{"RPMSpeed":2450}""");
        stub.CdsValues["driving.speedActual"].Should().Contain("speedActual");
    }

    [Fact]
    public void Cds_speedActual_without_request_ident_uses_profile_ident()
    {
        FieldCdsProfile.ClearCache();
        CdsPropertyIdents.ClearCache();
        var stub = new EtchSasStub(FixedChallenge);
        var req = CdsGetPropertyRequest("driving.speedActual", handle: 10, msgId: 22);
        var replies = stub.OnEtchData(12, req);
        replies.Should().HaveCount(2);
        EtchCodec.TryExtractStringField(replies[1], EtchHashes.Ident).Should().Be("42");
        EtchCodec.TryExtractStringField(replies[1], EtchHashes.PropertyValue).Should().Contain("speedActual");
    }

    [Fact]
    public void Cds_getProperty_VIN_returns_void_and_event()
    {
        var stub = new EtchSasStub(FixedChallenge, vin: SyntheticVehicleFixtures.TestVin);
        var req = CdsGetPropertyRequest("vehicle.VIN", handle: 10, msgId: 20);
        var replies = stub.OnEtchData(12, req);
        replies.Should().HaveCount(2);
        EtchCodec.TryExtractTypeHash(replies[0]).Should().Be(EtchHashes.ResultCdsGetPropertyAsync);
        EtchCodec.TryExtractTypeHash(replies[1]).Should().Be(EtchHashes.CdsOnPropertyChangedEvent);
        EtchCodec.TryExtractStringField(replies[1], EtchHashes.PropertyName).Should().Be("vehicle.VIN");
        EtchCodec.TryExtractStringField(replies[1], EtchHashes.PropertyValue).Should().Contain(SyntheticVehicleFixtures.TestVin);
        EtchCodec.TryExtractStringField(replies[1], EtchHashes.Ident).Should().Be("87");
        stub.CdsEventsSent.Should().Be(1);
    }

    [Fact]
    public void Cds_language_event_echoes_the_request_ident()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var request = EtchCodec.EncodeTopStruct(
            EtchHashes.CdsGetPropertyAsync,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(21, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(11)),
                (EtchHashes.Ident, EtchCodec.EncodeString("83")),
                (EtchHashes.PropertyName, EtchCodec.EncodeString("vehicle.language")),
            ]);
        var replies = stub.OnEtchData(14, request);
        replies.Should().HaveCount(2);
        EtchCodec.TryExtractTypeHash(replies[1]).Should().Be(EtchHashes.CdsOnPropertyChangedEvent);
        EtchCodec.TryExtractStringField(replies[1], EtchHashes.Ident).Should().Be("83");
        EtchCodec.TryExtractStringField(replies[1], EtchHashes.PropertyName).Should().Be("vehicle.language");
        EtchCodec.TryExtractStringField(replies[1], EtchHashes.PropertyValue).Should().Contain("\"language\":1");
        stub.LastEvent.Should().Be("cds_property_tx vehicle.language ident=83");
    }

    [Fact]
    public void Rhmi_setData_gets_void_ack()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.RhmiSetData, msgId: 5));
        replies.Should().HaveCount(1);
        EtchCodec.TryExtractTypeHash(replies[0]).Should().Be(EtchHashes.ResultRhmiSetData);
        stub.VoidAcksSent.Should().Be(1);
        stub.RhmiSetDataSeen.Should().Be(1);
    }

    [Fact]
    public void Am_registerApp_void_ack_increments_counter()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.AmRegisterApp, msgId: 7));
        replies.Should().HaveCount(1);
        EtchCodec.TryExtractTypeHash(replies[0]).Should().Be(EtchHashes.ResultAmRegisterApp);
        stub.AmRegisterAppSeen.Should().Be(1);
        stub.LastEvent.Should().StartWith("am_registerApp_void_ok");
    }

    [Fact]
    public void Am_showLoadingHint_and_sas_logout_are_void_acks()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var loading = stub.OnEtchData(10, MinimalRequest(EtchHashes.AmShowLoadingHint, msgId: 4));
        loading.Should().ContainSingle();
        EtchCodec.TryExtractTypeHash(loading[0]).Should().Be(EtchHashes.ResultAmShowLoadingHint);
        stub.UnhandledSeen.Should().Be(0);
        stub.LastEvent.Should().Be("am_showLoadingHint_void_ok");

        var logout = stub.OnEtchData(10, MinimalRequest(EtchHashes.SasLogout, msgId: 5));
        logout.Should().ContainSingle();
        EtchCodec.TryExtractTypeHash(logout[0]).Should().Be(EtchHashes.ResultSasLogout);
        stub.LastEvent.Should().Be("sas_logout_void_ok");
    }

    [Fact]
    public void Am_create_increments_kind_counter()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.AmCreate, msgId: 8));
        replies.Should().HaveCount(1);
        stub.AmCreateSeen.Should().Be(1);
        stub.LastEvent.Should().Contain("kind=am");
    }

    [Fact]
    public void Unhandled_type_hash_is_counted()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var replies = stub.OnEtchData(10, MinimalRequest(0xDEADBEEFu, msgId: 9));
        replies.Should().BeEmpty();
        stub.UnhandledSeen.Should().Be(1);
        stub.UnhandledTypeHashes.Should().ContainKey("0xDEADBEEF");
        stub.LastEvent.Should().StartWith("etch_unhandled");
    }

    [Fact]
    public void CheckResource_unknown_is_false()
    {
        var stub = new EtchSasStub(FixedChallenge, capabilitiesSource: RhmiCapabilitiesSource.LabStub);
        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.RhmiCheckResource, msgId: 6));
        replies.Should().HaveCount(1);
        EtchCodec.TryExtractTypeHash(replies[0]).Should().Be(EtchHashes.ResultRhmiCheckResource);
        stub.RhmiCheckResourceFalse.Should().Be(1);
    }

    [Fact]
    public void Field_profile_accepts_any_checkResource_digest()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var hash = Enumerable.Repeat((byte)0xAB, 16).ToArray();
        var request = EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiCheckResource,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(6, forceI64: true)),
                (EtchHashes.Hash, EncodeBytes(hash)),
            ]);
        var replies = stub.OnEtchData(10, request);
        replies.Should().ContainSingle();
        stub.RhmiCheckResourceTrue.Should().Be(1);
        stub.RhmiCheckResourceFalse.Should().Be(0);
        stub.LastEvent.Should().Be("rhmi_check_resource_true");
    }

    [Fact]
    public void Info_getSystemInfo_returns_build_map()
    {
        var expected = Convert.FromHexString(
            "deadbeef0000004e038674ca64470386eda8c9a6870000000000000007866306b4688700000000000000c9868104fdc295867feae04b0186ee9ff7609196010293056275696c64930a4632305f4c616253696d818181");
        var stub = new EtchSasStub(FixedChallenge);
        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.InfoGetSystemInfo, msgId: 7));
        replies.Should().ContainSingle().Which.Should().Equal(expected);
    }

    [Fact]
    public void Ver_getVersion_returns_VersionInfo_4_0_0()
    {
        // Golden from bt-analyzer etch_codec: EtchStruct("VersionInfo", {major:4, minor:0, revision:0}).
        var expected = Convert.FromHexString(
            "deadbeef000000430386252104430386eda8c9a687000000000000002a866306b4688700000000000000c9868104fdc29486eb4b89440386d433243404864a61e8300086880312e0008181");
        EtchSasStub.BuildVersionInfoResult(EtchHashes.ResultVerGetVersion, inReplyTo: 42, msgId: 201)
            .Should().Equal(expected);

        var stub = new EtchSasStub(FixedChallenge);
        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.VerGetVersion, msgId: 42));
        replies.Should().ContainSingle().Which.Should().Equal(expected);
        stub.LastEvent.Should().Be("ver_getVersion VersionInfo 4.0.0");
        stub.UnhandledSeen.Should().Be(0);
    }

    [Fact]
    public void Cds_getVersion_returns_the_same_VersionInfo()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.CdsGetVersion, msgId: 42));
        replies.Should().ContainSingle().Which.Should().Equal(
            EtchSasStub.BuildVersionInfoResult(EtchHashes.ResultCdsGetVersion, inReplyTo: 42, msgId: 201));
        stub.LastEvent.Should().Be("cds_getVersion VersionInfo 4.0.0");
    }

    [Fact]
    public void Default_stub_serves_Field_B3_capabilities_map()
    {
        FieldCapabilities.ClearCache();
        var stub = new EtchSasStub(FixedChallenge);
        stub.CapabilitiesSource.Should().Be(RhmiCapabilitiesSource.FieldB3);
        stub.ActiveCapabilities.Count.Should().BeGreaterThanOrEqualTo(100);
        stub.ActiveCapabilities.Should().ContainKey("iva_A4A_FOR_ANDROID");

        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.RhmiGetCapabilities, msgId: 12));
        replies.Should().HaveCount(1);
        replies[0].Length.Should().Be(FieldCapabilities.FieldWireWrappedSize);
        stub.LastEvent.Should().StartWith("rhmi_capabilities_tx field_wire_n=");
        stub.ActiveCapabilities.Count.Should().Be(176);
    }

    [Fact]
    public void Unknown_description_is_a_cache_miss_and_textdb_stays_a_hit()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var unknown = Enumerable.Repeat((byte)0xCD, 16).ToArray();
        stub.OnEtchData(10, ResourceCheck(unknown, EtchHashes.ResourceDescription, msgId: 6));
        stub.RhmiCheckResourceFalse.Should().Be(1);
        stub.Behavioral.Resources.Lookup(Convert.ToHexString(unknown).ToLowerInvariant())
            .Should().Be(RhmiResourceStatus.Missing);

        var music = Convert.FromHexString(MusicRhmiSpine.DescriptionMd5Hex);
        stub.OnEtchData(10, ResourceCheck(music, EtchHashes.ResourceDescription, msgId: 7));
        stub.RhmiCheckResourceTrue.Should().Be(1);

        var textdb = Enumerable.Repeat((byte)0x11, 16).ToArray();
        stub.OnEtchData(10, ResourceCheck(textdb, EtchHashes.ResourceTextDb, msgId: 8));
        stub.RhmiCheckResourceTrue.Should().Be(2);
        stub.RhmiCheckResourceFalse.Should().Be(1);
    }

    [Fact]
    public void SetResource_xml_and_setData_render_the_phone_menu()
    {
        var stub = new EtchSasStub(FixedChallenge);
        var xml = """
            <pluginApps>
              <pluginApp applicationType="Multimedia">
                <models>
                  <raDataModel id="10"/>
                  <raListModel id="20"/>
                </models>
                <hmiStates>
                  <hmiState id="1" textModel="10">
                    <components>
                      <label id="2" model="10"/>
                      <list id="3" model="20"/>
                    </components>
                  </hmiState>
                </hmiStates>
              </pluginApp>
            </pluginApps>
            """;
        var request = EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiSetResource,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(6, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(40)),
                (EtchHashes.Data, EncodeBytes(System.Text.Encoding.UTF8.GetBytes(xml))),
            ]);
        stub.OnEtchData(10, request);
        stub.LastEvent.Should().Be("rhmi_set_resource_ok layout");
        stub.Behavioral.Apps.Register(40, "androidautoidrive.com.audible.application");
        stub.Behavioral.ApplySetData(new RhmiSetDataCall(40, 10, RhmiSetDataValueKind.String, "Bibliothek", null));
        stub.Behavioral.ApplySetData(new RhmiSetDataCall(
            40, 20, RhmiSetDataValueKind.Table, null, null, ["Weiterhören", "Meine Bibliothek"]));

        var menu = stub.Behavioral.Layouts.Render(stub.Behavioral.Apps.GetAppId)
            .Should().ContainSingle().Subject;
        menu.Title.Should().Be("Bibliothek");
        menu.AppId.Should().Be("androidautoidrive.com.audible.application");
        menu.Rows.Select(row => row.Label).Should().Equal("Weiterhören", "Meine Bibliothek");
    }

    [Fact]
    public void Field_caps_seed_music_description_cache_hit()
    {
        FieldCapabilities.ClearCache();
        var stub = new EtchSasStub(FixedChallenge);
        stub.Behavioral.Resources.Lookup(MusicRhmiSpine.DescriptionMd5Hex)
            .Should().Be(RhmiResourceStatus.Available);
        var replies = stub.OnEtchData(10, MinimalRequest(EtchHashes.RhmiCheckResource, msgId: 6));
        replies.Should().HaveCount(1);
        stub.RhmiCheckResourceTrue.Should().Be(1);
        stub.LastEvent.Should().Be("rhmi_check_resource_true");
    }

    private static byte[] MinimalRequest(uint typeHash, long msgId)
    {
        // 03 86 <type> 01 86 <_messageId> 87 <i64> 81
        var body = new List<byte> { 0x03, 0x86 };
        var th = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(th, typeHash);
        body.AddRange(th);
        body.Add(0x01);
        body.Add(0x86);
        var fh = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(fh, EtchHashes.MessageId);
        body.AddRange(fh);
        body.Add(0x87);
        var mid = new byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(mid, msgId);
        body.AddRange(mid);
        body.Add(0x81);
        return EtchCodec.Wrap(body.ToArray());
    }

    private static byte[] ResourceCheck(byte[] hash, uint member, long msgId) =>
        EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiCheckResource,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Hash, EncodeBytes(hash)),
                (EtchSdbm.Hash("type"), EtchCodec.EncodeEnum(EtchHashes.RhmiResourceType, member)),
            ]);

    private static byte[] EncodeBytes(byte[] data)
    {
        var buf = new List<byte> { EtchCodec.TcBytes };
        buf.AddRange(EtchCodec.EncodeIntValue(data.Length));
        buf.AddRange(data);
        return buf.ToArray();
    }

    private static byte[] CdsGetPropertyRequest(string propertyName, int handle, long msgId) =>
        EtchCodec.EncodeTopStruct(
            EtchHashes.CdsGetPropertyAsync,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(msgId, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)),
                (EtchHashes.PropertyName, EtchCodec.EncodeString(propertyName)),
            ]);
}
