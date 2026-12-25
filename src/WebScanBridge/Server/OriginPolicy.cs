using System.Net;

namespace WebScanBridge.Server;

internal sealed class OriginPolicy(IEnumerable<string> allowedOrigins)
{
    private readonly HashSet<string> _allowed = new(
        allowedOrigins.Select(Normalize).Where(o => o.Length > 0),
        StringComparer.OrdinalIgnoreCase);

    public bool IsAllowed(string origin)
    {
        if (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback)
            return true;

        return _allowed.Contains(Normalize(origin));
    }

    public static bool IsLoopbackHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        return IPAddress.TryParse(host.Trim('[', ']'), out var address) && IPAddress.IsLoopback(address);
    }

    private static string Normalize(string origin) => origin.Trim().TrimEnd('/');
}
