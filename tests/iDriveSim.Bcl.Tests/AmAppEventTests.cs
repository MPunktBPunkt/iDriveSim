using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class AmAppEventTests
{
    private const string MusicIdent = "me.hufman.androidautoidrive.music";
    private const string NotificationIdent = "me.hufman.androidautoidrive.notifications";
    private const string YoutubeAppId = "androidautoidrive.com.google.android.youtube";
    private const string GoogleAppId = "androidautoidrive.com.google.android.googlequicksearchbox";

    [Fact]
    public void App_start_names_AM_APP_START_inside_a_custom_struct()
    {
        var packet = EtchSasStub.BuildAppEvent(15, MusicIdent, YoutubeAppId, msgId: 7);
        var member = EnumValue(EtchHashes.AmEvent, EtchHashes.AmAppStart);

        EtchCodec.TryExtractTypeHash(packet).Should().Be(EtchHashes.AmOnAppEvent);
        EtchCodec.TryExtractMessageId(packet).Should().Be(7);
        EtchCodec.TryExtractHandle(packet).Should().Be(15);
        EtchCodec.TryExtractStringField(packet, EtchHashes.Ident).Should().Be(MusicIdent);
        EtchCodec.TryExtractStringField(packet, EtchHashes.AppId).Should().Be(YoutubeAppId);
        Contains(packet, member).Should().BeTrue();
        member[0].Should().Be(EtchCodec.TcCustom);
    }

    [Fact]
    public void Start_is_queued_on_the_registering_am_client_only()
    {
        var idle = new BclSessionHandler();
        idle.TryStartApp("app.youtube").Should().BeFalse();
        idle.DrainOutbound().Should().BeEmpty();

        var hu = new BclSessionHandler();
        Ingest(hu, 42, EtchHashes.AmCreate);
        Ingest(hu, 42, EtchHashes.AmRegisterApp,
            (EtchHashes.AppId, EtchCodec.EncodeString(YoutubeAppId)),
            (EtchSdbm.Hash("name"), EtchCodec.EncodeString("YouTube")));
        hu.TryStartApp("app.youtube").Should().BeFalse("ident is still missing");

        Ingest(hu, 42, EtchHashes.AmAddAppEventHandler,
            (EtchHashes.Ident, EtchCodec.EncodeString(MusicIdent)));
        hu.TryStartApp("app.youtube").Should().BeTrue();
        var youtube = DataFrame(hu);
        youtube.Src.Should().Be(42);
        youtube.Dest.Should().Be(BclDestinations.Etch);
        EtchCodec.TryExtractHandle(youtube.Payload).Should().Be(10);
        EtchCodec.TryExtractStringField(youtube.Payload, EtchHashes.Ident).Should().Be(MusicIdent);
        EtchCodec.TryExtractStringField(youtube.Payload, EtchHashes.AppId).Should().Be(YoutubeAppId);
        Contains(youtube.Payload, EnumValue(EtchHashes.AmEvent, EtchHashes.AmAppStart)).Should().BeTrue();
        Encoding.UTF8.GetString(youtube.Payload).Should().NotContain(NotificationIdent);

        Ingest(hu, 9, EtchHashes.AmCreate);
        Ingest(hu, 9, EtchHashes.AmAddAppEventHandler,
            (EtchHashes.Ident, EtchCodec.EncodeString(NotificationIdent)));
        Ingest(hu, 9, EtchHashes.AmRegisterApp,
            (EtchHashes.AppId, EtchCodec.EncodeString(GoogleAppId)),
            (EtchSdbm.Hash("name"), EtchCodec.EncodeString("Google")));
        hu.TryStartApp("app.google").Should().BeTrue();
        var google = DataFrame(hu);
        google.Src.Should().Be(9);
        EtchCodec.TryExtractHandle(google.Payload).Should().Be(11);
        EtchCodec.TryExtractStringField(google.Payload, EtchHashes.Ident).Should().Be(NotificationIdent);
        EtchCodec.TryExtractStringField(google.Payload, EtchHashes.AppId).Should().Be(GoogleAppId);

        hu.TryStartApp("app.youtube").Should().BeTrue();
        DataFrame(hu).Src.Should().Be(42);
        hu.TryStartApp("app.missing").Should().BeFalse();
        hu.DrainOutbound().Should().BeEmpty();
    }

    [Fact]
    public void Screen_mirror_id_longer_than_31_bytes_can_be_started()
    {
        const string mirrorId = "io.bimmergestalt.idriveconnectaddons.screenmirror";
        mirrorId.Length.Should().Be(49);

        var hu = new BclSessionHandler();
        Ingest(hu, 13, EtchHashes.AmCreate);
        Ingest(hu, 13, EtchHashes.AmAddAppEventHandler,
            (EtchHashes.Ident, TinyString(mirrorId)));
        Ingest(hu, 13, EtchHashes.AmRegisterApp,
            (EtchHashes.AppId, TinyString(mirrorId)),
            (EtchSdbm.Hash("name"), EtchCodec.EncodeString("Screen Mirroring")));

        hu.TryStartApp("app.screen-mirroring").Should().BeTrue();
        var frame = DataFrame(hu);
        frame.Src.Should().Be(13);
        EtchCodec.TryExtractStringField(frame.Payload, EtchHashes.Ident).Should().Be(mirrorId);
        EtchCodec.TryExtractStringField(frame.Payload, EtchHashes.AppId).Should().Be(mirrorId);
    }

    [Fact]
    public void App_event_result_is_observed_and_not_answered()
    {
        var hu = new BclSessionHandler();
        var result = EtchCodec.EncodeTopStruct(
            EtchHashes.ResultAmOnAppEvent,
            [
                (EtchHashes.InReplyTo, EtchCodec.EncodeIntValue(9, forceI64: true)),
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(10, forceI64: true)),
            ]);
        hu.Ingest(new BclEncoder().Encode(BclCommand.Data, 42, BclDestinations.Etch, result));

        hu.Etch!.AppEventResults.Should().Be(1);
        hu.Etch.UnhandledSeen.Should().Be(0);
        var raw = hu.DrainOutbound().Should().ContainSingle().Subject;
        new BclDecoder().Feed(raw).Should().ContainSingle().Subject.Command.Should().Be(BclCommand.DataAck);
    }

    private static byte[] TinyString(string text)
    {
        var utf = Encoding.UTF8.GetBytes(text);
        var buf = new byte[2 + utf.Length];
        buf[0] = EtchCodec.TcString;
        buf[1] = (byte)utf.Length;
        utf.CopyTo(buf, 2);
        return buf;
    }

    private static void Ingest(
        BclSessionHandler hu,
        ushort src,
        uint typeHash,
        params (uint Field, byte[] Value)[] fields)
    {
        var body = EtchCodec.EncodeTopStruct(
            typeHash,
            [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true)), .. fields]);
        hu.Ingest(new BclEncoder().Encode(BclCommand.Data, src, BclDestinations.Etch, body));
        hu.DrainOutbound();
    }

    private static BclFrame DataFrame(BclSessionHandler hu)
    {
        var raw = hu.DrainOutbound().Should().ContainSingle().Subject;
        return new BclDecoder().Feed(raw).Should().ContainSingle().Subject;
    }

    private static byte[] EnumValue(uint typeHash, uint memberHash)
    {
        var type = new byte[4];
        var field = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(type, typeHash);
        BinaryPrimitives.WriteUInt32BigEndian(field, memberHash);
        return [EtchCodec.TcCustom, EtchCodec.TcInt, .. type, 0x01, EtchCodec.TcInt, .. field, EtchCodec.TcBoolTrue, EtchCodec.TcNone];
    }

    private static bool Contains(ReadOnlySpan<byte> haystack, ReadOnlySpan<byte> needle)
    {
        for (var i = 0; i + needle.Length <= haystack.Length; i++)
        {
            if (haystack.Slice(i, needle.Length).SequenceEqual(needle))
            {
                return true;
            }
        }

        return false;
    }
}
