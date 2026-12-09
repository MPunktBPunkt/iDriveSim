using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace iDriveSim.Hosting.Capture;

// Incremental, bounded evidence. An output-disk failure must not prevent an in-memory report.
internal sealed class CaptureJournalDiagnosis
{
    private static readonly string[] HciLayers = ["HCI", "SDP", "L2CAP", "RFCOMM", "AVRCP", "AVDTP", "A2DP", "RTP", "SBC"];
    private static readonly string[] BridgeLayers = ["Bridge", "BCL", "Etch", "SAS", "AM", "RHMI", "CDS", "AV"];
    private readonly Dictionary<string, Layer> layers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Conn, string Dir, string Epoch), SpanCount> watchdog = new();
    private readonly SpanCount rtp = new();
    private readonly List<Evidence> inputs = [], wireActions = [], markers = [];
    private Evidence? firstProblem, calibration, lastSasVerification;
    private long watchdogCount, knownPatterns, sbcCount, sbcBytes, sbcSized, otherLayers;
    private double sbcSeconds;
    private long timedFrames;

    private sealed record Evidence(CaptureEvent Event, int Sequence);
    private sealed class Layer { internal long Count; internal Evidence? Last, Problem; }
    private sealed class SpanCount
    {
        internal long Count;
        internal DateTimeOffset First = DateTimeOffset.MaxValue, Last = DateTimeOffset.MinValue;
        internal void Add(DateTimeOffset t)
        {
            Count++;
            if (t < First) First = t;
            if (t > Last) Last = t;
        }
        internal double Seconds => Count == 0 ? 0 : (Last - First).TotalSeconds;
    }

    internal static bool IsHciPacket(CaptureEvent e) =>
        e.Origin?.StartsWith("native-btsnoop/", StringComparison.OrdinalIgnoreCase) == true ||
        e.Origin?.StartsWith("TShark/", StringComparison.OrdinalIgnoreCase) == true;

    // For authentication, keep only the protocol metadata that our decoders actually produce.
    // Never propagate an opaque argument/challenge/key, including to Recent() or a temporary file.
    private static readonly Regex NumericOrReference = new(
        @"\A(?:(?:epoch|bytes|messageId|inReplyTo|unanswered)=-?[0-9]+|channel=[0-9]+:[0-9]+|(?:event|status)=0x[0-9a-fA-F]{2}|request=[A-Za-z0-9_.@+;:/\\-]+@[0-9]+\+[0-9]+)\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    private static bool IsAuthMetadata(string token) => token is
        "status=request-observed" or "status=result-observed" or "status=challenge-observed" or "status=exception" or
        "verdict=accepted" or "verdict=unknown" or "correlation=unresolved" or "fields=undecoded" or
        "exception=SecurityException" or "exception=IllegalArgumentException" or "exception=IllegalStateException" or
        "exception=ServiceException" or "exception=_Etch_RuntimeException" or "exception=_Etch_AuthException" or
        "exception=_Etch_SerializeException" or "method=sas_certificate" or "method=sas_login" or
        "method=sas_permission" or "method=sas_crl" or "method=sas_logout" || NumericOrReference.IsMatch(token);
    internal static CaptureEvent MetadataOnly(CaptureEvent e)
    {
        bool auth = e.Layer.Equals("sas", StringComparison.OrdinalIgnoreCase) ||
            e.Name.StartsWith("sas_", StringComparison.OrdinalIgnoreCase) ||
            e.Name.StartsWith("_result_sas_", StringComparison.OrdinalIgnoreCase) ||
            e.Name is "_exception" or "hci_authentication_complete" or "hci_encryption_change";
        return auth ? e with { Detail = string.Join(' ', e.Detail.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(IsAuthMetadata)) } : e;
    }

    internal void Observe(CaptureEvent e, int sequence)
    {
        var item = new Evidence(e, sequence);
        if (LocalSasVerification(e) && (lastSasVerification == null || Earlier(lastSasVerification, item)))
            lastSasVerification = item;
        bool packet = IsHciPacket(e);
        bool hciStatus = !packet && (e.Layer.Equals("hci", StringComparison.OrdinalIgnoreCase) ||
            e.Origin?.Equals("hci-recorder", StringComparison.OrdinalIgnoreCase) == true ||
            e.Name.StartsWith("hci", StringComparison.OrdinalIgnoreCase));
        if (hciStatus && e.Detail.Contains("Host−lokal beim Start ", StringComparison.Ordinal) &&
            e.Detail.Contains('±') && Earlier(item, calibration)) calibration = item;

        bool problem = IsProblem(e);
        if (problem && Earlier(item, firstProblem)) firstProblem = item;
        string layerName = hciStatus ? "HCI-Quelle" : e.Layer;
        Track(layerName, item, problem);
        bool bridgeWire = e.Origin?.StartsWith("bridge-wire/", StringComparison.OrdinalIgnoreCase) == true;
        if (bridgeWire && !problem && !layerName.Equals("Bridge", StringComparison.OrdinalIgnoreCase)) Track("Bridge", item, false);
        if (bridgeWire && !problem && layerName is "sas" or "rhmi" or "am" or "av" or "cds") Track("Etch", item, false);
        if (e.Name == "sbc_frame" && !layerName.Equals("SBC", StringComparison.OrdinalIgnoreCase)) Track("SBC", item, problem);
        if (e.Layer.Equals("ui", StringComparison.OrdinalIgnoreCase) || e.Layer.Equals("input", StringComparison.OrdinalIgnoreCase)
            || e.Name.Equals("ui_input", StringComparison.OrdinalIgnoreCase)) Sample(inputs, item);
        if (e.Layer == "marker" && e.Origin == "operator") Sample(markers, item);
        if (e.Reference != null && (packet || bridgeWire) &&
            e.Name is "rhmi_onActionEvent" or "rhmi_onHmiEvent" or "rhmi_ackActionEvent" or "avrcp_media_key" or "list_changed" or "app_list_changed")
            Sample(wireActions, item);
        if (e.Name == "watchdog" && e.Layer.Equals("bcl", StringComparison.OrdinalIgnoreCase))
        {
            watchdogCount++;
            if (bool.TryParse(Field(e.Detail, "knownPattern"), out bool known) && known) knownPatterns++;
            if (e.Connection != null)
            {
                var key = (e.Connection, e.Direction, Field(e.Detail, "epoch") ?? "?");
                if (!watchdog.TryGetValue(key, out var span) && watchdog.Count < 32) watchdog[key] = span = new();
                span?.Add(e.Utc);
            }
        }
        if (packet && e.Layer.Equals("RTP", StringComparison.OrdinalIgnoreCase) && e.Name == "rtp_packet") rtp.Add(e.Utc);
        if (packet && e.Name == "sbc_frame")
        {
            sbcCount++;
            if (Positive(e.Detail, "bytes", out int size)) { sbcBytes += size; sbcSized++; }
            if (Positive(e.Detail, "hz", out int hz) && Positive(e.Detail, "blocks", out int blocks)
                && Positive(e.Detail, "subbands", out int subbands))
            {
                sbcSeconds += (double)blocks * subbands / hz;
                timedFrames++;
            }
        }
    }

    private static string? Field(string detail, string key)
    {
        var rest = detail.AsSpan();
        while (!rest.IsEmpty)
        {
            int space = rest.IndexOf(' ');
            var token = space < 0 ? rest : rest[..space];
            if (token.Length > key.Length && token[key.Length] == '=' && token.StartsWith(key, StringComparison.Ordinal))
                return token[(key.Length + 1)..].ToString();
            if (space < 0) break;
            rest = rest[(space + 1)..];
        }
        return null;
    }

    private static bool Positive(string detail, string key, out int n) =>
        int.TryParse(Field(detail, key), NumberStyles.None, CultureInfo.InvariantCulture, out n) && n > 0;

    private static bool LocalSasVerification(CaptureEvent e) =>
        e.Layer.Equals("sas", StringComparison.OrdinalIgnoreCase) && e.Direction == "internal" &&
        e.Origin?.StartsWith("hu-observe/", StringComparison.Ordinal) == true &&
        e.Name is "sas_verify_observed_valid" or "sas_verify_observed_invalid" or "sas_verify_observed_invalid_no_cert"
            or "sas_verify_observed_missing_cert_or_sig" or "sas_verify_observed_unknown";

    private static bool IsProblem(CaptureEvent e)
    {
        if (e.Name is "capture_gap" or "lost" or "unknown" or "partial" or "unavailable" or "av_connectionDenied") return true;
        if ((e.Name == "_exception" || e.Layer.Equals("sas", StringComparison.OrdinalIgnoreCase)) &&
            Field(e.Detail, "status") == "exception") return true;
        if (LocalSasVerification(e) &&
            e.Name is "sas_verify_observed_invalid" or "sas_verify_observed_invalid_no_cert" or "sas_verify_observed_missing_cert_or_sig") return true;
        if (e.Layer.Equals("HCI", StringComparison.OrdinalIgnoreCase) &&
            Field(e.Detail, "status") is { Length: 4 } s && s.StartsWith("0x", StringComparison.Ordinal) &&
            byte.TryParse(s.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte status) && status != 0) return true;
        return e.Name.StartsWith("avdtp_", StringComparison.Ordinal) && Field(e.Detail, "message") is "reject" or "general-reject" ||
            e.Detail.Contains(" fields=undecoded", StringComparison.Ordinal) ||
            e.Name == "watchdog" && bool.TryParse(Field(e.Detail, "knownPattern"), out bool known) && !known;
    }

    private static bool Earlier(Evidence e, Evidence? other) => other == null || e.Event.Utc < other.Event.Utc ||
        e.Event.Utc == other.Event.Utc && e.Sequence < other.Sequence;
    private void Track(string name, Evidence e, bool problem)
    {
        if (!layers.TryGetValue(name, out var layer))
        {
            if (layers.Count >= 64) { otherLayers++; return; }
            layers[name] = layer = new();
        }
        layer.Count++;
        if (problem && Earlier(e, layer.Problem)) layer.Problem = e;
        if (e.Event.Name is not ("unknown" or "lost" or "capture_gap") && (layer.Last == null || Earlier(layer.Last, e))) layer.Last = e;
    }

    private static void Sample(List<Evidence> list, Evidence item)
    {
        // Keep the latest examples by timestamp, not finalization/decoder order.
        int pos = list.FindIndex(e => Earlier(item, e));
        list.Insert(pos < 0 ? list.Count : pos, item);
        if (list.Count > 16) list.RemoveAt(0);
    }

    internal string Render(string runId, CaptureStatus final, string decoderStatus, string? issue, long rejected, int accepted, int published)
    {
        var b = new StringBuilder();
        bool partial = issue != null || final.Issue != null || final.Dropped != 0 || final.State == "partial" ||
            final.Hci is "partial" or "unavailable" || final.Bridge is "partial" or "unavailable";
        b.AppendLine($"# Capture-Diagnose · {Code(runId)}");
        b.AppendLine($"\n{(partial ? "Teilbericht" : "Bericht")} · HCI: {Code(final.Hci)} · Bridge: {Code(final.Bridge)}");
        b.AppendLine($"Journal: {accepted} angenommen, {published} in events.jsonl; Journal-Ablehnungen: {rejected}; vom Aufrufer gemeldete Drops: {final.Dropped} (nicht addiert).");
        if (issue != null) b.AppendLine($"Journalhinweis: {Code(issue)}");
        if (final.Issue != null) b.AppendLine($"Quellen-/Laufhinweis: {Code(final.Issue)}");
        b.AppendLine($"HCI-Decoder: {Code(decoderStatus)}");
        b.AppendLine("\n## Zeitbasis und erste Auffälligkeit");
        b.AppendLine("Sortierung nach unberichtigter Quell-UTC; bei Gleichstand nach Journal-Sequenz. HCI-Pakete: Host-UTC; Bridge, UI und Status: .NET-UTC. Zeitnähe beweist keine Kausalität.");
        b.AppendLine(calibration != null ? $"Uhrvergleich beim Start: {Describe(calibration)}" : "Uhrvergleich: Offset und ±Unsicherheit nicht belegt.");
        b.AppendLine("Host-Warteschlangenlatenz und spätere Uhrdrift sind nicht bestimmt.");
        b.AppendLine(firstProblem != null ? $"Erste Auffälligkeit nach Quellzeit (kein Ursachenbeweis): {Describe(firstProblem)}"
            : partial ? "Erste Auffälligkeit: Erfassung unvollständig; kein früherer lokalisierbarer Ereignisbeleg." : "Erste Auffälligkeit: keine explizite im erfassten Ausschnitt.");
        b.AppendLine("\n## Letzter bestätigter Beleg je Schicht");
        b.AppendLine(lastSasVerification == null ? "Lokale SAS-Signaturprüfung: kein Prüfergebnis beobachtet."
            : $"Lokale SAS-Signaturprüfung (kein Wire-Ergebnis): {Describe(lastSasVerification)}.");
        foreach (var name in HciLayers.Concat(BridgeLayers).Concat(["UI"]).Concat(layers.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!layers.TryGetValue(name, out var layer)) b.AppendLine($"- {Code(name)}: {Missing(name, final, decoderStatus)}.");
            else
            {
                b.Append($"- {Code(name)} ({layer.Count}): {(layer.Last == null ? "kein bestätigter Protokollschritt" : Describe(layer.Last))}");
                if (layer.Problem != null) b.Append($"; erste Auffälligkeit: {Describe(layer.Problem)}");
                b.AppendLine();
            }
        }
        if (otherLayers > 0) b.AppendLine($"Weitere Schichtbelege ohne Einzelauswertung: {otherLayers}.");
        b.AppendLine("\n## Watchdog und Audio");
        b.AppendLine($"BCL-Watchdog: {watchdogCount} beobachtete Frames, davon {knownPatterns} mit bestätigtem bekanntem Muster. Gegenrichtungen sind keine automatisch gepaarten Echos.");
        foreach (var (key, span) in watchdog)
        {
            string interval = span.Count < 2 ? "nicht bestimmbar" : FormattableString.Invariant($"{1000 * span.Seconds / (span.Count - 1):F1} ms");
            b.AppendLine($"- {Code(key.Conn)} / {Code(key.Dir)} / Epoche {Code(key.Epoch)}: {span.Count} Frames; mittlerer beobachteter Abstand {interval}.");
        }
        b.AppendLine(FormattableString.Invariant($"Audio: {rtp.Count} RTP-Pakete (Spanne erster bis letzter Paketzeitstempel: {rtp.Seconds:F3} s); {sbcCount} bestätigte SBC-Frames, {sbcBytes} Bytes aus {sbcSized} Frames mit Größe. Summierte Codec-Dauer: {sbcSeconds:F3} s aus {timedFrames} Frames."));
        b.AppendLine("Die Zahlen betreffen dekodierte Belege, nicht hörbare Wiedergabe. Fehlende Frames oder Stille lassen sich daraus nicht ableiten.");
        b.AppendLine("\n## UI-Eingaben und Wire-Belege");
        foreach (var marker in markers) b.AppendLine($"- Bedienmarker (manuell): {Describe(marker)}");
        b.AppendLine("Bis zu 16 jüngste Beispiele je Quelle. Ein gemeinsamer Beleg erfordert dieselbe Verbindung und dieselbe explizite Paket-/Bytereferenz; IDs oder zeitliche Nähe allein reichen nicht.");
        if (inputs.Count == 0) b.AppendLine("- UI-Eingabe nicht beobachtet.");
        foreach (var input in inputs)
        {
            var e = input.Event;
            var match = wireActions.FirstOrDefault(w => !string.IsNullOrEmpty(e.Connection) && !string.IsNullOrEmpty(e.Reference)
                && w.Event.Connection == e.Connection && w.Event.Reference == e.Reference);
            b.AppendLine($"- Eingabe: {Describe(input)}; {(match == null ? "kein gemeinsam belegter Wire-Verweis" : $"gemeinsamer Beleg: {Describe(match)}")}.");
        }
        if (wireActions.Count == 0) b.AppendLine("- Keine dekodierte Wire-Aktion in der Stichprobe.");
        else foreach (var wire in wireActions) b.AppendLine($"- Wire, unabhängig von UI: {Describe(wire)}");
        return b.ToString();
    }

    private string Missing(string layer, CaptureStatus final, string decoder)
    {
        if (HciLayers.Contains(layer))
        {
            if (final.Hci is "unavailable" or "starting" or "waiting") return "HCI-Quelle fehlt oder ist unbestätigt";
            bool usable = decoder.Contains("native-btsnoop/", StringComparison.OrdinalIgnoreCase) || decoder.Contains("TShark/", StringComparison.OrdinalIgnoreCase);
            if (!usable) return "nicht dekodiert (kein bestätigter HCI-Decoder)";
            if (layer == "SBC" && !decoder.Contains("native-btsnoop/", StringComparison.OrdinalIgnoreCase)) return "nicht dekodiert (kein bestätigter SBC-Framezähler)";
            return "nicht beobachtet im dekodierten HCI-Ausschnitt";
        }
        if (BridgeLayers.Contains(layer))
        {
            if (final.Bridge is "unavailable" or "starting" or "waiting") return "Bridge-Quelle fehlt oder ist unbestätigt";
            if (layer != "Bridge" && !layers.ContainsKey("BCL")) return "nicht dekodiert (kein BCL-Beleg)";
        }
        return "nicht beobachtet im erfassten Ausschnitt";
    }

    private static string Describe(Evidence item)
    {
        var e = item.Event;
        return $"{e.Utc.UtcDateTime:O} {Code(e.Direction)} {Code(e.Name)} {Code(e.Detail)}; #{item.Sequence}" +
            (e.Connection != null ? $" Verbindung {Code(e.Connection)}" : "") +
            (e.Reference != null ? $" Beleg {Code(e.Reference)}" : " ohne Rohreferenz");
    }

    // Inline code protects Markdown/HTML syntax even in names and user-entered markers.
    private static string Code(string value)
    {
        if (value.Length > 1024) value = value[..1024] + "…";
        value = string.Concat(value.Select(c => char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c));
        int longest = 0, span = 0;
        foreach (char c in value) { span = c == '`' ? span + 1 : 0; longest = Math.Max(longest, span); }
        string fence = new('`', longest + 1);
        return $"{fence} {value} {fence}";
    }
}
