using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

/// <summary>M2b — ID5 shell setData (447/445/456/455, toolbar IMAGEID 465–475).</summary>
public class RhmiM2bShellSetDataTests
{
    private static readonly byte[] FixedChallenge =
        [0x01, 0x02, 0x03, 0x04, 0x05, 0x06, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10];

    [Fact]
    public void F20_field_accepts_IMAGEID_on_toolbar_model_465()
    {
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: true);
        var req = RhmiSetDataDecoder.EncodeImageIdRequest(MusicRhmiSpine.MusicHandle, 465, imageId: 154, msgId: 8000);
        stub.OnEtchData(10, req).Should().NotBeEmpty();
        stub.RhmiSetDataRejected.Should().Be(0);
        stub.Behavioral.Music.ToolbarImageIds[465].Should().Be(154);
    }

    [Fact]
    public void F20_field_rejects_IMAGEDATA_on_toolbar_model_465()
    {
        var stub = new EtchSasStub(FixedChallenge, fieldProfile: true);
        var png = LoadFixture("setdata_imagedata_h23_m454.bin");
        var golden = RhmiSetDataDecoder.TryDecode(png);
        golden!.ImageBytes.Should().NotBeNull();
        var req = RhmiSetDataDecoder.EncodeImageDataRequest(
            MusicRhmiSpine.MusicHandle,
            465,
            golden.ImageBytes!,
            msgId: 8001);
        stub.OnEtchData(10, req).Should().ContainSingle();
        stub.RhmiSetDataRejected.Should().Be(1);
        stub.LastRhmiError.Should().Be("MALFORMED");
    }

    [Fact]
    public void Album_art_small_model_updates_music_cover_flag()
    {
        var sim = new RhmiBehavioralSimulator();
        sim.ApplySetData(MusicRhmiSpine.MusicHandle, MusicRhmiSpine.ModelAlbumArtSmall, "jpeg-bytes-opaque");
        sim.Music.CoverPresent.Should().BeTrue();
        sim.Music.LastModelId.Should().Be(MusicRhmiSpine.ModelAlbumArtSmall);
    }

    private static byte[] LoadFixture(string name)
    {
        var path = Path.Combine(B3GoldenFixture.ResolveRoot(), "rhmi", name);
        return File.ReadAllBytes(path);
    }
}