namespace WebScanBridge.Scanning.Drivers;

internal sealed class VirtualScannerDriver : IScannerDriver
{
    private const string DeviceId = "test-pages";
    private const int MaxDpi = 300;
    private static readonly TimeSpan PageDelay = TimeSpan.FromMilliseconds(350);

    public string Name => "virtual";

    public Task<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<ScannerDevice>>(
        [
            new ScannerDevice(DeviceId, "Virtual Scanner (test pages)", new ScannerFeatures(true, true, true)),
        ]);

    public async Task ScanAsync(string deviceId, ScanOptions options, Func<Bitmap, Task> onPage, CancellationToken ct)
    {
        if (deviceId != DeviceId)
            throw new ScanException(ErrorCodes.NotFound, $"Unknown virtual scanner '{deviceId}'.");

        var sheets = options.Source is PaperSource.Feeder or PaperSource.Duplex ? 3 : 1;
        var sides = options.Source == PaperSource.Duplex ? 2 : 1;
        var total = sheets * sides;
        if (options.MaxPages > 0)
            total = Math.Min(total, options.MaxPages);

        var dpi = Math.Min(options.Dpi, MaxDpi);

        for (var page = 1; page <= total; page++)
        {
            await Task.Delay(PageDelay, ct);

            var side = sides == 1 ? null : page % 2 == 1 ? "front" : "back";
            await onPage(TestPage.Render(page, total, dpi, options.ColorMode, side));
        }
    }
}
