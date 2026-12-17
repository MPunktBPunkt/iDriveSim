using System.Text.Json;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting;

namespace iDriveSim.Parity.Tests;

public class CoverageTests
{
    [Fact]
    public void Write_field_coverage()
    {
        var claims = EvidenceLedger.Active.Values;
        List<Finding> comparisons = [];
        var callbacks = new Dictionary<string, Step>();
        int totalCallbacks = 0;
        foreach (var session in new[] { "075256", "080626", "080345" })
        {
            var (expected, actual) = GoldenTraceTests.Run(session, session == "080345" ? "report" : "trace");
            comparisons.AddRange(TraceComparator.Compare(expected, actual, session));
            totalCallbacks += expected.Count(s => s.Method == "cds_onPropertyChangedEvent");
            foreach (var pair in TraceComparator.LastCallbacks(expected)) callbacks[pair.Key] = pair.Value;
        }

        var properties = ProbeCatalog(callbacks);
        var protocols = claims.Select(c => new
        {
            c.ClaimId, c.Area, c.EvidenceClass, Evidence = c.Level, Implementation = c.ImplementationStatus,
            c.Scope, c.RegressionTests,
            // A linked unit test is not a trace comparison.
            Comparison = Summarize(c, comparisons.Concat(properties).Where(f => f.ClaimId == c.ClaimId).ToList())
        }).ToList();
        var report = new
        {
            profile = "f20-field", origin = "LAB_MEASURED", protocols, properties, comparisons,
            propertyCounts = properties.GroupBy(p => p.Evidence).ToDictionary(g => g.Key, g => g.Count()),
            comparisonCounts = properties.GroupBy(p => p.Comparison).ToDictionary(g => g.Key, g => g.Count())
        };
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "f20-coverage.json"),
            JsonSerializer.Serialize(report, EvidenceLedger.Json));

        Assert.Equal(264, properties.Count);
        var measured = EvidenceLedger.Active["F20-CDS-001"].ObservedValue;
        Assert.Equal(measured.GetProperty("callbacks").GetInt32(), totalCallbacks);
        Assert.Equal(measured.GetProperty("properties").GetInt32(), callbacks.Count);
        foreach (var kind in new[] { "ERROR", "VALUE", "EMPTY", "SENTINEL" })
            Assert.Equal(measured.GetProperty(kind).GetInt32(),
                callbacks.Values.Count(s => s.Outcome?.StartsWith(kind, StringComparison.Ordinal) == true));
        Assert.Equal(180, properties.Count(p => p.Evidence == Evidence.MEASURED));
        Assert.Equal(75, properties.Count(p => p.Comparison == Comparison.PARTIAL));
        Assert.Equal(105, properties.Count(p => p.Comparison == Comparison.MATCH));
        Assert.Equal(31, properties.Count(p => p.Observed?.EndsWith("/ERROR401") == true));
        Assert.Equal(4, properties.Count(p => p.Observed?.EndsWith("/ERROR400") == true));
        Assert.Equal(2, properties.Count(p => p.Observed?.EndsWith("/EMPTY") == true));
        Assert.Equal(25, properties.Count(p => p.Evidence == Evidence.MEASURED && p.Observed?.EndsWith("/SENTINEL") == true));
        Assert.Equal(117, properties.Count(p => p.Observed?.EndsWith("/VALUE") == true));
        Assert.Equal(84, properties.Count(p => p.Evidence == Evidence.UNKNOWN &&
            p.Comparison == Comparison.NOT_COMPARABLE));
        Assert.All(properties, p => Assert.Equal(Implementation.IMPLEMENTED, p.Implementation));
        Assert.DoesNotContain(comparisons.Concat(properties), f => f.Failed);
    }

    private static Comparison Summarize(Claim claim, List<Finding> results)
    {
        if (claim.Level == Evidence.UNKNOWN) return Comparison.UNKNOWN;
        if (claim.ImplementationStatus == Implementation.NOT_IMPLEMENTED) return Comparison.NOT_IMPLEMENTED;
        if (results.Count == 0) return Comparison.NOT_COMPARABLE;
        if (results.Any(f => f.Failed)) return Comparison.MISMATCH;
        return results.All(f => f.Comparison == Comparison.MATCH) ? Comparison.MATCH : Comparison.PARTIAL;
    }

    private static List<Finding> ProbeCatalog(Dictionary<string, Step> callbacks)
    {
        using var catalog = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(EvidenceLedger.Folder, "cds_field.json")));
        var props = catalog.RootElement.GetProperty("properties").EnumerateObject().ToArray();
        Assert.Empty(callbacks.Keys.Except(props.Select(p => p.Name)));
        var stub = StubFactory.Create(HuProfile.Field with { CertPolicy = F20SasCertPolicyOptions.Policy.Off });
        var driver = new PhoneRequestDriver(stub);
        // Omit ident to exercise the simulator lookup rather than echo the expected ident.
        driver.Run([new("sas_certificate", "PHONE_TO_HU"), new("sas_login", "PHONE_TO_HU"),
            new("cds_create", "PHONE_TO_HU")]);
        var actual = TraceComparator.LastCallbacks(driver.Run(props.Select(p =>
            new Step("cds_getPropertyAsync", "PHONE_TO_HU", Handle: 6, Property: p.Name))));
        List<Finding> results = [];
        foreach (var p in props)
        {
            bool measured = callbacks.TryGetValue(p.Name, out var expected);
            bool implemented = actual.TryGetValue(p.Name, out var observed);
            var modeling = p.Value.GetProperty("modeling").GetString()!;
            Assert.Equal(measured, p.Value.GetProperty("valueClass").GetString() != "OPEN");
            results.Add(TraceComparator.Assess(measured ? "F20-CDS-001" : "F20-CDS-002",
                modeling, p.Name, TraceComparator.Shape(expected), TraceComparator.Shape(observed),
                comparable: measured, partial: modeling.StartsWith("SYNTHETIC_"),
                implementation: implemented ? Implementation.IMPLEMENTED : Implementation.NOT_IMPLEMENTED));
        }
        return results;
    }

    [Fact]
    public void No_evidence_and_missing_implementation_are_distinct()
    {
        var open = TraceComparator.Assess("F20-CDS-002", "sample", "open", null, "synthetic");
        Assert.Equal(Comparison.UNKNOWN, open.Comparison);
        Assert.Equal(Implementation.IMPLEMENTED, open.Implementation);
        var missing = TraceComparator.Assess("F20-EVENT-001", "sample", "event", "callback", null);
        Assert.Equal(Comparison.NOT_IMPLEMENTED, missing.Comparison);
        Assert.Equal(Evidence.MEASURED, missing.Evidence);
        Assert.Equal(Evidence.INFERRED, EvidenceLedger.Active["F20-RHMI-003"].Level);
        Assert.Equal(Comparison.NOT_COMPARABLE,
            TraceComparator.Assess("F20-SAS-001", "lab", "auth", "x", "x", comparable: false).Comparison);
    }
}
