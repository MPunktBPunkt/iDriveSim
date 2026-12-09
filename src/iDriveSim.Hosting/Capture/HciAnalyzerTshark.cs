using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace iDriveSim.Hosting.Capture;

internal static class HciAnalyzerTshark
{
    internal sealed class DecoderException(string message) : Exception(message);

    // Never request frame data, _ws.col.Info, device names, key/passkey or media-content fields.
    // Field abbreviations vary across Wireshark releases; only ask for registered fields.
    private static readonly string[] Fields =
    [
        "frame.number", "frame.time_epoch", "frame.protocols", "hci_h4.direction",
        "bluetooth_linux_monitor.opcode", "bthci_acl.chandle", "bthci_cmd.opcode",
        "bthci_evt.code", "btl2cap.cid", "btl2cap.psm", "btrfcomm.dlci",
        "btsdp.pdu", "btsdp.service_uuid", "btavctp.pid", "btavrcp.opcode",
        "btavrcp.operation_id", "btavrcp.state_flag", "btavrcp.pdu_id",
        "btavdtp.signal_id", "btavdtp.message_type", "bta2dp.codec", "rtp.seq", "rtp.p_type",
        "rtp.timestamp", "sbc.bitpool"
    ];

    internal static Task<string> ReadAsync(string path, Action<CaptureEvent> emit, CancellationToken ct,
        bool supplement, bool localHeadUnit)
    {
        string exe = "tshark";
        if (OperatingSystem.IsWindows())
        {
            string installed = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Wireshark", "tshark.exe");
            if (File.Exists(installed)) exe = installed;
        }
        return ReadFieldsAsync(path, emit, ct, supplement, localHeadUnit, (args, read) => Run(exe, args, read, ct));
    }

