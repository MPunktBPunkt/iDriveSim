using FluentAssertions;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Bcl.Tests;

public class RhmiBehavioralSimulatorTests
{
    [Fact]
    public void Spotify_is_media_source_not_am_app()
    {
        var catalog = new AmAppCatalog();
        catalog.SeedB3FieldApps();
        catalog.Apps.Should().HaveCount(5);
        catalog.ContainsName("Spotify").Should().BeFalse();
        catalog.ContainsName("Screen Mirroring").Should().BeTrue();
    }

    [Fact]
    public void AmAppCatalog_Register_upserts_by_package_or_name()
    {
        var catalog = new AmAppCatalog();
        catalog.Register(new("Google", "OnlineServices", "com.google.android.googlequicksearchbox", 1));
        catalog.Register(new("Google", "OnlineServices", "com.google.android.googlequicksearchbox", 2));
        catalog.Register(new("Amazon Alexa", "OnlineServices", "com.amazon.dee.app", null));
        catalog.Register(new("Amazon Alexa", "OnlineServices", "com.amazon.dee.app", 9));
        catalog.Apps.Should().HaveCount(2);
        catalog.Apps[0].Field5.Should().Be(2);
        catalog.Apps[1].Field5.Should().Be(9);
    }

    [Fact]
    public void Spine_setData_binds_the_music_handle_when_create_did_not()
    {
        var sim = new RhmiBehavioralSimulator { RequireMusicRegistration = true };
        sim.RegisteredMusicHandle.Should().BeNull();
        sim.ApplySetData(30, MusicRhmiSpine.ModelTitle, "Hit That");
        sim.RegisteredMusicHandle.Should().Be(30);
        sim.Music.Title.Should().Be("Hit That");
        sim.Music.Updates.Should().Be(1);
    }

    [Fact]
    public void Scrolling_suffix_does_not_replace_the_full_title()
    {
        var music = new RhmiMusicState();
        music.ApplySetData(MusicRhmiSpine.ModelArtist, "Botanik Outdoors Shorts");
        music.ApplySetData(MusicRhmiSpine.ModelTitle, "Ein geheimes Versteck im Stumpf einer jahrhundertealten Eiche");
        music.ApplySetData(MusicRhmiSpine.ModelTitle, "mes Versteck im Stumpf einer jahrhundertealten Eiche");

        music.Title.Should().Be("Ein geheimes Versteck im Stumpf einer jahrhundertealten Eiche");
        music.ApplySetData(MusicRhmiSpine.ModelTitle, "Ein anderer Film");
        music.Artist.Should().Be("Botanik Outdoors Shorts");
        music.Title.Should().Be("Ein anderer Film");
    }

    [Fact]
    public void Music_NP_spine_ok_without_model_444_source()
    {
        var music = new RhmiMusicState
        {
            Artist = "3 Doors Down",
            Title = "Kryptonite"
        };
        music.HasMinimalNowPlayingSpine().Should().BeTrue();
        music.Source.Should().BeNull();
    }

    [Fact]
    public void AmRegisterAppDecoder_rejects_binary_name_fragments()
    {
        // Craft printable "qFy" between non-printables — must not become an app name.
        var junk = System.Text.Encoding.ASCII.GetBytes("qFy");
        var buf = new byte[32 + junk.Length];
        BitConverter.TryWriteBytes(buf.AsSpan(0), EtchHashes.AmRegisterApp);
        junk.CopyTo(buf.AsSpan(16));
        AmRegisterAppDecoder.TryDecode(buf).Should().BeNull();
    }

    [Fact]
    public void AmRegisterAppDecoder_accepts_pidrive_wire_shape()
    {
        var pkt = EtchCodec.EncodeTopStruct(
            EtchHashes.AmRegisterApp,
            [
                (EtchHashes.MessageId, EtchCodec.EncodeIntValue(10, forceI64: true)),
                (EtchHashes.Handle, EtchCodec.EncodeIntValue(11)),
                (EtchSdbm.Hash("id"), EtchCodec.EncodeString("me.pidrive.app")),
                (EtchSdbm.Hash("name"), EtchCodec.EncodeString("PiDrive")),
                (EtchSdbm.Hash("category"), EtchCodec.EncodeString("Multimedia")),
                (EtchSdbm.Hash("appId"), EtchCodec.EncodeString("me.pidrive.app")),
                (EtchSdbm.Hash("appName"), EtchCodec.EncodeString("PiDrive")),
            ]);
        var app = AmRegisterAppDecoder.TryDecode(pkt);
        app.Should().NotBeNull();
        app!.Name.Should().Be("PiDrive");
        app.Package.Should().Be("me.pidrive.app");
        app.Category.Should().Be("Multimedia");
    }

    [Fact]
    public void AmRegisterAppDecoder_accepts_basic_values_map_wire_shape()
    {
        static byte[] Struct(uint type, params (uint, byte[])[] fields) =>
            [EtchCodec.TcCustom, .. EtchCodec.EncodeTopStruct(type, fields)[9..]];
        static byte[] ArrayValue(byte dimensions, IEnumerable<byte[]> values)
        {
            var items = values.ToArray();
            return [EtchCodec.TcArray, EtchCodec.TcAny, dimensions, .. EtchCodec.EncodeIntValue(items.Length),
                .. items.SelectMany(x => x), EtchCodec.TcNone];
        }

        var pkt = EtchCodec.EncodeTopStruct(
            EtchHashes.AmRegisterApp,
            [
                (EtchSdbm.Hash("appId"), EtchCodec.EncodeString("lab.idrive.basic")),
                (EtchSdbm.Hash("values"), Struct(EtchHashes.EtchMap,
                    (EtchHashes.KeysAndValues, ArrayValue(1, [
                        [1], EtchCodec.EncodeString("iDrive Basic"),
                        [3], EtchCodec.EncodeString("Multimedia")
                    ]))))
            ]);
        var app = AmRegisterAppDecoder.TryDecode(pkt);
        app.Should().NotBeNull();
        app!.Name.Should().Be("iDrive Basic");
        app.Package.Should().Be("lab.idrive.basic");
        app.Category.Should().Be("Multimedia");
    }

    [Fact]
    public void Handle_23_is_music_application()
    {
        var apps = new RhmiApplicationRegistry();
        apps.SeedB3FieldHandles();
        apps.IsMusicHandle(23).Should().BeTrue();
        apps.GetAppId(23).Should().Be(MusicRhmiSpine.MusicAppId);
        apps.IsMusicHandle(21).Should().BeFalse();
    }

    [Fact]
    public void Lab_stub_checkResource_stays_false_without_seed()
    {
        var stub = new EtchSasStub(
            challenge: [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16],
            capabilitiesSource: RhmiCapabilitiesSource.LabStub);
        stub.Mode.Should().Be(SimulatorMode.LabStub);
        stub.CapabilitiesSource.Should().Be(RhmiCapabilitiesSource.LabStub);
        var replies = stub.OnEtchData(
            10,
            EtchCodec.EncodeTopStruct(
                EtchHashes.RhmiCheckResource,
                [(EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, forceI64: true))]));
        replies.Should().HaveCount(1);
        stub.RhmiCheckResourceFalse.Should().Be(1);
        stub.LastEvent.Should().Be("rhmi_check_resource_false");
    }
}
