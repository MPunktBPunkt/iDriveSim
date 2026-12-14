using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class RhmiSetDataDecoderTests
{
    private static byte[] LoadFixture(string name)
    {
        var path = Path.Combine(B3GoldenFixture.ResolveRoot(), "rhmi", name);
        return File.ReadAllBytes(path);
    }

    [Fact]
    public void B3_field_wire_decodes_IMAGEDATA()
    {
        var wire = LoadFixture("setdata_imagedata_h23_m454.bin");
        var call = RhmiSetDataDecoder.TryDecode(wire);
        call.Should().NotBeNull();
        call!.Handle.Should().Be(23);
        call.ModelId.Should().Be(454);
        call.Kind.Should().Be(RhmiSetDataValueKind.ImageData);
        call.ImageBytes.Should().NotBeNull();
        call.ImageBytes!.Length.Should().Be(422);
        call.ImageContentType.Should().Be("image/png");
    }

    [Fact]
    public void B3_field_wire_decodes_IMAGEID()
    {
        var wire = LoadFixture("setdata_imageid_h23_m467.bin");
        var call = RhmiSetDataDecoder.TryDecode(wire);
        call.Should().NotBeNull();
        call!.Kind.Should().Be(RhmiSetDataValueKind.ImageId);
        call.ModelId.Should().Be(467);
        call.ResourceId.Should().Be(155);
    }

    [Fact]
    public void EncodeImageData_round_trips()
    {
        var wire = LoadFixture("setdata_imagedata_h23_m454.bin");
        var golden = RhmiSetDataDecoder.TryDecode(wire);
        golden!.ImageBytes.Should().NotBeNull();
        var encoded = RhmiSetDataDecoder.EncodeImageDataRequest(23, 900, golden.ImageBytes!, msgId: 99);
        var again = RhmiSetDataDecoder.TryDecode(encoded);
        again.Should().NotBeNull();
        again!.Kind.Should().Be(RhmiSetDataValueKind.ImageData);
        again.ModelId.Should().Be(900);
        again.ImageBytes.Should().Equal(golden.ImageBytes);
    }

    [Fact]
    public void ImageId_zero_is_rejected_by_stub()
    {
        var req = RhmiSetDataDecoder.EncodeImageIdRequest(23, 502, imageId: 0, msgId: 12);
        var stub = new EtchSasStub(challenge: Enumerable.Range(1, 16).Select(i => (byte)i).ToArray());
        var replies = stub.OnEtchData(10, req);
        replies.Should().ContainSingle();
        stub.RhmiSetDataRejected.Should().Be(1);
        stub.LastRhmiError.Should().Contain("IMAGEID");
    }
}