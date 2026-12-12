using System.Text;
using System.Text.Json;
using iDriveSim.Bcl.Etch;

namespace iDriveSim.Hosting.Capture;

public sealed partial class BridgeDecoder
{
    private const int MaxPending = 2048, MaxRegistrations = 512;
    private static readonly Dictionary<uint, string> Methods = BuildMethods();
    // tools/etch_codec.py in the archived B3 tools lists the framework types and BMW structs.
    // FIELD_AUTH_PROBE_20261118 has TC_CUSTOM 0x4bbacb4d (SecurityException) in the result field.
    private static readonly Dictionary<uint, string> ExceptionTypes = new()
    {
        [EtchSdbm.BmwRemoting("SecurityException")] = "SecurityException",
        [EtchSdbm.BmwRemoting("IllegalArgumentException")] = "IllegalArgumentException",
        [EtchSdbm.BmwRemoting("IllegalStateException")] = "IllegalStateException",
        [EtchSdbm.BmwRemoting("ServiceException")] = "ServiceException",
        [EtchSdbm.Hash("_Etch_RuntimeException")] = "_Etch_RuntimeException",
        [EtchSdbm.Hash("_Etch_AuthException")] = "_Etch_AuthException",
        [EtchSdbm.Hash("_Etch_SerializeException")] = "_Etch_SerializeException"
    };
    private readonly record struct CallKey(Pair Pair, string Direction, long Id, string Method);
    private sealed record Call(string Method, Site Site, string Reference, string? App, long Count = 1, bool Ambiguous = false);
    private readonly Dictionary<CallKey, Call> _calls = [];
    private readonly System.Collections.BitArray _untracked = new(65536);
    // Unknown messages can hide a competing method with the same ID. Named results still
    // carry their method; a method-less _exception cannot be attributed until a channel reset.
    private readonly System.Collections.BitArray _opaqueMethods = new(65536);
    private readonly record struct AppKey(Pair Pair, string Direction, long Handle);
    private readonly Dictionary<AppKey, string> _apps = [];
    private readonly Dictionary<AppKey, string> _lists = [];
    private readonly Dictionary<(Pair Pair, string Direction, string Id), (string Name, string? Category)> _catalog = [];

    private static Dictionary<uint, string> BuildMethods()
    {
        const string names = """
            sas_certificate sas_login sas_permission sas_logout sas_crl rhmi_getCapabilities rhmi_checkResource rhmi_setResource
            rhmi_create rhmi_create_version rhmi_initialize rhmi_getState rhmi_setData rhmi_setProperty
            rhmi_onActionEvent rhmi_ackActionEvent rhmi_triggerEvent rhmi_onHmiEvent rhmi_addActionEventHandler
            rhmi_addHmiEventHandler am_create am_registerApp am_addAppEventHandler am_showLoadedSuccessHint
            am_showLoadingHint cds_create cds_addPropertyChangedEventHandler cds_getPropertyAsync
            cds_setPropertyAsync cds_onPropertyChangedEvent av_create av_requestConnection av_connectionGranted
            av_connectionDenied av_requestPlayerState av_playerStateChanged info_getSystemInfo ver_getVersion map_create
            """;
        var methods = names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .SelectMany(n => new[] { n, "_result_" + n }).ToDictionary(EtchSdbm.BmwRemoting);
        methods.Add(EtchSdbm.Hash("_exception"), "_exception");
        return methods;
    }