    internal static async Task<string> ReadFieldsAsync(string path, Action<CaptureEvent> emit, CancellationToken ct,
        bool supplement, bool localHeadUnit, Func<IReadOnlyList<string>, Action<string>, Task> run)
    {
        ct.ThrowIfCancellationRequested();
        string version = "unknown";
        await run(["--version"], line =>
        {
            var m = Regex.Match(line, @"^TShark(?: \(Wireshark\))? (\d+\.\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);
            if (m.Success) version = m.Groups[1].Value;
        });
        var available = new HashSet<string>();
        await run(["-G", "fields"], line =>
        {
            if (!line.StartsWith("F\t", StringComparison.Ordinal)) return;
            int begin = line.IndexOf('\t', 2) + 1, end = line.IndexOf('\t', begin);
            if (begin > 0 && end > begin && end - begin < 40 && Fields.Contains(line[begin..end]))
                available.Add(line[begin..end]);
        });
        var fields = Fields.Where(available.Contains).ToArray();
        if (!Fields.Take(3).All(available.Contains)) throw new DecoderException($"{version}: mandatory frame fields missing");
        var args = new List<string> { "-n", "-r", path, "-T", "fields", "-E", "occurrence=f" };
        foreach (var f in fields) { args.Add("-e"); args.Add(f); }
        long observed = 0;
        await run(args, line =>
        {
            var cells = line.Split('\t');
            if (cells.Length != fields.Length || !long.TryParse(cells[0], out var num) || num <= 0 ||
                !decimal.TryParse(cells[1], NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out var seconds)) return;
            var protos = cells[2].Split(':');
            if (!protos.Any(x => x is "bluetooth" or "hci_h4" or "bluetooth_linux_monitor" or
                "bthci_acl" or "bthci_cmd" or "bthci_evt" or "btl2cap")) return;
            var utc = DateTimeOffset.UnixEpoch.AddTicks(decimal.ToInt64(seconds * TimeSpan.TicksPerSecond));
            observed++;
            var numbers = new Dictionary<string, ulong>(StringComparer.Ordinal);
            for (int i = 3; i < fields.Length; i++)
                if (TryNumber(cells[i], out ulong n)) numbers.Add(fields[i], n);
            string Details(params string[] keys) => string.Join(" ", keys.Where(numbers.ContainsKey).Select(k => $"{k}={numbers[k]}"));
            string? conn = numbers.TryGetValue("bthci_acl.chandle", out var handle) ? $"acl/0x{handle:x3}" : null;
            bool acl = protos.Contains("bthci_acl");
            string direction = "unknown";
            if (!acl && protos.Any(x => x is "bthci_cmd" or "bthci_evt")) direction = "internal";
            else if (acl && localHeadUnit)
            {
                if (numbers.TryGetValue("hci_h4.direction", out var dir) && dir <= 1)
                    direction = dir == 1 ? "phone-to-hu" : "hu-to-phone";
                else if (numbers.TryGetValue("bluetooth_linux_monitor.opcode", out var op) && op is 4 or 5)
                    direction = op == 5 ? "phone-to-hu" : "hu-to-phone";
            }
            void Put(string layer, string name, string detail) =>
                emit(new(utc, direction, layer, name, detail, conn, $"packet:{num}", $"TShark/{version}"));
            if (supplement)
            {
                string detail = Details("btsdp.service_uuid", "btavrcp.pdu_id", "btavdtp.signal_id", "bta2dp.codec", "sbc.bitpool");
                if (detail.Length > 0) Put("TShark", "tshark_profile_fields", detail);
                return;
            }
            Put("HCI", acl ? "hci_acl" : "hci_packet", Details("bthci_cmd.opcode", "bthci_evt.code", "bluetooth_linux_monitor.opcode"));
            if (protos.Contains("btl2cap")) Put("L2CAP", "l2cap_pdu", Details("btl2cap.cid", "btl2cap.psm"));
            if (protos.Contains("btrfcomm")) Put("RFCOMM", "rfcomm_frame", Details("btrfcomm.dlci"));
            if (protos.Contains("btsdp")) Put("SDP", "sdp_pdu", Details("btsdp.pdu", "btsdp.service_uuid"));
            if (protos.Contains("btavrcp"))
                Put("AVRCP", numbers.ContainsKey("btavrcp.operation_id") ? "avrcp_media_key" : "avrcp_control",
                    Details("btavrcp.opcode", "btavrcp.operation_id", "btavrcp.state_flag", "btavrcp.pdu_id"));
            if (protos.Contains("btavdtp")) Put("AVDTP", "avdtp_packet", Details("btavdtp.signal_id", "btavdtp.message_type"));
            if (protos.Contains("bta2dp")) Put("A2DP", "a2dp_packet", Details("bta2dp.codec"));
            if (protos.Contains("rtp")) Put("RTP", "rtp_packet", Details("rtp.seq", "rtp.p_type", "rtp.timestamp"));
        });
        if (observed == 0) throw new DecoderException($"{version}: no Bluetooth frames dissected");
        return $"TShark/{version} bluetooth-packets={observed} fields={fields.Length}/{Fields.Length} "
            + (supplement ? "supplemental-profile-metadata" : "coverage=partial (registered metadata fields; no SBC frame count)");
    }

    private static bool TryNumber(string s, out ulong value) => s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        ? ulong.TryParse(s.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value)
        : ulong.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out value);

    private static async Task Run(string exe, IEnumerable<string> args, Action<string> read, CancellationToken ct)
    {
        var start = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new DecoderException("could not start");
        try
        {
            // stderr is untrusted (includes paths and dissector diagnostics); do not store or emit it.
            var stderr = process.StandardError.BaseStream.CopyToAsync(Stream.Null, ct);
            while (await process.StandardOutput.ReadLineAsync(ct) is { } line) read(line);
            await process.WaitForExitAsync(ct);
            await stderr;
            if (process.ExitCode != 0) throw new DecoderException($"failed (exit={process.ExitCode})");
        }
        finally
        {
            if (!process.HasExited)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { /* exited concurrently */ }
                await process.WaitForExitAsync(CancellationToken.None);
            }
        }
    }
}
