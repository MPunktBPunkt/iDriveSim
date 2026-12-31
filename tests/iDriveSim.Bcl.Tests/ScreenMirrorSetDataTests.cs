using iDriveSim.Bcl.Etch;
using FluentAssertions;

namespace iDriveSim.Bcl.Tests;

public sealed class ScreenMirrorSetDataTests
{
    [Fact]
    public void Mirror_handle_26_accepts_model_531_imagedata()
    {
        var sim = new RhmiBehavioralSimulator(seedB3: true);
        sim.NoteRhmiInitialize(ScreenMirrorRhmiSpine.F20Handle);
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 };
        var call = new RhmiSetDataCall(
            ScreenMirrorRhmiSpine.F20Handle,
            ScreenMirrorRhmiSpine.ModelFullscreenImage,
            RhmiSetDataValueKind.ImageData,
            null,
            MessageId: null,
            ImageBytes: jpeg,
            ImageContentType: "image/jpeg");

        sim.ShouldRejectSetData(call).Should().BeFalse();
        sim.ApplySetData(call);
        sim.ImageDataSeen.Should().Be(1);
        sim.LastLiveFrame.Should().NotBeNull();
        sim.LastLiveFrame!.ModelId.Should().Be(531);
        sim.LastLiveFrame.Handle.Should().Be(26);
    }

    [Fact]
    public void Mirror_permission_strings_update_layout_preview()
    {
        var sim = new RhmiBehavioralSimulator(seedB3: true);
        sim.ApplySetData(ScreenMirrorRhmiSpine.F20Handle, ScreenMirrorRhmiSpine.ModelGrantPrompt, "Grant mirroring permission");
        sim.SetDataSeen.Should().Be(1);
    }
}