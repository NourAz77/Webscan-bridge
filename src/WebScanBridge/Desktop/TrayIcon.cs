using System.Drawing.Drawing2D;

namespace WebScanBridge.Desktop;

internal static class TrayIcon
{
    public static Icon Create()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bitmap))
        using (var shape = RoundedRectangle(new Rectangle(1, 1, 30, 30), 7))
        using (var body = new LinearGradientBrush(new Rectangle(0, 0, 32, 32), Color.FromArgb(124, 58, 237), Color.FromArgb(219, 39, 119), 45f))
        using (var paper = new SolidBrush(Color.White))
        using (var beam = new SolidBrush(Color.FromArgb(244, 114, 182)))
        using (var text = new SolidBrush(Color.FromArgb(124, 58, 237)))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPath(body, shape);
            g.FillRectangle(paper, 9, 6, 14, 18);
            g.FillRectangle(beam, 5, 15, 22, 3);
            g.FillRectangle(text, 12, 9, 8, 2);
            g.FillRectangle(text, 12, 20, 6, 2);
        }

        return Icon.FromHandle(bitmap.GetHicon());
    }

    private static GraphicsPath RoundedRectangle(Rectangle bounds, int radius)
    {
        var diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
