using System.IO.Compression;
using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class HciNativeB3EvidenceTests
{
    [B3Theory]
    [InlineData("phone87_hci1", 198, 93, "13")]
    [InlineData("hu131_hci2", 199, 251, "22")]
    public async Task Original_records_distinguish_track_notifications_from_actual_title_text(
        string side, int trackNotification, int disconnect, string reason)
    {
        string path = HciAnalysisTestPaths.ScratchFile();
        try
        {
            const string dir = "esp32.bt-analyzer-main/docs/evidence/FIELD_B3_GATEB_20261121T112446Z/btmon/";
            using (var zip = ZipFile.OpenRead(HciAnalysisTestPaths.Archive!))
                zip.GetEntry(dir + side + ".btsnoop")!.ExtractToFile(path);
            List<CaptureEvent> relevant = [];
            await HciAnalyzer.AnalyzeAsync(path, e =>
            {
                if (e.Name is "avrcp_element_attribute" or "avrcp_notification" or "hci_disconnection_complete")
                    relevant.Add(e);
            }, default);
            Assert.Contains(relevant, e => e.Reference == $"packet:{trackNotification}" &&
                e.Name == "avrcp_notification" && e.Detail.EndsWith("eventId=0x02 phase=interim"));
            Assert.Contains(relevant, e => e.Reference == $"packet:{disconnect}" &&
                e.Name == "hci_disconnection_complete" && e.Detail.EndsWith("reason=0x" + reason));
            var texts = relevant.Where(e => e.Name == "avrcp_element_attribute").ToArray();
            if (side == "phone87_hci1")
            {
                foreach (var (number, role) in new[] { (235, "title"), (246, "artist"), (253, "album") })
                    Assert.Contains(texts, e => e.Reference == $"packet:{number}" &&
                        e.Detail.EndsWith($"attribute={role} charset=106 value=\"\""));
                Assert.All(texts, e => Assert.EndsWith("value=\"\"", e.Detail));
            }
            else Assert.Empty(texts);
        }
        finally { File.Delete(path); }
    }

    private sealed class B3TheoryAttribute : TheoryAttribute
    {
        public B3TheoryAttribute()
        {
            if (HciAnalysisTestPaths.Archive == null) Skip = "Original B3 evidence archive not available.";
        }
    }
}
