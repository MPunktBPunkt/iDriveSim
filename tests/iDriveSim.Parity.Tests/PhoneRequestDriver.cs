using System.Text.Json;
using iDriveSim.Bcl.Etch;
using static iDriveSim.Bcl.Etch.EtchCodec;
using static iDriveSim.Bcl.Etch.EtchHashes;

namespace iDriveSim.Parity.Tests;

internal record Step(string Method, string Direction = "HU_TO_PHONE", int? Handle = null,
    string? Property = null, string? Ident = null, string? Outcome = null, double? Ms = null);

/// <summary>AM identity sent by the simulated phone app.</summary>
internal record AmIdentity(string Ident, string AppId, string Name, string PreviewId)
{
    public static readonly AmIdentity YouTube =
        new("test.handler", "androidautoidrive.com.google.android.youtube", "YouTube", "app.youtube");
}

/// <summary>In-memory Etch client. Only method names and public CDS keys come from the trace.</summary>
internal sealed class PhoneRequestDriver(EtchSasStub stub, AmIdentity? am = null, byte[]? icon = null)
{
    private const ushort Source = 10;
    private readonly AmIdentity _am = am ?? AmIdentity.YouTube;
    private readonly Dictionary<string, int> _handles = new();
    private long _id;

    public byte[]? LastAppEvent { get; private set; }

    public List<Step> Run(IEnumerable<Step> trace)
    {
        List<Step> actual = [];
        foreach (var step in trace)
        {
            if (step.Method == "am_onAppEvent")
            {
                // Simulate the operator's selection, not a timer on the HU.
                if (!stub.TryCreateAppStart(_am.PreviewId, out var src, out var evt)) continue;
                Assert.Equal(Source, src);
                LastAppEvent = evt;
                Assert.Equal(AmOnAppEvent, TryExtractTypeHash(evt));
                actual.Add(new("am_onAppEvent", Handle: (int?)TryExtractHandle(evt)));
                continue;
            }
            if (step.Direction != "PHONE_TO_HU") continue;
            if (step.Handle.HasValue && !_handles.ContainsKey(step.Method.Split('_')[0])) continue;
            var request = Request(step);
            var replies = stub.OnEtchData(Source, request);
            foreach (var reply in replies)
                actual.Add(Decode(step.Method, reply));
        }
        return actual;
    }

    /// <summary>Request bytes for another transport; the caller supplies the handle from its reply.</summary>
    public byte[] Encode(Step step, int? handle = null)
    {
        if (handle is int h) _handles[step.Method.Split('_')[0]] = h;
        return Request(step);
    }

    private byte[] Request(Step step)
    {
        List<(uint, byte[])> fields = [(MessageId, EncodeIntValue(++_id, forceI64: true))];
        var service = step.Method.Split('_')[0];
        if (step.Handle.HasValue) fields.Add((Handle, EncodeIntValue(_handles[service])));
        if (step.Property is not null)
        {
            fields.Add((PropertyName, EncodeString(step.Property)));
            if (step.Ident != null) fields.Add((Ident, EncodeString(step.Ident)));
        }
        switch (step.Method)
        {
            case "rhmi_create":
                fields.Add((FieldId, EncodeString("test.parity")));
                break;
            case "rhmi_checkResource":
                fields.Add((EtchHashes.Hash, EncodeBytes(new byte[16])));
                break;
            case "rhmi_setResource":
                fields.Add((Data, EncodeBytes("<test/>"u8)));
                break;
            case "am_addAppEventHandler":
                fields.Add((Ident, EncodeString(_am.Ident)));
                break;
            case "am_registerApp":
                fields.Add((AppId, EncodeString(_am.AppId)));
                fields.Add((EtchSdbm.Hash("name"), EncodeString(_am.Name)));
                if (icon != null) fields.Add((EtchSdbm.Hash("icon"), EncodeBytes(icon)));
                break;
        }
        return EncodeTopStruct(EtchSdbm.BmwRemoting(step.Method), fields);
    }

    private Step Decode(string method, byte[] packet)
    {
        if (TryExtractTypeHash(packet) == CdsOnPropertyChangedEvent)
        {
            var handle = (int?)TryExtractHandle(packet);
            Assert.Equal(_handles["cds"], handle);
            var json = TryExtractStringField(packet, PropertyValue);
            Assert.NotNull(json);
            using var doc = JsonDocument.Parse(json.Length == 0 ? "null" : json);
            return new("cds_onPropertyChangedEvent", Handle: handle,
                Property: TryExtractStringField(packet, PropertyName),
                Ident: TryExtractStringField(packet, Ident), Outcome: Classify(doc.RootElement));
        }
        var result = "_result_" + method;
        Assert.Equal(EtchSdbm.BmwRemoting(result), TryExtractTypeHash(packet));
        Assert.Equal(_id, TryExtractIntFieldPublic(packet, InReplyTo));
        var outcome = TryExtractStringField(packet, DetailMessage);
        int? handleResult = null;
        if (outcome is null && method.EndsWith("_create"))
        {
            handleResult = (int?)TryExtractIntFieldPublic(packet, Result);
            Assert.True(handleResult > 0);
            _handles[method.Split('_')[0]] = handleResult.Value;
        }
        if (method == "rhmi_checkResource")
            outcome = TryExtractBoolField(packet, Result) switch { true => "hit", false => "miss", _ => "invalid" };
        if (method == "sas_certificate")
            outcome = $"challenge{TryExtractBytesField(packet, Result)?.Length}";
        if (method == "sas_login" && stub.AuthState == SasAuthState.Authenticated)
            outcome = "accepted";
        return new(result, Handle: handleResult, Outcome: outcome);
    }

    private static string Classify(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Null || value.ToString() == "") return "EMPTY";
        if (value.ValueKind == JsonValueKind.Number && value.GetDouble() is -1 or 255) return "SENTINEL";
        if (value.ValueKind is not (JsonValueKind.Array or JsonValueKind.Object)) return "VALUE";
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("error", out var error))
            return error.ToString() is "400" or "401" ? $"ERROR{error}" : "ERROR";
        var children = value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select(Classify)
            : value.EnumerateObject().Select(p => Classify(p.Value));
        var classes = children.ToHashSet();
        if (classes.Any(c => c.StartsWith("ERROR"))) return "ERROR";
        return classes.Count == 0 || classes.Contains("SENTINEL") ? "SENTINEL" : "VALUE";
    }
}
