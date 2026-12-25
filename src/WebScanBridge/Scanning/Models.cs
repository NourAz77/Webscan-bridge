namespace WebScanBridge.Scanning;

public sealed record ScannerFeatures(bool Flatbed, bool Feeder, bool Duplex);

public sealed record ScannerDevice(string DeviceId, string Name, ScannerFeatures? Features);

public sealed record ScannerInfo(string Id, string Name, string Driver, ScannerFeatures? Features);

public sealed record ScannedPage(int Index, int Width, int Height, int Dpi, OutputFormat Format, byte[] Data)
{
    public string MimeType => Format == OutputFormat.Png ? "image/png" : "image/jpeg";

    public string Extension => Format == OutputFormat.Png ? "png" : "jpg";
}

public sealed record ScanSummary(int PageCount, byte[]? Pdf, string? SavedTo);
