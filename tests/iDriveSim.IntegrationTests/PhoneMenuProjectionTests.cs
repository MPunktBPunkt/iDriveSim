using System.Text.Json;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Core.Navigation;
using iDriveSim.Core.Runtime;
using iDriveSim.Core.Time;
using iDriveSim.Hosting;
using iDriveSim.Transport.Abstractions;

namespace iDriveSim.IntegrationTests;

public class PhoneMenuProjectionTests
{
    [Fact]
    public void Recorded_B3_media_values_render_without_seeding_a_demo_or_a_fixed_handle()
    {
        var runtime = new HuRuntime(new SystemClock(), new DiagnosticEventCollector());
        var handler = new BclSessionHandler();
        handler.Etch!.Behavioral.RequireMusicRegistration = true;
        using var projection = new PhoneMenuProjection(runtime, "field-values-replay");
        void Ingest(byte[] data)
        {
            handler.Ingest(Frame(data));
            projection.OnProgress(handler);
        }
        Ingest(CreateMusic());
        var handle = runtime.State.Media.PhoneSession!.MusicHandle!.Value;
        var trace = Path.Combine(AppContext.BaseDirectory, "fixtures", "b3-music-trace.jsonl");
        foreach (var line in File.ReadLines(trace))
        {
            using var json = JsonDocument.Parse(line);
            var entry = json.RootElement;
            if (entry.GetProperty("event").GetString() == "am_registerApp")
                Ingest(RegisterApp(entry.GetProperty("name").GetString()!, entry.GetProperty("package").GetString()!));
            if (entry.GetProperty("event").GetString() == "setData" &&
                entry.GetProperty("modelId").GetInt32() is int model and (444 or 445 or 446 or 447 or 451 or 452 or 655))
                Ingest(Set(handle, model, EtchCodec.EncodeString(entry.GetProperty("value").GetString()!)));
        }
        var phone = runtime.State.Media.PhoneSession!;
        Assert.Equal(5, phone.Apps.Count);
        Assert.DoesNotContain(phone.Apps, a => a.Label == "Spotify");
        Assert.Equal("2:32", phone.Music!.Position?.Trim());
        Assert.Equal("3:58", phone.Music.Duration?.Trim());
        Assert.Equal(phone.Music.SourceId, runtime.State.Navigation.SelectedItemId);
        runtime.Apply(ControllerAction.Press);
        var screen = runtime.ProjectCurrentScreen()!;
        Assert.Equal("Spotify", screen.Title);
        Assert.Equal("Halestorm, I Prevail", screen.Subtitle);
        Assert.Contains(screen.Items, i => i.Type == "track" && i.Label == "can u see me in the dark?");
    }

