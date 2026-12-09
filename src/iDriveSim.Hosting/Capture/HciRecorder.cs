using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using iDriveSim.Transport.BlueZ;

[assembly: InternalsVisibleTo("iDriveSim.IntegrationTests")]

namespace iDriveSim.Hosting.Capture;

/// <summary>Passive, single-controller Linux HCI monitor. Use SshTarget="local" on Linux
/// or a pre-trusted, noninteractive OpenSSH target. Needs python3 (3.7+), BlueZ sysfs,
/// advisory flock and existing monitor socket permission; never elevates privileges.
/// The caller supplies a new local file in an existing directory. Raw HCI bytes are
/// sensitive. Status events contain only acquisition metadata, never packet contents.</summary>
public static class HciRecorder
{
    public static Task RunAsync(BlueZHostOptions options, string outputPath, long maxBytes,
        Action<string, string> status, CancellationToken stop) =>
        RecordAsync(options, outputPath, maxBytes, status, stop, HciCaptureProcess.Start,
            TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(5));

    internal static async Task RecordAsync(BlueZHostOptions options, string outputPath, long maxBytes,
        Action<string, string> status, CancellationToken stop, Func<BlueZHostOptions, string, IHciCaptureSource> start,
        TimeSpan startup, TimeSpan silence, TimeSpan shutdown)
    {
        status("starting", "HCI-Quelle angefordert; Adapterindex und Uhrabgleich noch unbestätigt.");
        var context = "Index und Uhrabgleich nicht bestätigt.";
        var lastConfirmed = "";
        var result = "unavailable";
        var reason = "Quelle nicht verfügbar.";
        MonitorSnoopFile? file = null;
        try
        {
            ArgumentNullException.ThrowIfNull(options);
            if (maxBytes < MonitorSnoopFile.HeaderSize) throw new InvalidDataException("Größenlimit kleiner als btsnoop-Header.");
            var address = options.AdapterAddress?.ToUpperInvariant();
            if (address is null || !Regex.IsMatch(address, @"\A[0-9A-F]{2}(?::[0-9A-F]{2}){5}\z"))
                throw new InvalidDataException("Keine eindeutige konfigurierte Adapteradresse.");
            stop.ThrowIfCancellationRequested();
            var localStart = DateTimeOffset.UtcNow;
            var timer = Stopwatch.StartNew();
            await using var source = start(options, address);
            using var lifetime = new CancellationTokenSource();
            using var stopDeadline = stop.Register(() => lifetime.CancelAfter(shutdown));
            using var frame = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            var control = SendControlAsync(source.Control, stop, lifetime.Token);
            try
            {
                var input = source.Output;
                var buffer = new byte[MonitorSnoopFile.RecordSize + MonitorSnoopFile.MaxPayload];
                frame.CancelAfter(startup);
                var kind = await TagAsync(input, buffer, frame.Token).ConfigureAwait(false);
                if (kind != 'H') throw new InvalidDataException("Monitor-Handschlag fehlt.");
                await CapturePipe.ReadAsync(input, buffer.AsMemory(0, 32), frame.Token).ConfigureAwait(false);
                var index = BinaryPrimitives.ReadUInt16BigEndian(buffer);
                if (index == ushort.MaxValue ||
                    !buffer.AsSpan(2, 6).SequenceEqual(Convert.FromHexString(address.Replace(":", ""))))
                    throw new InvalidDataException("Quelle bestätigt den konfigurierten Adapter nicht.");
                var hostStart = HostTime(buffer, 8);
                var elapsed = timer.Elapsed;
                var offset = hostStart - (localStart + elapsed / 2);
                var clockStep = (DateTimeOffset.UtcNow - (localStart + elapsed)).Duration();
                context = FormattableString.Invariant(
                    $"hci{index} ({address}); Host−lokal beim Start {offset.TotalMilliseconds:+0.000;-0.000;0} ms ±{(elapsed / 2 + clockStep).TotalMilliseconds + 0.001:F3} ms (Handschlag).");
                lastConfirmed = Iso(hostStart);
                file = new MonitorSnoopFile(outputPath, buffer.AsSpan(16, 16), index, maxBytes);
                status("recording", $"{context} Start Host-UTC {lastConfirmed}; Zeitmarken bei Empfang im Hostprozess, Queue-Latenz unbekannt. Keine verlässliche Kernel-Drop-Zählung: Ohne Verlustmeldung ist die Verlustzahl unbekannt.");
                var lastPulse = timer.Elapsed;
                while (true)
                {
                    var remaining = silence - (timer.Elapsed - lastPulse);
                    if (remaining <= TimeSpan.Zero)
                        throw new TimeoutException();
                    frame.CancelAfter(remaining);
                    kind = await TagAsync(input, buffer, frame.Token).ConfigureAwait(false);
                    if (kind == 'R')
                    {
                        await file.AppendAsync(input, buffer, frame.Token).ConfigureAwait(false);
                        continue;
                    }
                    if (kind is not ('B' or 'S'))
                        throw new InvalidDataException("Ungültige Monitor-Framemarkierung.");
                    await CapturePipe.ReadAsync(input, buffer.AsMemory(0, 8), frame.Token).ConfigureAwait(false);
                    lastConfirmed = Iso(HostTime(buffer, 0));
                    lastPulse = timer.Elapsed;
                    if (kind == 'S')
                    {
                        if (!stop.IsCancellationRequested) throw new InvalidDataException("Quelle ohne Stop-Anforderung beendet.");
                        result = "stopped";
                        reason = $"Stop vom Host bestätigt: {lastConfirmed}.";
                        break;
                    }
                }
            }
            finally
            {
                lifetime.Cancel();
                await control.WaitAsync(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or OperationCanceledException or TimeoutException
            or ArgumentException or UnauthorizedAccessException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            result = file is null ? "unavailable" : "partial";
            reason = ex switch
            {
                InvalidDataException data => data.Message, // Only our fixed protocol diagnostics.
                EndOfStreamException => "Quellenverlust: unerwartetes Ende des Monitorstroms.",
                OperationCanceledException when file is null && stop.IsCancellationRequested => "Vor bestätigter Aufnahme gestoppt.",
                OperationCanceledException or TimeoutException => "Timeout: Start, Quellenbestätigung oder Stop nicht rechtzeitig bestätigt.",
                PlatformNotSupportedException => "Lokales Monitorziel erfordert Linux.",
                ArgumentException => "Ungültige Quellen- oder Zieldateikonfiguration.",
                System.ComponentModel.Win32Exception => "SSH bzw. Python konnte nicht gestartet werden.",
                _ => "Monitor- oder Datei-E/A fehlgeschlagen (Datei muss neu sein)."
            };
        }
        finally
        {
            if (file is not null)
            {
                try
                {
                    using (file) file.VerifyStored();
                    reason += $" {file.Records} vollständige Records für diesen Index in der Datei geprüft.";
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    result = "partial";
                    reason += " Gespeicherte Datei nicht vollständig verifizierbar.";
                }
            }
        }
        if (result == "partial") reason += $" Lücke/Abbruch; letzte Quellenbestätigung {lastConfirmed}, keine Ergänzung fehlender Pakete.";
        status(result, $"{context} {reason}");
    }

    private static async ValueTask<char> TagAsync(Stream input, byte[] buffer, CancellationToken token)
    {
        await CapturePipe.ReadAsync(input, buffer.AsMemory(0, 1), token).ConfigureAwait(false);
        if (buffer[0] != 'E') return (char)buffer[0];
        await CapturePipe.ReadAsync(input, buffer.AsMemory(0, 1), token).ConfigureAwait(false);
        throw new InvalidDataException(buffer[0] switch
        {
            1 => "Konfigurierte Adresse bezeichnet keinen eindeutig nachweisbaren lokalen HCI-Adapter.",
            2 => "Adapter bereits durch einen Recorder belegt.",
            3 => "Monitor nicht verfügbar (Linux/sysfs, Socketberechtigung oder Quellen-E/A).",
            4 => "Adapteridentität nicht mehr bestätigt (Adapter entfernt, geschlossen oder Index neu vergeben).",
            5 => "Timeout der Client-Verbindung auf dem BlueZ-Host.",
            6 => "Abgeschnittenes oder ungültiges Kernel-Monitordatagramm.",
            7 => "Kernel meldet verlorene Monitordatagramme (Adapterzuordnung der Lücke unbekannt).",
            8 => "Monitorwarteschlange beim Stop nicht vollständig geleert.",
            9 => "Lokale Adapteridentität über sysfs bzw. HCIGETDEVINFO nicht verifizierbar.",
            10 => "Zugriff auf HCI_CHANNEL_MONITOR verweigert (CAP_NET_RAW erforderlich).",
            11 => "Exklusive Recordersperre auf dem sysfs-Verzeichnis nicht verfügbar.",
            _ => "Unbekannter Quellenfehler."
        });
    }

    private static DateTimeOffset HostTime(byte[] b, int offset)
    {
        var us = BinaryPrimitives.ReadUInt64BigEndian(b.AsSpan(offset));
        if (us > 253402300799999999UL) throw new InvalidDataException("Ungültige Hostzeit.");
        return DateTimeOffset.UnixEpoch.AddTicks((long)us * 10);
    }

    private static string Iso(DateTimeOffset t) => t.UtcDateTime.ToString("O", CultureInfo.InvariantCulture);

    private static async Task SendControlAsync(Stream pipe, CancellationToken stop, CancellationToken lifetime)
    {
        using var wake = CancellationTokenSource.CreateLinkedTokenSource(stop, lifetime);
        try
        {
            var pulse = new byte[] { (byte)'K' };
            while (!lifetime.IsCancellationRequested)
            {
                if (stop.IsCancellationRequested) pulse[0] = (byte)'Q';
                await pipe.WriteAsync(pulse, lifetime).ConfigureAwait(false);
                await pipe.FlushAsync(lifetime).ConfigureAwait(false);
                if (pulse[0] == 'Q') return;
                try { await Task.Delay(TimeSpan.FromSeconds(1), wake.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (wake.IsCancellationRequested) { }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (IOException) { /* Read side determines EOF vs. final acknowledged stop. */ }
    }
}