    private void Message(Pair pair, Site site, string reference, byte[] buffer, int length)
    {
        var wire = buffer.AsSpan(0, length);
        string detail = $"channel={pair} bytes={length}";
        var hash = EtchCodec.TryExtractTypeHash(wire);
        if (hash == null || !Methods.TryGetValue(hash.Value, out string? name))
        {
            _opaqueMethods[pair.Client] = true;
            Event(site, "etch", "unknown", $"{detail} type={hash?.ToString("x8") ?? "unknown"}", reference);
            return;
        }
        bool reply = name.StartsWith("_result_", StringComparison.Ordinal);
        string method = reply ? name[8..] : name;
        string layer = method[..method.IndexOf('_')];
        if (layer is not ("am" or "rhmi" or "sas" or "cds" or "av")) layer = "etch";
        var f = new BridgeEtchFields(buffer, length).Read();
        if (f == null)
        {
            _opaqueMethods[pair.Client] = true;
            Event(site, layer, name, $"{detail} fields=undecoded", reference);
            Event(site, "etch", "unknown", $"{detail} method={name} reason=unsupported-or-malformed-fields", reference);
            return;
        }

        if (f.Number("_messageId") is long msgId) detail += $" messageId={msgId}";
        if (f.Number("_inReplyTo") is long id) detail += $" inReplyTo={id}";
        if (name == "_exception")
        {
            Call? call = MatchException(pair, site, f.Number("_inReplyTo"), reference);
            if (call?.Method.StartsWith("sas_", StringComparison.Ordinal) == true) layer = "sas";
            detail += call == null ? " correlation=unresolved" : $" method={call.Method} request={call.Reference}";
            Event(site, layer, name, $"{detail} status=exception{ExceptionTypeDetail(f)}", reference);
            return;
        }
        long? handle = f.Number("handle");
        if (layer != "sas" && handle != null) detail += $" handle={handle}";
        string? app = null, change = null;
        if (!reply && method is "rhmi_create" or "rhmi_create_version"
            && f.Get("metaData") is BridgeFields meta && meta.Type == EtchSdbm.BmwRemoting("RHMIMetaData"))
        {
            app = meta.Text("id");
            if (app != null) detail += $" app={Quote(app)}";
        }
        if (reply)
        {
            Call? call = Match(pair, site, method, f.Number("_inReplyTo"), reference);
            detail += call == null ? " correlation=unresolved" : $" request={call.Reference}";
            if (method is "rhmi_create" or "rhmi_create_version" && f.Get("result") is long h)
            {
                detail += $" handle={h}";
                var key = new AppKey(pair, site.Direction == Phone ? Hu : Phone, h);
                _apps.Remove(key);
                _lists.Remove(key); // handle reuse or uncorrelated create: never attribute later models to the old app
                if (call?.App is { } appId)
                {
                    if (_apps.Count < MaxRegistrations) _apps[key] = appId;
                    else Event(site, "rhmi", "lost", "reason=handle-limit", reference);
                    detail += $" app={Quote(appId)}";
                }
            }
            if (layer == "sas") detail += SasResultDetail(method, f, call, site.Direction);
            if (method == "rhmi_getCapabilities")
                detail += $" entries={CapabilityCount(f)?.ToString() ?? "unknown"} bodyBytes={length - 8}";
        }
        else
        {
            if (f.Number("_messageId") is long mid && method is not ("cds_onPropertyChangedEvent" or
                "rhmi_onHmiEvent" or "rhmi_onActionEvent" or "av_connectionGranted" or "av_connectionDenied" or "av_requestPlayerState"))
                Remember(new(pair, site.Direction, mid, method), new(method, site, reference, app));
            if (layer == "sas") detail += " status=request-observed";
            if (method == "am_registerApp" && AmRegisterAppDecoder.TryDecode(wire) is { } registration)
                detail += Registration(pair, site, reference, registration, out change);
            if (method == "rhmi_setData" && handle is long h)
                detail += Model(new(pair, site.Direction, h), f, wire, out change);
            if (layer == "rhmi")
            {
                foreach (string field in new[] { "actionId", "confirmId", "eventId", "componentId", "propertyId" })
                    if (f.Number(field) is long number) detail += $" {field}={number}";
                if (f.Get("success") is bool ok) detail += $" success={ok}";
            }
            if (layer == "cds" && f.Text("propertyName") is { } prop) detail += $" propertyName={Quote(prop)}";
            if (layer == "av" && f.Get("playerState") is BridgeFields state
                && state.Type == EtchSdbm.BmwRemoting("AVPlayerState"))
            {
                foreach (string candidate in new[] { "PLAY", "PAUSE", "STOP" })
                    if (state.Get("AV_PLAYERSTATE_" + candidate) is true) detail += $" playerState={candidate}";
            }
        }
        Event(site, layer, name, detail, reference);
        if (change != null) Event(site, layer, layer == "am" ? "app_list_changed" : "list_changed", change, reference);
    }

