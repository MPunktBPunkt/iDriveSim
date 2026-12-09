using System.IO.Compression;
using iDriveSim.Bcl;
using iDriveSim.Bcl.Etch;
using iDriveSim.Hosting.Capture;

namespace iDriveSim.IntegrationTests;

public sealed class CaptureSasEvidenceTests
{
    private const string Phone = "phone-to-hu", Hu = "hu-to-phone", Secret = "PRIVATE-SYNTHETIC-SENTINEL";
    private static readonly DateTimeOffset T = DateTimeOffset.UnixEpoch;
    private static readonly CaptureStatus Final = new("run", "complete", "stopped", "stopped", null, 0, null);

    // Synthetic complete BCL/Etch records; no transport, real credentials or verifier invocation.
    private static byte[] Frame(uint type, params (string Name, byte[] Value)[] fields) =>
        new BclEncoder().Encode(BclCommand.Data, 10, BclDestinations.Etch, EtchCodec.EncodeTopStruct(type,
            fields.Select(f => (EtchSdbm.Hash(f.Name), f.Value))));
    private static byte[] Request(string method) => Frame(EtchSdbm.BmwRemoting(method),
        ("_messageId", EtchCodec.EncodeIntValue(27)), ("data", EtchCodec.EncodeBytes("PRIVATE-SYNTHETIC-SENTINEL"u8)));
    private static byte[] Result(uint type, byte[] value) => Frame(type, ("_messageId", EtchCodec.EncodeIntValue(42)),
        ("_inReplyTo", EtchCodec.EncodeIntValue(27)), ("result", value));
    private static byte[] Custom(uint type) => [EtchCodec.TcCustom, .. EtchCodec.EncodeTopStruct(type,
        [(EtchSdbm.Hash("msg"), EtchCodec.EncodeString(Secret))])[9..]];

    [Theory]
    [InlineData("sas_login", "_Etch_RuntimeException")]
    [InlineData("sas_certificate", "_Etch_AuthException")]
    [InlineData("sas_crl", "_Etch_SerializeException")]
    [InlineData("sas_permission", "IllegalArgumentException")]
    [InlineData("sas_login", "SecurityException")]
    [InlineData("sas_logout", "IllegalStateException")]
    [InlineData("sas_login", "ServiceException")]
    public void Synthetic_typed_SAS_result_is_a_wire_exception_not_a_signature_verdict(string method, string type)
    {
        var records = new List<CaptureEvent>();
        var decoder = new BridgeDecoder("synthetic", records.Add);
        uint hash = type.StartsWith("_Etch_") ? EtchSdbm.Hash(type) : EtchSdbm.BmwRemoting(type);
        decoder.Feed(Phone, Request(method), 0, T, "raw/p");
        decoder.Feed(Hu, Result(EtchSdbm.BmwRemoting("_result_" + method), Custom(hash)), 0, T, "raw/h");
        decoder.Finish();

        Assert.All(records, e => Assert.DoesNotContain(Secret, e.Detail));
        Assert.Contains("status=request-observed", Assert.Single(records, e => e.Name == method).Detail);
        var reply = Assert.Single(records, e => e.Name == "_result_" + method);
        Assert.Contains("request=raw/p@", reply.Detail);
        Assert.Contains($"status=exception exception={type}", reply.Detail);
        Assert.DoesNotContain("verdict=", reply.Detail);
        Assert.Equal("bridge-wire/1", reply.Origin);
        Assert.Equal(reply, CaptureJournalDiagnosis.MetadataOnly(reply));
        Assert.Contains($"exception={type}", FirstProblem(records));
    }

