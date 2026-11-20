using FluentAssertions;
using iDriveSim.Core.Logging;
using iDriveSim.Hosting.Tracing;

namespace iDriveSim.IntegrationTests;

public class SessionEventLogTests
{
    [Fact]
    public void Writes_separate_category_files_with_iso_timestamps()
    {
        var root = Path.Combine(Path.GetTempPath(), "idrivesim-eventlog-tests", Guid.NewGuid().ToString("N"));
        using (var log = new SessionEventLog(root, runId: "TEST_RUN"))
        {
            log.Directory.Should().EndWith("TEST_RUN");
            log.WriteMeta(new { SasVerifyMode = "Observe" });
            log.Emit("sas", "sas_challenge_tx", new Dictionary<string, object?>
            {
                ["chal"] = "aabb",
                ["auth"] = "ChallengeSent",
            });
            log.Write(new TraceEvent(
                DateTimeOffset.Parse("2026-11-20T14:00:00.1234567Z"),
                "bcl",
                TraceDirection.In,
                "rx 12 bytes",
                SessionId: "sess1",
                HexPreview: "DEAD"));
            log.Emit("session", "session_end", new Dictionary<string, object?> { ["ok"] = true });
        }

        var dir = Path.Combine(root, "TEST_RUN");
        File.Exists(Path.Combine(dir, "meta.json")).Should().BeTrue();
        File.Exists(Path.Combine(dir, "sas.jsonl")).Should().BeTrue();
        File.Exists(Path.Combine(dir, "bcl.jsonl")).Should().BeTrue();
        File.Exists(Path.Combine(dir, "session.jsonl")).Should().BeTrue();

        var sas = File.ReadAllLines(Path.Combine(dir, "sas.jsonl")).Single();
        sas.Should().Contain("\"event\":\"sas_challenge_tx\"");
        sas.Should().Contain("\"ts\":");
        sas.Should().Contain("\"chal\":\"aabb\"");

        var bcl = File.ReadAllLines(Path.Combine(dir, "bcl.jsonl")).Single();
        bcl.Should().Contain("2026-11-20T14:00:00.1234567");
        bcl.Should().Contain("\"event\":\"bcl_rx\"");
    }
}
