using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using NTwain;
using NTwain.Data;
using WebScanBridge.Imaging;

namespace WebScanBridge.Scanning.Drivers;

internal sealed class TwainScannerDriver(ILogger<TwainScannerDriver> log) : IScannerDriver, IDisposable
{
    private readonly object _sync = new();
    private TwainSession? _session;
    private bool _unavailable;

    public string Name => "twain";

    public Task<IReadOnlyList<ScannerDevice>> ListAsync(CancellationToken ct) => Task.Run<IReadOnlyList<ScannerDevice>>(() =>
    {
        var session = TryGetSession();
        if (session is null)
            return [];

        return session.GetSources()
            .Where(s => !s.Name.StartsWith("WIA-", StringComparison.OrdinalIgnoreCase))
            .Select(s => new ScannerDevice(s.Name, s.Name, null))
            .ToList();
    }, ct);

    public async Task ScanAsync(string deviceId, ScanOptions options, Func<Bitmap, Task> onPage, CancellationToken ct)
    {
        var session = TryGetSession()
            ?? throw new ScanException(ErrorCodes.DriverError, "TWAIN isn't available on this machine.");

        var source = session.GetSources().FirstOrDefault(s => s.Name == deviceId)
            ?? throw new ScanException(ErrorCodes.NotFound, $"TWAIN scanner '{deviceId}' was not found.");

        var rc = source.Open();
        if (rc != ReturnCode.Success)
            throw new ScanException(ErrorCodes.DriverError, $"Could not open '{deviceId}' ({rc}). Is it plugged in?");

        var pages = Channel.CreateUnbounded<Bitmap>();

        void OnTransferred(object? sender, DataTransferredEventArgs e)
        {
            if (e.NativeData == IntPtr.Zero)
                return;

            try
            {
                using var stream = e.GetNativeImageStream();
                pages.Writer.TryWrite(BitmapTools.Decode(stream));
            }
            catch (Exception ex)
            {
                pages.Writer.TryComplete(ex);
            }
        }

        void OnTransferError(object? sender, TransferErrorEventArgs e) =>
            pages.Writer.TryComplete(e.Exception ?? new ScanException(ErrorCodes.DriverError, $"The scanner reported an error ({e.ReturnCode})."));

        void OnSourceDisabled(object? sender, EventArgs e) => pages.Writer.TryComplete();

        session.DataTransferred += OnTransferred;
        session.TransferError += OnTransferError;
        session.SourceDisabled += OnSourceDisabled;

        try
        {
            Configure(source, options);

            var mode = options.ShowDriverUi ? SourceEnableMode.ShowUI : SourceEnableMode.NoUI;
            rc = source.Enable(mode, false, IntPtr.Zero);
            if (rc != ReturnCode.Success)
                throw new ScanException(ErrorCodes.DriverError, $"The scanner refused to start ({rc}).");

            await foreach (var page in pages.Reader.ReadAllAsync(ct))
                await onPage(page);
        }
        finally
        {
            session.DataTransferred -= OnTransferred;
            session.TransferError -= OnTransferError;
            session.SourceDisabled -= OnSourceDisabled;

            if (session.IsSourceEnabled)
                session.ForceStepDown(4);

            source.Close();

            while (pages.Reader.TryRead(out var leftover))
                leftover.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _session?.Close();
            _session = null;
        }
    }

    private TwainSession? TryGetSession()
    {
        lock (_sync)
        {
            if (_session is not null || _unavailable)
                return _session;

            try
            {
                var appId = TWIdentity.Create(DataGroups.Image, new Version(0, 1),
                    "WebScan Bridge", "WebScan Bridge", "WebScan Bridge", "Scan from the browser");

                var session = new TwainSession(appId);
                var rc = session.Open();
                if (rc != ReturnCode.Success)
                {
                    log.LogWarning("The TWAIN source manager didn't open ({Code})", rc);
                    return null;
                }

                _session = session;
            }
            catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
            {
                log.LogWarning("TWAIN isn't available on this machine: {Message}", ex.Message);
                _unavailable = true;
            }

            return _session;
        }
    }

    private void Configure(DataSource source, ScanOptions options)
    {
        var caps = source.Capabilities;
        var useFeeder = options.Source is PaperSource.Feeder or PaperSource.Duplex;
        var pixelType = options.ColorMode switch
        {
            ColorMode.Gray => PixelType.Gray,
            ColorMode.BlackWhite => PixelType.BlackWhite,
            _ => PixelType.RGB,
        };

        Apply("pixel type", () => caps.ICapPixelType.SetValue(pixelType));
        Apply("horizontal resolution", () => caps.ICapXResolution.SetValue(options.Dpi));
        Apply("vertical resolution", () => caps.ICapYResolution.SetValue(options.Dpi));

        if (options.Source != PaperSource.Auto)
            Apply("feeder", () => caps.CapFeederEnabled.SetValue(useFeeder ? BoolType.True : BoolType.False));

        if (useFeeder)
            Apply("auto feed", () => caps.CapAutoFeed.SetValue(BoolType.True));

        Apply("duplex", () => caps.CapDuplexEnabled.SetValue(options.Source == PaperSource.Duplex ? BoolType.True : BoolType.False));
        Apply("page count", () => caps.CapXferCount.SetValue(options.MaxPages > 0 ? options.MaxPages : -1));
    }

    private void Apply(string setting, Func<ReturnCode> set)
    {
        try
        {
            var rc = set();
            if (rc != ReturnCode.Success)
                log.LogDebug("Scanner ignored {Setting} ({Code})", setting, rc);
        }
        catch (Exception ex)
        {
            log.LogDebug(ex, "Scanner doesn't support {Setting}", setting);
        }
    }
}
