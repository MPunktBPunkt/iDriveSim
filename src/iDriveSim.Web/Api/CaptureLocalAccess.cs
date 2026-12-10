using System.Net;

namespace iDriveSim.Web.Api;

/// <summary>Capture routes accept only a loopback browser on this host. Proxy headers fail closed.</summary>
public static class CaptureLocalAccess
{
    private static readonly string[] ProxyHeaders =
    [
        "Forwarded", "X-Forwarded-For", "X-Forwarded-Host", "X-Forwarded-Proto", "X-Original-For"
    ];

    public static bool IsAllowed(HttpContext context)
    {
        var request = context.Request;
        if (!IsLoopback(context.Connection.RemoteIpAddress) || !IsLocalHost(request.Host))
        {
            return false;
        }

        if (ProxyHeaders.Any(name => request.Headers.ContainsKey(name)))
        {
            return false;
        }

        if (request.Headers.TryGetValue("Sec-Fetch-Site", out var site)
            && !string.Equals(site.ToString(), "same-origin", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(site.ToString(), "none", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!request.Headers.TryGetValue("Origin", out var origin) || string.IsNullOrEmpty(origin))
        {
            return true;
        }

        var originText = origin.ToString();
        if (string.Equals(originText, "null", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!Uri.TryCreate(originText, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var host = request.Host.Host;
        var port = request.Host.Port ?? (request.Scheme == "https" ? 443 : 80);
        return string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase)
            && uri.Port == port
            && string.Equals(uri.Scheme, request.Scheme, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsLoopback(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return IPAddress.IsLoopback(address);
    }

    private static bool IsLocalHost(HostString host)
    {
        if (!host.HasValue)
        {
            return false;
        }

        if (string.Equals(host.Host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return IPAddress.TryParse(host.Host, out var address) && IsLoopback(address);
    }
}
