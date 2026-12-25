namespace WebScanBridge.Scanning;

public enum ColorMode
{
    Color,
    Gray,
    BlackWhite,
}

public enum PaperSource
{
    Auto,
    Flatbed,
    Feeder,
    Duplex,
}

public enum OutputFormat
{
    Jpeg,
    Png,
}

public sealed class ScanOptions
{
    public int Dpi { get; set; } = 200;

    public ColorMode ColorMode { get; set; } = ColorMode.Color;

    public PaperSource Source { get; set; } = PaperSource.Auto;

    public OutputFormat Format { get; set; } = OutputFormat.Jpeg;

    public int Quality { get; set; } = 85;

    public int MaxPages { get; set; }

    public bool Pdf { get; set; }

    public bool ShowDriverUi { get; set; }

    public void Validate()
    {
        if (Dpi is < 50 or > 1200)
            throw new ScanException(ErrorCodes.InvalidRequest, "dpi must be between 50 and 1200.");

        if (Quality is < 10 or > 100)
            throw new ScanException(ErrorCodes.InvalidRequest, "quality must be between 10 and 100.");

        if (MaxPages < 0)
            throw new ScanException(ErrorCodes.InvalidRequest, "maxPages can't be negative.");
    }
}