    [Theory]
    [InlineData("Spotify", "Esther", "Fährboot", "Nächste Folge")]
    [InlineData("Küchenradio", "さくら", "Mittagskonzert", "Morgenprogramm")]
    public void Framed_phone_payload_drives_template_and_replaces_open_list(
        string source, string artist, string title, string row)
    {
        var diagnostics = new DiagnosticEventCollector();
        var runtime = new HuRuntime(new SystemClock(), diagnostics);
        var handler = new BclSessionHandler();
        handler.Etch!.Behavioral.RequireMusicRegistration = true;
        using var projection = new PhoneMenuProjection(runtime, "synthetic-test");
        void Send(byte[] packet)
        {
            // Etch split across BCL DATA packets; BCL header split across TCP reads.
            foreach (var fragment in packet.Chunk(19))
            {
                var bcl = Frame(fragment);
                handler.Ingest(bcl.AsSpan(0, 3));
                handler.Ingest(bcl.AsSpan(3));
                projection.OnProgress(handler);
            }
        }
        Send(CreateMusic());
        var h = Assert.IsType<int>(runtime.State.Media.PhoneSession!.MusicHandle);
        Assert.NotEqual(23, h);
        Send(Set(23, 447, EtchCodec.EncodeString("historical handle: ignore")));
        Assert.Null(runtime.State.Media.PhoneSession!.Music);
        Send(RegisterApp("Radio Ω", "sample.radio"));
        Assert.Contains(runtime.State.Media.Sources, s => s.Label == "Radio Ω");
        Send(Set(h, 445, EtchCodec.EncodeString(artist)));
        Assert.Equal("Handy-Musik", runtime.State.Media.PhoneSession!.Music!.HeaderTitle);
        Assert.DoesNotContain(runtime.State.Media.Sources, s => s.Label == "Spotify");
        Send(Set(h, 444, EtchCodec.EncodeString(source)));
        Send(Set(h, 446, EtchCodec.EncodeString("Album 1")));
        Send(Set(h, 447, EtchCodec.EncodeString(title)));
        Send(Set(h, 440, [63])); // F20 compact integer (not TC_BYTE)
        Send(Set(h, 458, Table("Zurück", row)));
        var live = runtime.State.Media.PhoneSession!;
        Send(Set(h, 445, EtchCodec.EncodeBytes("opaque, not a label"u8)));
        Assert.Equal(live.MusicUpdates, runtime.State.Media.PhoneSession!.MusicUpdates);
        Assert.Equal(artist, runtime.State.Media.PhoneSession!.Music!.Artist);
        Assert.Equal(63, live.Music!.ProgressGauge);
        Assert.Equal(artist, live.Music.Artist);
        Assert.Equal(title, live.Music.TrackTitle);
        Assert.Equal(live.Music.SourceId, runtime.State.Media.ActiveSourceId);
        while (runtime.State.Navigation.SelectedItemId != live.Music.SourceId)
        {
            var before = runtime.State.Navigation.SelectedItemId;
            runtime.Apply(ControllerAction.RotateClockwise);
            Assert.NotEqual(before, runtime.State.Navigation.SelectedItemId);
        }
        runtime.Apply(ControllerAction.Press);
        Assert.Equal(source, runtime.ProjectCurrentScreen()!.Title);
        Assert.Contains(runtime.ProjectCurrentScreen()!.Items, item => item.Label == title);
        runtime.Apply(ControllerAction.RotateCounterClockwise);
        runtime.Apply(ControllerAction.Press);
        Assert.Equal(new[] { "Zurück", row }, runtime.ProjectCurrentScreen()!.Items.Select(i => i.Label));

        Send(Set(h, 458, Table("Andere Zeile")));
        Send(Set(h, 446, EtchCodec.EncodeString("Album 2")));
        Send(Set(h, 447, EtchCodec.EncodeString("")));
        Assert.Equal("Album 2", runtime.State.Media.PhoneSession!.Music!.Album);
        Assert.Equal("", runtime.State.Media.PhoneSession!.Music!.TrackTitle);
        Assert.Equal("Andere Zeile", Assert.Single(runtime.ProjectCurrentScreen()!.Items).Label);
        Send(Set(h, 458, Table()));
        Assert.Empty(runtime.State.Media.PhoneSession!.Music!.MenuRows!);
        Assert.DoesNotContain(runtime.ProjectCurrentScreen()!.Items, i => i.Label == "Mediathek");
        Send(Set(h, 444, EtchCodec.EncodeString("Weitere Quelle")));
        var switched = runtime.State.Media.PhoneSession!.Music!;
        Assert.Equal("Weitere Quelle", switched.HeaderTitle);
        Assert.Null(switched.Artist);
        Assert.Null(switched.Album);
        Assert.Empty(switched.MenuRows!);
        projection.Dispose();
        Assert.Null(runtime.State.Media.PhoneSession);
        Assert.Null(runtime.State.Media.NowPlaying);
        Assert.DoesNotContain(runtime.State.Media.Sources, s => s.Label == source || s.Label == "Radio Ω");
        Assert.Equal(ScreenIds.MediaSources, runtime.ProjectCurrentScreen()!.Id);
        Assert.Contains(diagnostics.Snapshot(), d => d.EventType == "phone-menu-input" && d.Trigger == "synthetic-test");
    }

    [Fact]
    public void Idle_notice_clears_display_without_dropping_handle_or_replaying_old_fields()
    {
        var events = new DiagnosticEventCollector();
        var runtime = new HuRuntime(new SystemClock(), events);
        var handler = new BclSessionHandler();
        using var projection = new PhoneMenuProjection(runtime, "synthetic-test");
        handler.Ingest(Frame(CreateMusic()));
        handler.Ingest(Frame(Set(10, 447, EtchCodec.EncodeString("Vor der Pause"))));
        projection.OnProgress(handler);
        projection.OnIdle(handler);
        Assert.Null(runtime.State.Media.PhoneSession);
        Assert.Equal(BclSessionState.Active, handler.State);
        Assert.Contains(events.Snapshot(), d => d.EventType == "phone-menu-idle");
        handler.Ingest(Frame(Set(10, 445, EtchCodec.EncodeString("Nach der Pause"))));
        projection.OnProgress(handler);
        Assert.Equal("Nach der Pause", runtime.State.Media.PhoneSession!.Music!.Artist);
        Assert.Null(runtime.State.Media.PhoneSession!.Music!.TrackTitle);
    }

