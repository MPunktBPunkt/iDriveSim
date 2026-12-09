using System.Text.Json;
using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class CaptureJournalTests : IDisposable
{
    private readonly string dir = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, $"journal-{Guid.NewGuid():N}")).FullName;
    private static readonly DateTimeOffset T = DateTimeOffset.Parse("2026-03-01T10:00:00+02:00");
    private static readonly CaptureStatus Final = new("run", "complete", "stopped", "stopped", null, 0, null);
    private static CaptureEvent E(int seconds = 0) => new(T.AddSeconds(seconds), "internal", "ui", "input", "Auswahl");
    private string Artifact(string name) => Path.Combine(dir, name);

    [Fact]
    public void Sorts_late_packets_and_keeps_stable_ties_and_original_clock_domains()
    {
        using var j = new CaptureJournal(dir, "run", 200_000);
        j.Add(E(10));
        j.Add(new(T, "internal", "hci", "recording", "hci2; Host−lokal beim Start +3.070 ms ±4.500 ms (Handschlag)."));
        j.Add(new(T, "unknown", "HCI", "hci_event", "event=0x01", null, "packet:1", "native-btsnoop/1"));
        string report = j.Complete(Final, "native-btsnoop/1");
        var rows = File.ReadLines(Artifact("events.jsonl")).Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray();
        Assert.Equal(new[] { 2, 3, 1 }, rows.Select(r => r.GetProperty("sequence").GetInt32()));
        Assert.All(rows, r =>
        {
            Assert.Equal(1, r.GetProperty("schemaVersion").GetInt32());
            Assert.Equal("run", r.GetProperty("runId").GetString());
            Assert.Equal(TimeSpan.Zero, r.GetProperty("utc").GetDateTimeOffset().Offset);
        });
        Assert.Equal("dotnet-utc", rows[0].GetProperty("clockBasis").GetString());
        Assert.Equal("hci-host-utc", rows[1].GetProperty("clockBasis").GetString());
        Assert.Contains("±4.500 ms", report);
        Assert.Contains("packet:1", report);
        Assert.Equal(report, File.ReadAllText(Artifact("diagnose.md")));
        Assert.Equal(report, j.Complete(Final, ""));
        Assert.Throws<InvalidOperationException>(() => j.Add(E()));
        Assert.Null(j.Issue);
    }

    [Fact]
    public void Exact_byte_budget_includes_utf8_escaping_and_terminating_linefeed()
    {
        string sub = Directory.CreateDirectory(Artifact("size")).FullName;
        var e = E() with { Detail = "⚙\n\"ä\"\\\u0002" };
        using (var probe = new CaptureJournal(sub, "run", 20_000))
        {
            probe.Add(e);
            probe.Complete(Final, "");
        }
        byte[] expected = File.ReadAllBytes(Path.Combine(sub, "events.jsonl"));
        using var j = new CaptureJournal(dir, "run", expected.Length);
        j.Add(e);
        Assert.Throws<IOException>(() => j.Add(e));
        string report = j.Complete(Final, "");
        Assert.Equal(expected, File.ReadAllBytes(Artifact("events.jsonl")));
        Assert.Contains("1 angenommen, 1 in events.jsonl", report);
        Assert.Contains("Journal-Ablehnungen: 1", report);
        Assert.Contains("Teilbericht", report);
        Assert.NotNull(j.Issue);
    }

    [Theory]
    [InlineData("events.jsonl")]
    [InlineData("diagnose.md")]
    public void Output_failure_yields_a_partial_report_without_touching_existing_artifacts(string existing)
    {
        File.WriteAllText(Artifact(existing), "preserve");
        File.WriteAllText(Artifact("manifest.json"), "owned by caller");
        using var j = new CaptureJournal(dir, "run", 4096);
        j.Add(E());
        var report = j.Complete(Final, "");
        Assert.Contains("Teilbericht", report);
        Assert.Contains("Auswahl", report);
        Assert.Contains(existing, j.Issue);
        Assert.Equal("preserve", File.ReadAllText(Artifact(existing)));
        Assert.Equal("owned by caller", File.ReadAllText(Artifact("manifest.json")));
        if (existing == "events.jsonl")
        {
            string recovery = Assert.Single(Directory.GetFiles(dir, "*.spool"));
            Assert.Contains(Path.GetFileName(recovery), report);
            Assert.Single(File.ReadLines(recovery));
        }
        else Assert.Empty(Directory.GetFiles(dir, "*.spool"));
    }

    [Fact]
    public void Audio_watchdog_and_input_report_uses_actual_wire_evidence()
    {
        using var j = new CaptureJournal(dir, "run", 65_536);
        const string wire = "raw/a.bin@1+8";
        j.Add(E() with { Connection = "a", Reference = wire });
        j.Add(E() with { Detail = "gleichzeitig, andere Verbindung", Connection = "b", Reference = wire });
        j.Add(new(T, "hu-to-phone", "rhmi", "rhmi_onActionEvent", "actionId=1", "a", wire, "bridge-wire/1"));
        foreach (int i in new[] { 2, 0, 1 })
            j.Add(new(T.AddSeconds(i), "phone-to-hu", "bcl", "watchdog", "epoch=1 knownPattern=True", "a", $"raw/a.bin@{20 + i * 12}+12"));
        j.Add(new(T, "unknown", "RTP", "rtp_packet", "seq=4", "hci0/1", "packet:1", "native-btsnoop/1"));
        for (int i = 1; i <= 2; i++)
            j.Add(new(T, "unknown", "A2DP", "sbc_frame", $"index={i} bytes=64 hz=48000 blocks=16 subbands=8", "hci0/1", "packet:1", "native-btsnoop/1"));
        j.Add(new(T.AddSeconds(3), "internal", "etch", "lost", "reason=gap", "a", "raw/a.bin@80+1"));
        j.Add(new(T.AddSeconds(-1), "internal", "Capture", "capture_gap", "drops=1", null, "packet:2", "native-btsnoop/1"));
        var report = j.Complete(Final, "native-btsnoop/1");
        Assert.Contains("3 beobachtete Frames, davon 3", report);
        Assert.Contains("1000.0 ms", report);
        Assert.Contains("1 RTP-Pakete", report);
        Assert.Contains("2 bestätigte SBC-Frames, 128 Bytes", report);
        Assert.Contains("0.005 s aus 2 Frames", report);
        Assert.Contains("gemeinsamer Beleg:", report);
        Assert.Contains("kein gemeinsam belegter Wire-Verweis", report);
        Assert.Contains("packet:2", Assert.Single(report.Split('\n'), line => line.StartsWith("Erste Auffälligkeit nach")));
    }

    [Fact]
    public void Source_missing_is_not_confused_with_undecoded_protocols_or_absence_of_traffic()
    {
        using var j = new CaptureJournal(dir, "run", 0);
        Assert.Throws<IOException>(() => j.Add(E()));
        var report = j.Complete(Final with { Bridge = "unavailable" }, "failed");
        Assert.Contains("nicht dekodiert (kein bestätigter HCI-Decoder)", report);
        Assert.Contains("Bridge-Quelle fehlt", report);
        Assert.Contains("UI-Eingabe nicht beobachtet", report);
        Assert.Contains("Offset und ±Unsicherheit nicht belegt", report);
        Assert.Empty(File.ReadAllBytes(Artifact("events.jsonl")));
    }

    [Fact]
    public void Auth_details_never_reach_recent_or_outputs()
    {
        using var j = new CaptureJournal(dir, "run", 4096);
        j.Add(new(T, "phone-to-hu", "sas", "sas_login", "epoch=1 bytes=64 challenge=SECRET signature=SECRET status=request-observed"));
        Assert.DoesNotContain("SECRET", Assert.Single(j.Recent()).Detail);
        Assert.DoesNotContain("SECRET", j.Complete(Final, ""));
        Assert.DoesNotContain("SECRET", File.ReadAllText(Artifact("events.jsonl")));
        Assert.Contains("status=request-observed", File.ReadAllText(Artifact("events.jsonl")));
    }

    [Fact]
    public async Task Recent_is_bounded_and_late_offline_decoding_does_not_evict_newer_events()
    {
        using var j = new CaptureJournal(dir, "run", 3_000_000);
        var writes = Task.Run(() =>
        {
            for (int i = 0; i < 2000; i++) j.Add(E(i));
            for (int i = 0; i < 300; i++) j.Add(E(-i));
        });
        while (!writes.IsCompleted)
        {
            var snapshot = j.Recent();
            Assert.Equal(snapshot.OrderBy(e => e.Utc), snapshot);
            await Task.Yield();
        }
        await writes;
        Assert.Equal(200, j.Recent().Count);
        Assert.Equal(T.AddSeconds(1999), j.Recent()[^1].Utc);
        j.Complete(Final, "");
        Assert.Equal(2300, File.ReadLines(Artifact("events.jsonl")).Count());
    }

    // Only the fresh, private test fixture below bin is removed, never a capture directory supplied by a caller.
    public void Dispose() => Directory.Delete(dir, true);
}