    private static string ExceptionTypeDetail(BridgeFields f) =>
        f.Get("result") is BridgeFields result && ExceptionTypes.TryGetValue(result.Type, out var type)
            ? $" exception={type}" : "";

    private static string? TryCertificateErrorFromFields(BridgeFields f)
    {
        foreach (var text in EnumerateFieldTexts(f))
        {
            if (text.Contains("Certificate", StringComparison.OrdinalIgnoreCase)
                || text.Contains("expired", StringComparison.OrdinalIgnoreCase))
            {
                return text.Trim();
            }
        }

        return null;
    }

    private static IEnumerable<string> EnumerateFieldTexts(BridgeFields f)
    {
        foreach (var value in f.Fields.Values)
        {
            if (value is BridgeText t)
            {
                yield return t.Display();
            }
            else if (value is BridgeFields nested)
            {
                foreach (var inner in EnumerateFieldTexts(nested))
                {
                    yield return inner;
                }
            }
        }
    }

    private Call? MatchException(Pair pair, Site site, long? to, string reference)
    {
        if (to == null) return null;
        string opposite = site.Direction == Hu ? Phone : Hu;
        var candidates = _calls.Keys.Where(k => k.Pair == pair && k.Direction == opposite && k.Id == to).ToArray();
        if (candidates.Length == 1 && !_opaqueMethods[pair.Client])
            return Match(pair, site, candidates[0].Method, to, reference);
        // A generic reply may have consumed any of them. A later named reply cannot
        // retroactively identify its request on the basis of our incomplete queue.
        foreach (var key in candidates) _calls[key] = _calls[key] with { Ambiguous = true };
        return null;
    }

    private static string SasResultDetail(string method, BridgeFields f, Call? call, string direction)
    {
        string exception = ExceptionTypeDetail(f);
        if (exception.Length != 0)
        {
            string detail = " status=exception" + exception;
            if (method == "sas_certificate" && TryCertificateErrorFromFields(f) is { } certErr)
            {
                detail += " certificateError=" + Quote(certErr);
            }

            return detail;
        }

        if (method == "sas_certificate" && f.Get("result") is BridgeBytes { Length: 16 })
            return " status=challenge-observed";
        if (method != "sas_login") return " status=result-observed";
        // Only a correlated HU void reply proves acceptance on the wire, never signature validity.
        bool accepted = call != null && direction == Hu && f.Fields.Count == 2 && f.Number("_messageId") != null;
        return accepted ? " status=result-observed verdict=accepted" : " status=result-observed verdict=unknown";
    }

