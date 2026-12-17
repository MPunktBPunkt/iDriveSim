namespace iDriveSim.Parity.Tests;

internal record Finding(string ClaimId, string Scope, string Subject, Evidence Evidence,
    Implementation Implementation, Comparison Comparison, string? Expected, string? Observed)
{
    public bool Failed => Comparison is Comparison.MISMATCH or Comparison.NOT_IMPLEMENTED;
}

internal static class TraceComparator
{
    public static Finding Assess(string claimId, string scope, string subject, string? expected,
        string? observed, bool comparable = true, bool partial = false, Implementation? implementation = null)
    {
        var claim = EvidenceLedger.Active[claimId];
        var status = implementation ?? claim.ImplementationStatus;
        var result = !comparable ? Comparison.NOT_COMPARABLE
            : claim.Level == Evidence.UNKNOWN || expected is null ? Comparison.UNKNOWN
            : status == Implementation.NOT_IMPLEMENTED ? Comparison.NOT_IMPLEMENTED
            : expected != observed ? Comparison.MISMATCH
            : partial ? Comparison.PARTIAL : Comparison.MATCH;
        return new(claimId, scope, subject, claim.Level, status, result, expected, observed);
    }

    // AM and RHMI are independent; preserve ordering within, never across services.
    public static IEnumerable<Finding> Compare(Step[] expected, List<Step> actual, string session)
    {
        var replies = expected.Where(s => s.Direction == "HU_TO_PHONE").ToList();
        foreach (var (service, claim) in new[] { ("sas", "F20-SAS-001"), ("am", "F20-AM-001"), ("rhmi", "F20-RHMI-001") })
        {
            string Project(IEnumerable<Step> steps) => string.Join(";", steps
                .Where(s => s.Method.StartsWith($"_result_{service}_") || s.Method == $"{service}_onAppEvent")
                .Select(s => $"{s.Method}:{s.Handle}:{s.Property}:{s.Ident}:{s.Outcome}"));
            var wanted = Project(replies);
            var observed = Project(actual);
            if (wanted.Length + observed.Length == 0) continue;
            yield return Assess(claim, session, service, wanted, observed, comparable: wanted.Length > 0,
                partial: service is "sas" or "rhmi" || service == "am" && !replies.Any(s => s.Method == "am_onAppEvent"));
        }

        // The first CDS handle varies. Report it explicitly; compare subsequent routing
        // against the allocated handle (in the driver), not another session's counter.
        if (replies.Any(s => s.Method == "_result_cds_create"))
        {
            int? First(IEnumerable<Step> steps, string service) =>
                steps.FirstOrDefault(s => s.Method == $"_result_{service}_create")?.Handle;
            foreach (var service in new[] { "am", "rhmi", "cds" })
            {
                if (First(replies, service) is not { } handle) continue;
                var allocated = First(actual, service);
                var differentStart = service == "cds" && handle != iDriveSim.Bcl.Etch.FieldSequenceStarts.ObservedProfile.Cds;
                yield return Assess("F20-HANDLE-001", session, service + " first handle", handle.ToString(),
                    allocated?.ToString(), comparable: !differentStart || !allocated.HasValue);
            }
        }

        if (session == "080345")
        {
            string? SecondCreate(IEnumerable<Step> steps) =>
                steps.Where(s => s.Method == "_result_rhmi_create").Skip(1).FirstOrDefault()?.Outcome;
            yield return Assess("F20-RHMI-004", session, "duplicate create (report)",
                SecondCreate(replies), SecondCreate(actual), partial: true);
        }

        // Outstanding calls at capture end are not negative evidence.
        foreach (var group in replies.Where(s => s.Method.StartsWith("_result_cds_")).GroupBy(s => s.Method))
        {
            int count = actual.Count(s => s.Method == group.Key && s.Outcome is null);
            var result = Assess("F20-CDS-001", session, group.Key, group.Count().ToString(), count.ToString());
            yield return count > group.Count() ? result with { Comparison = Comparison.PARTIAL } : result;
        }

        var observedProperties = LastCallbacks(actual);
        var expectedProperties = LastCallbacks(replies);
        foreach (var (name, wanted) in expectedProperties)
        {
            observedProperties.TryGetValue(name, out var observed);
            yield return Assess("F20-CDS-001", session, name, Shape(wanted), Shape(observed));
        }
        foreach (var name in observedProperties.Keys.Except(expectedProperties.Keys))
            yield return Assess("F20-CDS-002", session, name, null, Shape(observedProperties[name]), comparable: false);
    }

    public static Dictionary<string, Step> LastCallbacks(IEnumerable<Step> steps) =>
        steps.Where(s => s.Method == "cds_onPropertyChangedEvent")
            .GroupBy(s => s.Property ?? throw new InvalidDataException("CDS name missing"))
            .ToDictionary(g => g.Key, g => g.Last());

    public static string? Shape(Step? step) => step == null ? null : $"{step.Ident}/{step.Outcome}";
}
