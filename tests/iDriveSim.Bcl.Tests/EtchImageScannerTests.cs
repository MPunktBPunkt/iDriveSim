using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class EtchImageScannerTests
{
    [Fact]
    public void Extract_finds_a_png_embedded_in_junk_and_ignores_a_bare_jpeg_marker()
    {
        var png = MinimalPng();
        var junk = new byte[] { 0x01, 0x02, 0xFF, 0xD8, 0x00, 0x11 };
        var message = junk.Concat(png).Concat(new byte[] { 0x09, 0x09 }).ToArray();

        var found = EtchImageScanner.Extract(message);

        found.Should().ContainSingle();
        found[0].ContentType.Should().Be("image/png");
        found[0].Bytes.Should().Equal(png);
    }

    [Fact]
    public void Extract_finds_a_jpeg_with_a_start_of_frame()
    {
        var jpeg = MinimalJpeg();
        var found = EtchImageScanner.Extract(jpeg);

        found.Should().ContainSingle();
        found[0].ContentType.Should().Be("image/jpeg");
        found[0].Bytes.Should().Equal(jpeg);
    }

    [Fact]
    public void Am_registerApp_png_is_kept_as_the_app_icon()
    {
        var stub = new EtchSasStub(Enumerable.Repeat((byte)0x11, 16).ToArray());
        var packet = EtchCodec.EncodeTopStruct(
            EtchHashes.AmRegisterApp,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(7, forceI64: true)),
                (EtchSdbm.Hash("name"), EtchCodec.EncodeString("YouTube")),
                (EtchSdbm.Hash("icon"), EtchCodec.EncodeBytes(MinimalPng())),
            ]);

        stub.OnEtchData(10, packet);

        var image = stub.Behavioral.Images.Should().ContainSingle().Subject;
        image.Kind.Should().Be("icon");
        image.Label.Should().Be("YouTube");
        image.ContentType.Should().Be("image/png");
        stub.Behavioral.AmApps.Apps.Should().ContainSingle();
        stub.Behavioral.AmApps.Apps[0].IconId.Should().Be(image.Id);
    }

    [Fact]
    public void SetData_cover_png_is_kept_and_bound_to_the_music_state()
    {
        var stub = new EtchSasStub(Enumerable.Repeat((byte)0x11, 16).ToArray());
        var packet = EtchCodec.EncodeTopStruct(
            EtchHashes.RhmiSetData,
            [
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(MusicRhmiSpine.MusicHandle)),
                (EtchHashes.ModelId, EtchCodec.EncodeIntValue(MusicRhmiSpine.ModelCover)),
                (EtchHashes.Value, EtchCodec.EncodeString("Hit That")),
                (EtchSdbm.Hash("image"), EtchCodec.EncodeBytes(MinimalPng())),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(3, forceI64: true)),
            ]);

        stub.OnEtchData(10, packet);

        var image = stub.Behavioral.Images.Should().ContainSingle().Subject;
        image.Kind.Should().Be("cover");
        image.Label.Should().Be("Hit That");
        stub.Behavioral.Music.CoverPresent.Should().BeTrue();
        stub.Behavioral.Music.CoverImageId.Should().Be(image.Id);
    }

    private static byte[] MinimalPng()
    {
        var ihdr = new byte[13];
        ihdr[3] = 1;
        ihdr[7] = 1;
        ihdr[8] = 8;
        ihdr[9] = 2;
        return [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..Chunk("IHDR", ihdr), ..Chunk("IEND", [])];
    }

    private static byte[] Chunk(string type, byte[] data)
    {
        var buf = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(buf, (uint)data.Length);
        Encoding.ASCII.GetBytes(type).CopyTo(buf, 4);
        data.CopyTo(buf.AsSpan(8));
        return buf;
    }

    private static byte[] MinimalJpeg() =>
    [
        0xFF, 0xD8,
        0xFF, 0xC0, 0x00, 0x0B,
        0x08, 0x00, 0x01, 0x00, 0x01, 0x01, 0x01, 0x11, 0x00,
        0xFF, 0xD9,
    ];
}
