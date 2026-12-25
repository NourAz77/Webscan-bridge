using System.Globalization;
using System.Text;

namespace WebScanBridge.Imaging;

internal sealed class PdfBuilder
{
    private readonly List<(byte[] Jpeg, int Width, int Height, int Dpi)> _pages = [];

    public int PageCount => _pages.Count;

    public void AddPage(byte[] jpeg, int width, int height, int dpi) => _pages.Add((jpeg, width, height, dpi));

    public byte[] Build()
    {
        using var output = new MemoryStream();
        var offsets = new List<long>();

        void Begin(int id)
        {
            offsets.Add(output.Position);
            Text($"{id} 0 obj\n");
        }

        void Text(string value)
        {
            var bytes = Encoding.ASCII.GetBytes(value);
            output.Write(bytes, 0, bytes.Length);
        }

        Text("%PDF-1.4\n");
        output.Write([0x25, 0xE2, 0xE3, 0xCF, 0xD3, 0x0A]);

        var kids = string.Join(" ", _pages.Select((_, i) => $"{PageId(i)} 0 R"));

        Begin(1);
        Text("<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        Begin(2);
        Text($"<< /Type /Pages /Kids [{kids}] /Count {_pages.Count} >>\nendobj\n");

        for (var i = 0; i < _pages.Count; i++)
        {
            var (jpeg, width, height, dpi) = _pages[i];
            var pageId = PageId(i);
            var w = Points(width, dpi);
            var h = Points(height, dpi);
            var content = $"q {w} 0 0 {h} 0 0 cm /Im0 Do Q";

            Begin(pageId);
            Text($"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] " +
                 $"/Resources << /XObject << /Im0 {pageId + 2} 0 R >> >> /Contents {pageId + 1} 0 R >>\nendobj\n");

            Begin(pageId + 1);
            Text($"<< /Length {content.Length} >>\nstream\n{content}\nendstream\nendobj\n");

            Begin(pageId + 2);
            Text($"<< /Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceRGB " +
                 $"/BitsPerComponent 8 /Filter /DCTDecode /Length {jpeg.Length} >>\nstream\n");
            output.Write(jpeg);
            Text("\nendstream\nendobj\n");
        }

        var xref = output.Position;
        Text($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
        foreach (var offset in offsets)
            Text($"{offset:0000000000} 00000 n \n");

        Text($"trailer\n<< /Size {offsets.Count + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    private static int PageId(int index) => 3 + index * 3;

    private static string Points(int pixels, int dpi) =>
        (pixels * 72.0 / dpi).ToString("0.##", CultureInfo.InvariantCulture);
}
