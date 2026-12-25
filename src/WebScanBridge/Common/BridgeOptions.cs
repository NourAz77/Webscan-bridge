namespace WebScanBridge.Common;

public sealed class BridgeOptions
{
    public const string Section = "Bridge";

    public int Port { get; set; } = 17890;

    public string[] AllowedOrigins { get; set; } = [];

    public bool SaveScans { get; set; }

    public string? ScansFolder { get; set; }

    public bool VirtualScanner { get; set; } = true;

    public string ResolvedScansFolder => string.IsNullOrWhiteSpace(ScansFolder)
        ? AppPaths.DefaultScansFolder
        : Environment.ExpandEnvironmentVariables(ScansFolder);
}