    private static int? CapabilityCount(BridgeFields f)
    {
        if (f.Get("result") is not BridgeFields map || map.Type != EtchHashes.EtchMap
            || map.Get("keysAndValues") is not object?[] items || items.Length % 2 != 0) return null;
        var keys = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < items.Length; i += 2)
        {
            if (items[i] is not BridgeText key || items[i + 1] is not BridgeText) return null;
            keys.Add(Encoding.UTF8.GetString(key.Utf8.Span));
        }
        return keys.Count;
    }

    private static string Quote(string value)
    {
        // Keep text on one line, including in terminal and HTML/JSON views.
        return JsonSerializer.Serialize(value.Length > 160 ? value[..160] + "…" : value);
    }

    private string Registration(Pair pair, Site site, string reference, AmAppRegistration app, out string? change)
    {
        change = null;
        string detail = $" name={Quote(app.Name)} category={Quote(app.Category ?? "")} package={Quote(app.Package ?? "")}";
        var key = (pair, site.Direction, app.Package ?? app.Name);
        if (!_catalog.TryGetValue(key, out var old) || old != (app.Name, app.Category))
        {
            if (_catalog.ContainsKey(key) || _catalog.Count < MaxRegistrations)
            {
                _catalog[key] = (app.Name, app.Category);
                change = $"channel={pair}{detail}";
            }
            else Event(site, "am", "lost", "reason=catalog-limit", reference);
        }
        return detail;
    }

    private string Model(AppKey key, BridgeFields f, ReadOnlySpan<byte> wire, out string? change)
    {
        change = null;
        if (f.Number("modelId") is not long model) return " model=unknown";
        string detail = $" model={model}";
        if (!_apps.TryGetValue(key, out var app)) return detail + " app=unresolved";
        detail += $" app={Quote(app)}";
        if (app != MusicRhmiSpine.MusicAppId || model is < 0 or > int.MaxValue || !MusicRhmiSpine.IsSpineModel((int)model))
            return detail;
        var data = RhmiSetDataDecoder.TryDecode(wire);
        if (data == null) return detail + " value=undecoded";
        string role = model switch
        {
            444 => "source", 445 => "artist", 446 => "albumOrTitle", 447 => "title", 458 => "list",
            451 => "currentTime", 452 => "duration", 456 => "cover", 655 => "statusbar", _ => "progress"
        };
        if (model != MusicRhmiSpine.ModelPlaylist) return detail + $" role={role} value={Quote(data.StringValue ?? "")}";
        IReadOnlyList<string> rows = data.TableRows
            ?? (data.StringValue is { Length: > 0 } s ? new[] { s } : Array.Empty<string>());
        var table = f.Get("value") as BridgeFields;
        var rowCount = table?.Get("data") is object?[] items ? items.Length : rows.Count;
        detail += $" role=list rows={rowCount}";
        foreach (var field in new[] { "fromRow", "numRows", "totalRows" })
            if (table?.Number(field) is long number) detail += $" {field}={number}";
        // Compare the delivered window and its complete labels, retaining neither opaque icons nor row text.
        string signature = $"{detail}:{ListFingerprint(rows)}";
        if (!_lists.TryGetValue(key, out var old) || signature != old)
        {
            _lists[key] = signature;
            change = $"channel={key.Pair} handle={key.Handle}{detail} preview=" + string.Join(",", rows.Take(3).Select(Quote));
        }
        return detail;
    }

    private static string ListFingerprint(IReadOnlyList<string> rows)
    {
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
        Span<byte> size = stackalloc byte[4];
        foreach (string row in rows)
        {
            var value = Encoding.UTF8.GetBytes(row);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(size, value.Length);
            hash.AppendData(size); hash.AppendData(value);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private void Remember(CallKey key, Call call)
    {
        if (_untracked[key.Pair.Client]) return;
        if (_calls.TryGetValue(key, out var other))
            _calls[key] = other with { Count = other.Count + 1, Ambiguous = true };
        else if (_calls.Count < MaxPending) _calls.Add(key, call);
        else
        {
            Event(call.Site, "etch", "lost", $"channel={key.Pair} reason=pending-limit", call.Reference);
            ClearCalls(key.Pair, "pending-limit");
            _untracked[key.Pair.Client] = true; // do not associate a late result with a later reuse of an untracked ID
        }
    }

    private Call? Match(Pair pair, Site site, string method, long? replyId, string reference)
    {
        var key = new CallKey(pair, site.Direction == Phone ? Hu : Phone, replyId.GetValueOrDefault(), method);
        if (replyId.HasValue && _calls.TryGetValue(key, out var call))
        {
            if (call.Count == 1) _calls.Remove(key);
            else _calls[key] = call with { Count = call.Count - 1 };
            if (!call.Ambiguous) return call;
        }
        Event(site, "etch", "lost", $"channel={pair} method={method} inReplyTo={replyId} reason=no-unique-matching-call", reference);
        return null;
    }

    private void ClearCalls(Pair? pair, string reason)
    {
        if (pair is { } p) _untracked[p.Client] = _opaqueMethods[p.Client] = false;
        else { _untracked.SetAll(false); _opaqueMethods.SetAll(false); }
        foreach (var key in _calls.Keys.Where(k => pair == null || k.Pair == pair).ToArray())
        {
            var call = _calls[key];
            Event(call.Site, "etch", "lost", $"channel={key.Pair} method={call.Method} messageId={key.Id} reason={reason} unanswered={call.Count}", call.Reference);
            _calls.Remove(key);
        }
        foreach (var key in _apps.Keys.Where(k => pair == null || k.Pair == pair).ToArray()) _apps.Remove(key);
        foreach (var key in _lists.Keys.Where(k => pair == null || k.Pair == pair).ToArray()) _lists.Remove(key);
        foreach (var key in _catalog.Keys.Where(k => pair == null || k.Pair == pair).ToArray()) _catalog.Remove(key);
    }
}
