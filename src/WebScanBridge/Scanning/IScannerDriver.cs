namespace WebScanBridge.Scanning;

public interface IScannerDriver
{
    string Name { get; }

    Task<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken ct);

    Task ScanAsync(string deviceId, ScanOptions options, Func<Bitmap, Task> onPage, CancellationToken ct);
}
