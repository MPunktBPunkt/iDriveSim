using FluentAssertions;
using iDriveSim.Bcl.Etch;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Bcl.Tests;

public class BasicId5StatePolicyTests
{
    private static readonly byte[] FixedChallenge =
        [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10];

    [Fact]
    public void F20_field_shell_setData_in_state_18_is_accepted_after_s1_removed()
    {
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: true);
        const int handle = 21;
        stub.Behavioral.NoteRhmiInitialize(handle);
        stub.Behavioral.Layouts.SetAudioHmiState(handle, BasicId5ShellModels.StateActions);

        SendStringSetData(stub, handle, MusicRhmiSpine.ModelTitle, "allowed", msgId: 7001);
        stub.RhmiSetDataRejected.Should().Be(0);
        stub.RhmiSetDataMissing.Should().Be(0);
        stub.Behavioral.SetDataSeen.Should().Be(1);
        stub.Behavioral.Layouts.GetAudioHmiState(handle).Should().Be(18);
    }

    [Fact]
    public void F20_field_shell_setData_in_state_24_updates_layout()
    {
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: true);
        const int handle = 21;
        stub.Behavioral.NoteRhmiInitialize(handle);
        stub.Behavioral.Layouts.EnsureDefaultAudioState(handle);
        SendStringSetData(stub, handle, MusicRhmiSpine.ModelTitle, "FM Sender 2", msgId: 7100);
        stub.RhmiSetDataMissing.Should().Be(0);
        stub.Behavioral.SetDataSeen.Should().Be(1);
    }

    [Fact]
    public void Rhmi_setState_wire_updates_getState()
    {
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: true);
        const int handle = 21;
        SendSetState(stub, handle, 18, msgId: 7150);
        var getWire = EncodeTopStruct(
            RhmiGetState,
            [
                (MessageId, EncodeIntValue(7151, forceI64: true)),
                (Handle, EncodeIntValue(handle)),
            ]);
        var reply = Assert.Single(stub.OnEtchData(10, getWire));
        TryExtractIntFieldPublic(reply, Result).Should().Be(18);
    }

    [Fact]
    public void Rhmi_getState_returns_current_audio_hmi_state()
    {
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: true);
        const int handle = 21;
        stub.Behavioral.Layouts.SetAudioHmiState(handle, 24);
        var wire = EncodeTopStruct(
            RhmiGetState,
            [
                (MessageId, EncodeIntValue(7200, forceI64: true)),
                (Handle, EncodeIntValue(handle)),
            ]);
        var reply = Assert.Single(stub.OnEtchData(10, wire));
        TryExtractIntFieldPublic(reply, Result).Should().Be(24);
    }

    [Fact]
    public void PiDrive_list_fixture_rows_apply_to_layout_book()
    {
        var sim = new RhmiBehavioralSimulator();
        const int handle = 21;
        sim.Layouts.SetAudioHmiState(handle, BasicId5ShellModels.StateActions);
        var path = Path.Combine(AppContext.BaseDirectory, "golden", "pidrive-list-570-sample.json");
        var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        var rows = json.RootElement.GetProperty("rows").EnumerateArray()
            .Select(e => e.GetString()!)
            .ToArray();
        sim.ApplySetData(new RhmiSetDataCall(
            handle,
            BasicId5ShellModels.ModelActionsList,
            RhmiSetDataValueKind.Table,
            null,
            null,
            TableRows: rows));
        sim.SetDataSeen.Should().Be(1);
        sim.Layouts.Revision.Should().BeGreaterThan(0);
    }

    private static void SendSetState(EtchSasStub stub, int handle, int stateId, long msgId)
    {
        var wire = EncodeTopStruct(
            RhmiSetState,
            [
                (MessageId, EncodeIntValue(msgId, forceI64: true)),
                (Handle, EncodeIntValue(handle)),
                (State, EncodeIntValue(stateId)),
            ]);
        stub.OnEtchData(10, wire).Should().NotBeEmpty();
    }

    private static void SendStringSetData(EtchSasStub stub, int handle, int modelId, string text, long msgId)
    {
        var wire = EncodeTopStruct(
            RhmiSetData,
            [
                (MessageId, EncodeIntValue(msgId, forceI64: true)),
                (Handle, EncodeIntValue(handle)),
                (ModelId, EncodeIntValue(modelId)),
                (Value, EncodeString(text)),
            ]);
        stub.OnEtchData(10, wire).Should().NotBeEmpty();
    }
}