    [Fact]
    public void Synthetic_unknown_struct_and_exception_name_as_plain_text_are_not_exception_evidence()
    {
        foreach (byte[] value in new[] { Custom(EtchHashes.EtchMap), EtchCodec.EncodeString("_Etch_RuntimeException") })
        {
            var records = new List<CaptureEvent>();
            var decoder = new BridgeDecoder("synthetic", records.Add);
            decoder.Feed(Phone, Request("sas_login"), 0, T, "raw/p");
            decoder.Feed(Hu, Result(EtchHashes.ResultSasLogin, value), 0, T, "raw/h");
            decoder.Finish();
            var reply = Assert.Single(records, e => e.Name == "_result_sas_login");
            Assert.Contains("status=result-observed verdict=unknown", reply.Detail);
            Assert.DoesNotContain("exception=", reply.Detail);
            Assert.DoesNotContain(Secret, reply.Detail);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("rhmi_getCapabilities")]
    [InlineData("unsupported_method")]
    public void Synthetic_generic_exception_envelope_needs_a_unique_request_to_attribute_it_to_SAS(string? competingMethod)
    {
        var records = new List<CaptureEvent>();
        var decoder = new BridgeDecoder("synthetic", records.Add);
        byte[] login = Request("sas_login");
        decoder.Feed(Phone, login, 0, T, "raw/p");
        if (competingMethod != null) decoder.Feed(Phone, Request(competingMethod), login.Length, T, "raw/p");
        byte[] error = Result(EtchSdbm.Hash("_exception"), Custom(EtchSdbm.Hash("_Etch_RuntimeException")));
        decoder.Feed(Hu, error, 0, T, "raw/h");
        decoder.Feed(Hu, Frame(EtchHashes.ResultSasLogin, ("_inReplyTo", EtchCodec.EncodeIntValue(27)),
            ("_messageId", EtchCodec.EncodeIntValue(43))), error.Length, T, "raw/h");
        decoder.Finish();
        var reply = Assert.Single(records, e => e.Name == "_exception");
        Assert.Equal(competingMethod != null ? "etch" : "sas", reply.Layer);
        Assert.Contains(competingMethod != null ? "correlation=unresolved" : "method=sas_login request=raw/p@", reply.Detail);
        Assert.Contains("status=exception exception=_Etch_RuntimeException", reply.Detail);
        Assert.DoesNotContain(Secret, reply.Detail);
        Assert.Contains("verdict=unknown", Assert.Single(records, e => e.Name == "_result_sas_login").Detail);
    }

    [Theory]
    [InlineData("invalid", true)]
    [InlineData("invalid_no_cert", true)]
    [InlineData("missing_cert_or_sig", true)]
    [InlineData("valid", false)]
    [InlineData("unknown", false)]
    public void Synthetic_local_verifier_evidence_survives_later_wire_success_without_exposing_material(string label, bool problem)
    {
        string name = "sas_verify_observed_" + label;
        var local = new CaptureEvent(T, "internal", "sas", name, $"certificate={Secret} exception={Secret} status={Secret} signature={Secret}",
            "synthetic", Origin: "hu-observe/1:synthetic");
        var wire = new CaptureEvent(T.AddSeconds(1), Hu, "sas", "_result_sas_login", "status=result-observed verdict=accepted",
            "synthetic", "raw/h@10+44", "bridge-wire/1");
        var diagnosis = new CaptureJournalDiagnosis();
        Assert.Empty(CaptureJournalDiagnosis.MetadataOnly(local).Detail);
        diagnosis.Observe(wire, 1);
        diagnosis.Observe(CaptureJournalDiagnosis.MetadataOnly(local), 2);
        string report = diagnosis.Render("run", Final, "", null, 0, 2, 2);
        Assert.Contains(name, Assert.Single(report.Split('\n'), line => line.StartsWith("Lokale SAS-Signaturprüfung")));
        Assert.Equal(problem, Assert.Single(report.Split('\n'), line => line.StartsWith("Erste Auffälligkeit")).Contains(name));
        Assert.DoesNotContain(Secret, report);
    }

    private static string FirstProblem(IEnumerable<CaptureEvent> events)
    {
        var diagnosis = new CaptureJournalDiagnosis();
        int sequence = 0;
        foreach (var e in events) diagnosis.Observe(CaptureJournalDiagnosis.MetadataOnly(e), ++sequence);
        string report = diagnosis.Render("run", Final, "", null, 0, sequence, sequence);
        return Assert.Single(report.Split('\n'), line => line.StartsWith("Erste Auffälligkeit nach"));
    }

    private static string? Archive()
    {
        if (Environment.GetEnvironmentVariable("IDRIVESIM_B3_ZIP") is { Length: > 0 } path) return path;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "esp32.bt-analyzer-main.zip"))) return Path.Combine(dir.FullName, "esp32.bt-analyzer-main.zip");
        return null;
    }
    private sealed class FieldFactAttribute : FactAttribute
    {
        public FieldFactAttribute() { if (Archive() == null) Skip = "External, read-only F20 archive unavailable."; }
    }

    [FieldFact]
    public void Actual_negative_F20_login_result_is_a_typed_SecurityException()
    {
        const string entry = "esp32.bt-analyzer-main/docs/evidence/FIELD_AUTH_PROBE_20261118T061541Z/hci1.btsnoop";
        using var archive = ZipFile.OpenRead(Archive()!);
        using var source = archive.GetEntry(entry)!.Open();
        // Two complete BCL DATA frames in separate snoop packets. No auth material in the test or its output.
        source.ReadExactly(new byte[2827]);
        byte[] login = new byte[8 + 551], reply = new byte[8 + 107];
        source.ReadExactly(login);
        source.ReadExactly(new byte[3501 - 2827 - login.Length]);
        source.ReadExactly(reply);
        var records = new List<CaptureEvent>();
        var decoder = new BridgeDecoder("field-20261118", records.Add);
        decoder.Feed(Phone, login, 2827, T, "raw/hci1.btsnoop");
        decoder.Feed(Hu, reply, 3501, T, "raw/hci1.btsnoop");
        decoder.Finish();
        var failure = Assert.Single(records, e => e.Name == "_result_sas_login");
        Assert.Contains("request=raw/hci1.btsnoop@2835+551", failure.Detail);
        Assert.Contains("status=exception exception=SecurityException", failure.Detail);
        Assert.Equal("raw/hci1.btsnoop@3509+107", failure.Reference);
        Assert.Contains("exception=SecurityException", FirstProblem(records));
    }
}
