using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using iDriveSim.Core.Diagnostics;
using iDriveSim.Transport.BlueZ;

namespace iDriveSim.Hosting;

public sealed class EnvironmentDoctor
{
    private readonly BlueZTransportDoctor _blueZ = new();

    public async Task<DoctorReport> RunAsync(CancellationToken cancellationToken = default)
    {
        var report = new DoctorReport();

        report.Add(new DoctorFinding(
            "host.os",
            DoctorSeverity.Ok,
            "Runtime",
            $"{RuntimeInformation.OSDescription} / {RuntimeInformation.FrameworkDescription}"));

        report.Add(new DoctorFinding(
            "host.virt",
            DoctorSeverity.Info,
            "Virtualization hint",
            DetectVirtHint()));

        try
        {
            var ips = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                .Select(a => a.Address.ToString())
                .Distinct()
                .ToList();
            report.Add(new DoctorFinding(
                "host.ipv4",
                ips.Count > 0 ? DoctorSeverity.Ok : DoctorSeverity.Warning,
                "IPv4 addresses",
                ips.Count > 0 ? string.Join(", ", ips) : "none"));
        }
        catch (Exception ex)
        {
            report.Add(new DoctorFinding("host.ipv4", DoctorSeverity.Warning, "IPv4 probe failed", ex.Message));
        }

        var usb = Directory.Exists("/dev/bus/usb");
        report.Add(new DoctorFinding(
            "usb.bus",
            usb ? DoctorSeverity.Ok : DoctorSeverity.Warning,
            "USB device nodes",
            usb ? "/dev/bus/usb present" : "no /dev/bus/usb",
            usb ? null : "Enable USB passthrough into the container"));

        report.Add(new DoctorFinding(
            "ui.port",
            DoctorSeverity.Info,
            "Planned Web UI / API port",
            "38304 (BMW) — UI deferred; API may bind later",
            null));

        await _blueZ.ProbeAsync(report, cancellationToken).ConfigureAwait(false);
        return report;
    }

    private static string DetectVirtHint()
    {
        try
        {
            if (File.Exists("/.dockerenv"))
            {
                return "Docker-like (.dockerenv)";
            }

            if (File.Exists("/proc/1/environ"))
            {
                // May be unreadable inside unprivileged LXC.
                var env = File.ReadAllText("/proc/1/environ");
                if (env.Contains("lxc", StringComparison.OrdinalIgnoreCase))
                {
                    return "Likely LXC container";
                }
            }
        }
        catch (UnauthorizedAccessException)
        {
            return "container/VM likely ( /proc/1/environ unreadable )";
        }
        catch (IOException)
        {
            return "virt probe inconclusive";
        }

        return File.Exists("/proc/vz") ? "OpenVZ-like" : "Unknown / bare / other";
    }
}
