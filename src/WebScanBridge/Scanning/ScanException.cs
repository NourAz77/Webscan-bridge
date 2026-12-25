namespace WebScanBridge.Scanning;

public static class ErrorCodes
{
    public const string InvalidRequest = "invalidRequest";
    public const string NotFound = "scannerNotFound";
    public const string Busy = "busy";
    public const string NoPages = "noPages";
    public const string Cancelled = "cancelled";
    public const string DriverError = "driverError";
}

public sealed class ScanException(string code, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public string Code { get; } = code;
}
