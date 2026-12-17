using System.Text.Json;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;

namespace iDriveSim.Parity.Tests;

public class GoldenTraceTests
{
    [Theory]
    [InlineData("075256", "trace", 4)]
    [InlineData("080626", "trace", 179)]
    [InlineData("080345", "report", 0)]
    public void Field_contract(string session, string kind, int propertyCount)
    {
        var (trace, actual) = Run(session, kind);
        Assert.Equal(propertyCount, TraceComparator.LastCallbacks(trace).Count);
        var diff = TraceComparator.Compare(trace, actual, session).Where(f => f.Failed).ToList();
        Assert.True(diff.Count == 0, string.Join(Environment.NewLine, diff));
    }

    internal static (Step[] Expected, List<Step> Actual) Run(string session, string kind)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "golden", $"f20-tunnel-{session}.jsonl");
        var lines = File.ReadAllLines(path);
        using var meta = JsonDocument.Parse(lines[0]);
        var header = meta.RootElement;
        Assert.Equal(kind, header.GetProperty("kind").GetString());
        Assert.Equal("f20-field", header.GetProperty("origin").GetString());
        var evidence = header.GetProperty("evidence").GetString();
        Assert.Equal("CAR_MEASURED", evidence);
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var trace = lines.Skip(1).Select(l => JsonSerializer.Deserialize<Step>(l, options)!).ToArray();
        Assert.Contains(trace, s => s.Outcome == "setResource failed.");
        var stub = StubFactory.Create(HuProfile.Field with { CertPolicy = F20SasCertPolicyOptions.Policy.Off });
        var driver = new PhoneRequestDriver(stub);
        if (kind == "report")
            driver.Run([new("sas_certificate", "PHONE_TO_HU"), new("sas_login", "PHONE_TO_HU")]);
        return (trace, driver.Run(trace));
    }

    [Fact]
    public void Comparator_detects_false_success_and_missing_callback()
    {
        Step[] expected = [
            new("_result_rhmi_setResource", Outcome: "setResource failed."),
            new("cds_onPropertyChangedEvent", Property: "sample", Ident: "1", Outcome: "ERROR401")];
        var diff = TraceComparator.Compare(expected, [new("_result_rhmi_setResource")], "lab").ToList();
        Assert.Equal(2, diff.Count);
        Assert.All(diff, row => Assert.Equal(Comparison.MISMATCH, row.Comparison));
    }
}
