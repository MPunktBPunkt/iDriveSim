using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting.Capture;
using Xunit.Abstractions;

namespace iDriveSim.IntegrationTests;

public sealed class BridgeDecoderB3Tests(ITestOutputHelper output)
{
    private const string Root = "esp32.bt-analyzer-main/docs/evidence/FIELD_B3_GATEB_20261121T112446Z/";
    private sealed class B3FactAttribute : FactAttribute
    {
        public B3FactAttribute() { if (Archive() == null) Skip = "External, read-only B3 archive unavailable. Set IDRIVESIM_B3_ZIP."; }
    }

    private static string? Archive()
    {
        if (Environment.GetEnvironmentVariable("IDRIVESIM_B3_ZIP") is { Length: > 0 } path) return path;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string zip = Path.Combine(dir.FullName, "esp32.bt-analyzer-main.zip");
            if (File.Exists(zip)) return zip;
        }
        return null;
    }

    [B3Fact]
    public void Replays_actual_duplex_bytes_and_scopes_all_login_results_and_music_to_their_relay()
    {
        var counts = new Dictionary<string, int>();
        var accepted = new Dictionary<string, int>();
        var am = new HashSet<string>();
        bool caps = false, music = false, source = false, title = false, list = false, play = false,
            action = false, ack = false, watchdog = false, cds = false;
        void Observe(CaptureEvent e)
        {
            Assert.StartsWith("raw/", e.Reference);
            counts[e.Name] = counts.GetValueOrDefault(e.Name) + 1;
            bool Has(string text) => e.Detail.Contains(text, StringComparison.Ordinal);
            if (e.Name == "lost")
                output.WriteLine($"{e.Layer}/lost {e.Reference} {e.Detail.Split(' ').FirstOrDefault(t => t.StartsWith("reason="))}");
            if (e.Name == "_result_sas_login" && Has("verdict=accepted"))
                accepted[e.Connection!] = accepted.GetValueOrDefault(e.Connection!) + 1;
            caps |= e.Name == "_result_rhmi_getCapabilities" && Has("entries=176") && Has("bytes=5306");
            music |= e.Name == "_result_rhmi_create" && Has("handle=23") && Has("me.hufman.androidautoidrive.music");
            if (e.Name == "am_registerApp" && Has("category=") && Has("package="))
                foreach (string a in new[] { "Google", "Amazon Alexa", "Bluetooth", "YouTube", "Screen Mirroring" })
                    if (Has($"name=\"{a}\"")) am.Add(a);
            source |= e.Name == "rhmi_setData" && Has("role=source") && Has("Spotify");
            title |= e.Name == "rhmi_setData" && Has("role=title") && Has("can u see me in the dark?");
            list |= e.Name == "list_changed" && Has("model=458");
            action |= e.Direction == "hu-to-phone" && e.Name == "rhmi_onActionEvent" && Has("actionId=248");
            ack |= e.Direction == "phone-to-hu" && e.Name == "rhmi_ackActionEvent" && Has("actionId=248") && Has("success=True");
            play |= e.Layer == "av" && e.Name == "av_playerStateChanged" && Has("playerState=PLAY");
            cds |= e.Layer == "cds" && e.Name == "cds_onPropertyChangedEvent";
            watchdog |= e.Name == "watchdog";
        }
        Assert.Equal((417174L, 110651L, 22, 1249), ReplayRaw(Observe));
        // Log aggregate metadata only, never raw packets, SAS fields or complete diagnostic details.
        foreach (var (name, count) in counts.OrderBy(k => k.Key)) output.WriteLine($"{name}: {count}");
        output.WriteLine($"login2={accepted.GetValueOrDefault("relay-2")} login4={accepted.GetValueOrDefault("relay-4")} caps={caps} apps={am.Count} music={music} source={source} title={title} list={list} play={play} action={action} ack={ack} watchdog={watchdog} cds={cds}");
        Assert.Equal(10, accepted.GetValueOrDefault("relay-2"));
        Assert.Equal(8, accepted.GetValueOrDefault("relay-4"));
        Assert.Equal(18, accepted.Values.Sum());
        Assert.Equal(19, counts["sas_certificate"]); Assert.Equal(19, counts["_result_sas_certificate"]);
        Assert.Equal(7, counts["_result_rhmi_getCapabilities"]); Assert.Equal(183, counts["rhmi_setData"]);
        Assert.Equal(4, counts["rhmi_onActionEvent"]); Assert.Equal(4, counts["rhmi_ackActionEvent"]);
        Assert.True(caps); Assert.Equal(5, am.Count); Assert.True(music); Assert.True(source); Assert.True(title);
        Assert.True(list); Assert.True(action); Assert.True(ack); Assert.True(play); Assert.True(watchdog); Assert.True(cds);
    }

    private static IReadOnlyList<RhmiSemanticEvent> CuratedTrace() =>
        RhmiSemanticTrace.LoadJsonl(Path.Combine(AppContext.BaseDirectory, "fixtures", "b3-music-trace.jsonl"));

    [B3Fact]
    public void Curated_rows_have_individual_wire_witnesses_for_their_decodable_fields()
    {
        var wire = new List<(string Layer, string Name, string Direction, HashSet<string> Fields)>();
        ReplayRaw(e =>
        {
            if (e.Layer is not ("sas" or "rhmi" or "am" or "av")) return;
            var fields = DetailTokens(e.Detail);
            if (fields.Contains("fields=undecoded")) return;
            // The row says capabilities were observed, but specifies no entry count.
            if (e.Name == "_result_rhmi_getCapabilities" &&
                !fields.Any(t => t.StartsWith("entries=", StringComparison.Ordinal) && int.TryParse(t[8..], out _))) return;
            wire.Add((e.Layer, e.Name, e.Direction, fields));
        });
        var trace = CuratedTrace();
        var music = Assert.Single(trace, e => e.Event == "rhmi_create");
        const string phone = "phone-to-hu", hu = "hu-to-phone";
        var missing = new List<string>();
        foreach (var row in trace)
        {
            string handle = $"handle={row.Handle}";
            // Match complete key/value tokens on a single decoded message. Curated
            // times, order, counts and claim grades are not wire fields.
            void Expect(string name, string direction, params string[] fields)
            {
                int hit = wire.FindIndex(e => e.Layer == row.Layer && e.Name == name &&
                    e.Direction == direction && fields.All(e.Fields.Contains));
                if (hit < 0)
                    missing.Add($"{row.Layer}/{row.Event}: {name} {string.Join(" ", fields)}");
                else wire.RemoveAt(hit); // no reusing the same message for another curated row
            }
            switch (row.Event)
            {
                case "sas_login_accepted": Expect("_result_sas_login", hu, "verdict=accepted"); break;
                case "rhmi_capabilities": Expect("_result_rhmi_getCapabilities", hu); break;
                case "rhmi_create": Expect("_result_rhmi_create", hu, handle, Text("app", row.AppId)); break;
                case "checkResource": Expect("rhmi_checkResource", phone, handle); break; // digest/result: semantic cache
                case "initialize": Expect("rhmi_initialize", phone, handle); break;
                case "am_registerApp":
                    // Four B3 registrations use namespaced IDs; only Screen Mirroring is
                    // literally the Android package. Compare the full ID, never a suffix.
                    string prefix = row.Name switch
                    {
                        "Google" or "Amazon Alexa" => "androidautoidrive.assistant.",
                        "Bluetooth" or "YouTube" => "androidautoidrive.",
                        _ => ""
                    };
                    Expect(row.Event, phone, Text("name", row.Name), Text("category", row.Category),
                        Text("package", prefix + row.Package));
                    break;
                case "setData":
                    string[] model = [handle, Text("app", music.AppId), $"model={row.ModelId}"];
                    // 456 has an undecoded value; 458 describes a list, not the
                    // string "NP-adjacent". Neither placeholder is a wire value.
                    Expect("rhmi_setData", phone, row.ModelId switch
                    {
                        MusicRhmiSpine.ModelCover => model,
                        MusicRhmiSpine.ModelPlaylist => [.. model, "role=list"],
                        _ => [.. model, Text("value", row.Value)]
                    });
                    break;
                case "triggerEvent": Expect("rhmi_triggerEvent", phone, handle, $"eventId={row.EventId}"); break; // names are annotations
                case "ackAction": Expect("rhmi_ackActionEvent", phone, handle, $"actionId={row.ActionId}"); break;
                case "av_create": Expect(row.Event, phone); break; // no handle in the decoded request
                case "av_requestConnection": Expect(row.Event, phone); break;
                case "av_connectionGranted": Expect(row.Event, hu, handle); break;
                case "av_playerStateChanged": Expect(row.Event, phone, $"playerState={row.Name}"); break;
                case "audio_transport": break; // UNKNOWN, never a positive wire observation
                default: Assert.Fail($"Unclassified curated event: {row.Layer}/{row.Event}"); break;
            }
        }
        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    private static string Text(string key, string? value) => $"{key}={JsonSerializer.Serialize(value)}";

    [Fact]
    public void Curated_annotations_are_checked_as_semantic_state_only()
    {
        var trace = CuratedTrace();
        Assert.NotEmpty(trace);
        var sim = new RhmiBehavioralSimulator(SimulatorMode.StateReplay);
        // Generate the model's event labels from the actual Music rows, without
        // feeding it the expected triggerEvent rows. The names are not on the wire.
        var labels = new RhmiBehavioralSimulator(SimulatorMode.BehavioralSim, seedB3: false);
        RhmiSemanticTrace.ApplyToState(trace.Where(e => e.Event is "rhmi_create" or "setData"), labels);
        foreach (var row in trace)
        {
            int checks = sim.Resources.CheckSeen, hits = sim.Resources.CheckTrue;
            if (row.Event == "av_connectionGranted")
                Assert.Equal(row.Handle, sim.AvHandle); // state from av_create, before applying the grant
            sim.ApplySemantic(row);
            switch (row.Event)
            {
                case "checkResource":
                    // Computed by the B3-seeded model cache, not a decoded reply or digest.
                    Assert.False(string.IsNullOrEmpty(row.DigestMd5));
                    Assert.Equal(checks + 1, sim.Resources.CheckSeen);
                    Assert.Equal(row.Result, sim.Resources.CheckTrue == hits + 1);
                    break;
                case "setData" when row.ModelId == MusicRhmiSpine.ModelCover:
                    Assert.Equal("present", row.Value);
                    Assert.True(sim.Music.CoverPresent);
                    break;
                case "setData" when row.ModelId == MusicRhmiSpine.ModelPlaylist:
                    Assert.Equal("NP-adjacent", row.Value);
                    Assert.Equal(row.Value, sim.Music.Playlist);
                    break;
                case "triggerEvent":
                    Assert.Contains(labels.Emitted, e => e.Event == row.Event && e.Layer == row.Layer &&
                        e.Handle == row.Handle && e.EventId == row.EventId && e.Name == row.Name);
                    break;
                case "av_create":
                    Assert.Equal(row.Handle, sim.AvHandle);
                    break;
                case "audio_transport":
                    Assert.Equal("audio", row.Layer);
                    Assert.Equal("UNKNOWN", row.Claim);
                    Assert.Equal(AudioPlaneStatus.Unknown, sim.Audio);
                    break;
            }
        }
    }

    private static HashSet<string> DetailTokens(string detail) =>
        Regex.Matches(detail, """(?:^| )(\w+=(?:"(?:\\.|[^"\\])*"|[^ ]+))(?= |$)""")
            .Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    private static (long, long, int, int) ReplayRaw(Action<CaptureEvent> observe)
    {
        using var zip = ZipFile.OpenRead(Archive()!);
        Stream Open(string name) => zip.GetEntry(Root + name)!.Open();
        using var manifest = new StreamReader(Open("b3.jsonl"));
        using var phone = Open("raw/phone_to_hu.bin");
        using var hu = Open("raw/hu_to_phone.bin");
        long p = 0, h = 0;
        int relay = 0, chunks = 0;
        BridgeDecoder? decoder = null;
        byte[] scratch = new byte[251]; // independent of captured TCP/application boundaries
        while (manifest.ReadLine() is { } line)
        {
            using var index = JsonDocument.Parse(line);
            var item = index.RootElement;
            switch (item.GetProperty("event").GetString())
            {
                case "relay_start":
                    decoder?.Finish();
                    decoder = new($"relay-{++relay}", observe);
                    break;
                case "bytes":
                    chunks++;
                    bool fromPhone = item.GetProperty("direction").GetString() == "phone->hu";
                    ref long offset = ref (fromPhone ? ref p : ref h);
                    int remaining = item.GetProperty("n").GetInt32();
                    while (remaining > 0)
                    {
                        int size = Math.Min(remaining, scratch.Length);
                        (fromPhone ? phone : hu).ReadExactly(scratch.AsSpan(0, size));
                        decoder!.Feed(fromPhone ? "phone-to-hu" : "hu-to-phone", scratch.AsSpan(0, size),
                            offset, DateTimeOffset.UnixEpoch, fromPhone ? "raw/phone_to_hu.bin" : "raw/hu_to_phone.bin");
                        remaining -= size; offset += size;
                    }
                    break;
            }
        }
        decoder?.Finish();
        Assert.Equal(-1, phone.ReadByte()); Assert.Equal(-1, hu.ReadByte());
        return (p, h, relay, chunks);
    }
}
