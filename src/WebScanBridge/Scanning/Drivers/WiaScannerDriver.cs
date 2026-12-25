using Microsoft.Extensions.Logging;
using WebScanBridge.Imaging;
using Windows.Devices.Enumeration;
using Windows.Devices.Scanners;
using Windows.Foundation;
using Windows.Storage;

namespace WebScanBridge.Scanning.Drivers;

internal sealed class WiaScannerDriver(ILogger<WiaScannerDriver> log) : IScannerDriver
{
    private const int PaperEmpty = unchecked((int)0x80210003);

    public string Name => "wia";

    public async Task<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken ct)
    {
        var devices = await DeviceInformation.FindAllAsync(ImageScanner.GetDeviceSelector());
        var result = new List<ScannerDevice>();

        foreach (var device in devices)
        {
            ct.ThrowIfCancellationRequested();
            result.Add(new ScannerDevice(device.Id, device.Name, await ReadFeaturesAsync(device.Id)));
        }

        return result;
    }

    public async Task ScanAsync(string deviceId, ScanOptions options, Func<Bitmap, Task> onPage, CancellationToken ct)
    {
        var scanner = await ImageScanner.FromIdAsync(deviceId)
            ?? throw new ScanException(ErrorCodes.NotFound, "That WIA scanner isn't available anymore.");

        var source = PickSource(scanner, options.Source);
        Configure(scanner, source, options);

        var tempFolder = Path.Combine(Path.GetTempPath(), "webscan-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempFolder);

        try
        {
            var folder = await StorageFolder.GetFolderFromPathAsync(tempFolder);
            var result = await RunAsync(scanner.ScanFilesToFolderAsync(source, folder), ct);

            foreach (var file in result.ScannedFiles)
                await onPage(BitmapTools.Load(file.Path));
        }
        catch (Exception ex) when (ex.HResult == PaperEmpty)
        {
            throw new ScanException(ErrorCodes.NoPages, "The feeder is empty.");
        }
        finally
        {
            try
            {
                Directory.Delete(tempFolder, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                log.LogDebug(ex, "Could not clean up {Folder}", tempFolder);
            }
        }
    }

    private async Task<ScannerFeatures?> ReadFeaturesAsync(string deviceId)
    {
        try
        {
            var scanner = await ImageScanner.FromIdAsync(deviceId);
            var feeder = scanner.IsScanSourceSupported(ImageScannerScanSource.Feeder);

            return new ScannerFeatures(
                scanner.IsScanSourceSupported(ImageScannerScanSource.Flatbed),
                feeder,
                feeder && scanner.FeederConfiguration.CanScanDuplex);
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "Could not read the features of {Device}", deviceId);
            return null;
        }
    }

    private static ImageScannerScanSource PickSource(ImageScanner scanner, PaperSource wanted)
    {
        if (wanted == PaperSource.Auto)
            return scanner.DefaultScanSource;

        var source = wanted == PaperSource.Flatbed ? ImageScannerScanSource.Flatbed : ImageScannerScanSource.Feeder;
        if (!scanner.IsScanSourceSupported(source))
            throw new ScanException(ErrorCodes.InvalidRequest, $"This scanner has no {(wanted == PaperSource.Flatbed ? "flatbed" : "document feeder")}.");

        if (wanted == PaperSource.Duplex && !scanner.FeederConfiguration.CanScanDuplex)
            throw new ScanException(ErrorCodes.InvalidRequest, "This scanner can't scan both sides.");

        return source;
    }

    private static void Configure(ImageScanner scanner, ImageScannerScanSource source, ScanOptions options)
    {
        IImageScannerSourceConfiguration? config = source switch
        {
            ImageScannerScanSource.Flatbed => scanner.FlatbedConfiguration,
            ImageScannerScanSource.Feeder => scanner.FeederConfiguration,
            _ => null,
        };

        if (config is null)
        {
            if (source == ImageScannerScanSource.AutoConfigured && scanner.AutoConfiguration.IsFormatSupported(ImageScannerFormat.Png))
                scanner.AutoConfiguration.Format = ImageScannerFormat.Png;
            return;
        }

        var mode = options.ColorMode switch
        {
            ColorMode.Gray => ImageScannerColorMode.Grayscale,
            ColorMode.BlackWhite => ImageScannerColorMode.Monochrome,
            _ => ImageScannerColorMode.Color,
        };

        if (config.IsColorModeSupported(mode))
            config.ColorMode = mode;

        config.DesiredResolution = new ImageScannerResolution { DpiX = options.Dpi, DpiY = options.Dpi };

        if (config.IsFormatSupported(ImageScannerFormat.Png))
            config.Format = ImageScannerFormat.Png;

        if (config is ImageScannerFeederConfiguration feeder)
        {
            feeder.Duplex = options.Source == PaperSource.Duplex;
            feeder.MaxNumberOfPages = (uint)options.MaxPages;
        }
    }

    private static Task<ImageScannerScanResult> RunAsync(
        IAsyncOperationWithProgress<ImageScannerScanResult, uint> operation, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<ImageScannerScanResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var registration = ct.Register(operation.Cancel);

        operation.Completed = (op, status) =>
        {
            registration.Dispose();
            try
            {
                switch (status)
                {
                    case AsyncStatus.Completed:
                        tcs.TrySetResult(op.GetResults());
                        break;
                    case AsyncStatus.Canceled:
                        tcs.TrySetCanceled(ct);
                        break;
                    default:
                        tcs.TrySetException(op.ErrorCode ?? new ScanException(ErrorCodes.DriverError, "The WIA scan failed."));
                        break;
                }
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        };

        return tcs.Task;
    }
}
