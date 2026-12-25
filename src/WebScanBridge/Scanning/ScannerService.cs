using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebScanBridge.Common;
using WebScanBridge.Imaging;

namespace WebScanBridge.Scanning;

public sealed class ScannerService(
    IEnumerable<IScannerDriver> drivers,
    IOptionsMonitor<BridgeOptions> options,
    ILogger<ScannerService> log)
{
    private readonly IReadOnlyList<IScannerDriver> _drivers = drivers.ToList();
    private readonly SemaphoreSlim _busy = new(1, 1);

    public async Task<IReadOnlyList<ScannerInfo>> ListAsync(CancellationToken ct)
    {
        var results = await Task.WhenAll(_drivers.Select(d => ListSafeAsync(d, ct)));
        return results.SelectMany(r => r).ToList();
    }

    public async Task<ScanSummary> ScanAsync(string scannerId, ScanOptions scan, Func<ScannedPage, Task> onPage,
        CancellationToken ct)
    {
        scan.Validate();
        var (driver, deviceId) = Resolve(scannerId);

        if (!await _busy.WaitAsync(0, ct))
            throw new ScanException(ErrorCodes.Busy, "Another scan is already running.");

        try
        {
            var settings = options.CurrentValue;
            var pdf = scan.Pdf ? new PdfBuilder() : null;
            string? folder = null;
            var count = 0;

            log.LogInformation("Scanning with {Scanner} at {Dpi} dpi, {Color}, source {Source}",
                scannerId, scan.Dpi, scan.ColorMode, scan.Source);

            await driver.ScanAsync(deviceId, scan, async bitmap =>
            {
                using (bitmap)
                {
                    count++;
                    var page = ImageEncoder.Encode(bitmap, count, scan);

                    if (settings.SaveScans)
                    {
                        folder ??= CreateScanFolder(settings.ResolvedScansFolder);
                        await File.WriteAllBytesAsync(Path.Combine(folder, $"page-{count:000}.{page.Extension}"), page.Data, ct);
                    }

                    pdf?.AddPage(
                        page.Format == OutputFormat.Jpeg ? page.Data : ImageEncoder.ToJpeg(bitmap, scan.Quality),
                        page.Width, page.Height, page.Dpi);

                    await onPage(page);
                }
            }, ct);

            if (count == 0)
                throw new ScanException(ErrorCodes.NoPages, "The scanner didn't return any pages. Is the paper loaded?");

            var pdfBytes = pdf?.Build();
            if (pdfBytes is not null && folder is not null)
                await File.WriteAllBytesAsync(Path.Combine(folder, "scan.pdf"), pdfBytes, ct);

            log.LogInformation("Scan finished with {Count} page(s)", count);
            return new ScanSummary(count, pdfBytes, folder);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw new ScanException(ErrorCodes.Cancelled, "The scan was cancelled.");
        }
        finally
        {
            _busy.Release();
        }
    }

    private async Task<IEnumerable<ScannerInfo>> ListSafeAsync(IScannerDriver driver, CancellationToken ct)
    {
        try
        {
            var devices = await driver.ListAsync(ct);
            return devices.Select(d => new ScannerInfo($"{driver.Name}:{d.DeviceId}", d.Name, driver.Name, d.Features));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            log.LogWarning(ex, "Could not list {Driver} scanners", driver.Name);
            return [];
        }
    }

    private (IScannerDriver Driver, string DeviceId) Resolve(string scannerId)
    {
        var separator = scannerId.IndexOf(':');
        var driver = separator > 0
            ? _drivers.FirstOrDefault(d => d.Name.Equals(scannerId[..separator], StringComparison.OrdinalIgnoreCase))
            : null;

        if (driver is null)
            throw new ScanException(ErrorCodes.NotFound, $"Unknown scanner '{scannerId}'.");

        return (driver, scannerId[(separator + 1)..]);
    }

    private static string CreateScanFolder(string root)
    {
        var folder = Path.Combine(root, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
        for (var i = 2; Directory.Exists(folder); i++)
            folder = Path.Combine(root, $"{DateTime.Now:yyyy-MM-dd_HH-mm-ss}_{i}");

        Directory.CreateDirectory(folder);
        return folder;
    }
}
