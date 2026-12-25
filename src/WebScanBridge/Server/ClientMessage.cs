using WebScanBridge.Scanning;

namespace WebScanBridge.Server;

internal sealed class ClientMessage
{
    public string? Id { get; set; }

    public string? Type { get; set; }

    public string? ScannerId { get; set; }

    public ScanOptions? Options { get; set; }
}