    [Fact]
    public async Task Repeated_init_starts_clean_epoch_even_on_same_fragmented_bridge_stream()
    {
        // The middle four bytes appear inside artwork, not at a frame boundary.
        var bytes = new byte[][]
        {
            BclConstants.InitMagic, Frame(CreateMusic()), Frame(Set(10, 447, EtchCodec.EncodeString("First"))),
            Frame(Set(10, 455, EtchCodec.EncodeBytes([0xFF, 0xD8, 0xFF]))),
            Frame(Set(10, 456, EtchCodec.EncodeBytes(BclConstants.InitMagic))),
            BclConstants.InitMagic, Frame(CreateMusic()), Frame(Set(10, 445, EtchCodec.EncodeString("Second")))
        }.SelectMany(b => b).ToArray();
        await using var wire = new PhoneBridgeEpochStream(new ChunkedInput(bytes));
        var runtime = new HuRuntime(new SystemClock(), new DiagnosticEventCollector());
        for (var epoch = 0; epoch < 2; epoch++)
        {
            using var projection = new PhoneMenuProjection(runtime, "synthetic-test");
            var options = new BclSessionRunnerOptions
            {
                StopWhenActive = false, RequireMusicRegistration = true,
                OnProgress = hu =>
                {
                    if (hu.State == BclSessionState.Active) wire.MarkActive();
                    projection.OnProgress(hu);
                }
            };
            var result = await new BclSessionRunner(options).RunAsync(wire, "synthetic-test");
            Assert.Null(result.Error);
            Assert.Equal(epoch == 0, wire.NextInitPending);
            var music = runtime.State.Media.PhoneSession!.Music!;
            if (epoch == 0)
            {
                Assert.Equal("First", music.TrackTitle);
                Assert.Equal("cover", music.ArtworkTag);
            }
            else
            {
                Assert.Equal("Second", music.Artist);
                Assert.Null(music.TrackTitle);
                Assert.Null(music.ArtworkTag);
            }
        }
        Assert.Null(runtime.State.Media.PhoneSession);
    }

    private static byte[] Frame(byte[] payload) => new BclEncoder().Encode(BclCommand.Data, 9, BclDestinations.Etch, payload);
    private static byte[] CreateMusic() => EtchCodec.EncodeTopStruct(EtchHashes.RhmiCreate,
        [(EtchSdbm.Hash("metaData"), Struct(EtchSdbm.BmwRemoting("RHMIMetaData"),
            (EtchSdbm.Hash("id"), EtchCodec.EncodeString(MusicRhmiSpine.MusicAppId))))]);
    private static byte[] Set(int handle, int model, byte[] value) => EtchCodec.EncodeTopStruct(EtchHashes.RhmiSetData,
        [(EtchHashes.Handle, EtchCodec.EncodeIntValue(handle)), (EtchHashes.ModelId, EtchCodec.EncodeIntValue(model)),
         (EtchHashes.Value, value), (EtchHashes.MessageId, EtchCodec.EncodeIntValue(1, true))]);
    private static byte[] RegisterApp(string name, string appId) => EtchCodec.EncodeTopStruct(EtchHashes.AmRegisterApp,
        [(EtchSdbm.Hash("appId"), EtchCodec.EncodeString(appId)), (EtchSdbm.Hash("values"), Struct(EtchHashes.EtchMap,
            (EtchHashes.KeysAndValues, ArrayValue(1, [[1], EtchCodec.EncodeString(name), [3], EtchCodec.EncodeString("Multimedia")]))))]);
    private static byte[] Table(params string[] labels) => Struct(EtchSdbm.BmwRemoting("RHMIDataTable"),
        (EtchHashes.Data, ArrayValue(2, labels.Select(s => ArrayValue(1,
            [EtchCodec.EncodeBool(false), EtchCodec.EncodeBytes([1, 2, 3]), EtchCodec.EncodeString(s)])))),
        (EtchSdbm.Hash("numRows"), EtchCodec.EncodeIntValue(labels.Length)));
    private static byte[] ArrayValue(byte dimensions, IEnumerable<byte[]> values)
    {
        var items = values.ToArray();
        return [EtchCodec.TcArray, EtchCodec.TcAny, dimensions, .. EtchCodec.EncodeIntValue(items.Length),
            .. items.SelectMany(x => x), EtchCodec.TcNone];
    }
    private static byte[] Struct(uint type, params (uint, byte[])[] fields) =>
        [EtchCodec.TcCustom, .. EtchCodec.EncodeTopStruct(type, fields)[9..]];

    private sealed class ChunkedInput(byte[] bytes) : ITransportConnection
    {
        private int _offset;
        public string ConnectionId => "synthetic";
        public TransportEndpoint Local => new(TransportKind.InMemory, "test");
        public TransportEndpoint? Remote => null;
        public bool IsConnected => _offset < bytes.Length;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken token = default) => ValueTask.CompletedTask;
        public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken token = default)
        {
            var n = Math.Min(3, Math.Min(bytes.Length - _offset, buffer.Length));
            bytes.AsMemory(_offset, n).CopyTo(buffer);
            _offset += n;
            return ValueTask.FromResult(n);
        }
    }
}
