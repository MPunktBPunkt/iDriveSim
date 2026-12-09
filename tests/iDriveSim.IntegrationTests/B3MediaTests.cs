using System.Globalization;
using System.IO.Compression;
using iDriveSim.Hosting.Capture;
using Xunit.Abstractions;

namespace iDriveSim.IntegrationTests;

public sealed class B3MediaTests(ITestOutputHelper output)
{
    private const string Prefix = "esp32.bt-analyzer-main/docs/evidence/FIELD_B3_GATEB_20261121T112446Z/btmon/";

    // Independent time/count oracles from Facts/iDriveNewFacts.md; never inputs to the decoder.
    [WorkspaceArchiveTheory]
    [InlineData("phone87_hci1", "11:35:54.762177", "11:36:05.703750", 41)]
    [InlineData("hu131_hci2", "11:35:54.556659", "11:36:06.247897", 292)]
    public async Task Validates_selected_relay_leg_from_original_btsnoop(string side, string playTime, string firstTime, int expectedRtp)
    {
        string capture = HciAnalysisTestPaths.ScratchFile();
        try
        {
            using (var zip = ZipFile.OpenRead(HciAnalysisTestPaths.Archive!))
                zip.GetEntry(Prefix + side + ".btsnoop")!.ExtractToFile(capture);
            var events = new List<CaptureEvent>();
            string status = await HciAnalyzer.AnalyzeAsync(capture, events.Add, CancellationToken.None);
            var play = Utc(playTime);
            var window = events.Where(e => e.Utc > play && e.Utc <= play.AddSeconds(20)).ToArray();
            var rtp = window.Where(x => x.Name == "rtp_packet").ToArray();
            var sbc = window.Where(x => x.Name == "sbc_frame").ToArray();
            output.WriteLine($"{side}: {status}; 20s RTP={rtp.Length} SBC={sbc.Length}");
            output.WriteLine(string.Join(", ", events.Select(e => e.Name).Distinct().Order()));
            Assert.StartsWith("native-btsnoop/1 link=2001", status);
            Assert.Contains("capture-gaps=0", status);
            Assert.All(events, e => Assert.Contains(e.Direction, new[] { "internal", "unknown" }));
            Assert.All(rtp, e => Assert.StartsWith("packet:", e.Reference));
            Assert.Equal(expectedRtp, rtp.Select(e => e.Reference).Distinct().Count());
            Assert.Equal(expectedRtp, rtp.Length);
            Assert.Equal(Utc(firstTime), rtp.Min(e => e.Utc));
            Assert.DoesNotContain(rtp, e => e.Utc <= play.AddSeconds(10));
            Assert.Contains(events, e => e.Name == "avdtp_start" && e.Detail.Contains("message=accept"));
            Assert.Contains(events, e => e.Name == "a2dp_media_channel");
            Assert.Contains(events, e => e.Name == "sdp_pdu");
            Assert.Contains(events, e => e.Name == "rfcomm_frame");
            if (side == "phone87_hci1")
            {
                Assert.Contains(events, e => e.Name == "avrcp_media_key");
                Assert.Equal(262, sbc.Length);
                Assert.Equal(100, sbc.Count(e => e.Detail.Contains("bitpool=53 ")));
                Assert.All(sbc, e => Assert.Contains("hz=48000 mode=joint-stereo blocks=16 subbands=8", e.Detail));
                Assert.All(rtp, r => Assert.InRange(sbc.Count(e => e.Reference == r.Reference), 5, 11));
            }
            else
            {
                Assert.Empty(sbc);
                Assert.All(rtp, e => Assert.Contains("codec=unknown", e.Detail));
            }
        }
        finally { File.Delete(capture); }
    }

    private static DateTimeOffset Utc(string time) =>
        DateTimeOffset.Parse("2026-11-21T" + time + "Z", CultureInfo.InvariantCulture);

    private sealed class WorkspaceArchiveTheoryAttribute : TheoryAttribute
    {
        public WorkspaceArchiveTheoryAttribute()
        {
            if (HciAnalysisTestPaths.Archive is null) Skip = "Original B3 evidence archive not in this workspace.";
        }
    }
}

internal static class HciAnalysisTestPaths
{
    internal static string ScratchFile()
    {
        // Build output is inside the workspace for this project; never fall back to OS TEMP.
        string directory = Path.Combine(Root.FullName, "tests", "iDriveSim.IntegrationTests", "obj");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "HciAnalysis-" + Guid.NewGuid().ToString("N") + ".btsnoop");
    }

    private static DirectoryInfo Root
    {
        get
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "iDriveSim.sln"))) return dir;
            throw new InvalidOperationException("Run capture tests inside the iDriveSim workspace.");
        }
    }

    internal static string? Archive =>
        new[] { Root, Root.Parent, Root.Parent?.Parent }.Where(d => d != null)
            .Select(d => Path.Combine(d!.FullName, "esp32.bt-analyzer-main.zip")).FirstOrDefault(File.Exists);
}
