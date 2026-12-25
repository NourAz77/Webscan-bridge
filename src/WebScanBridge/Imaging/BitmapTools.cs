using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace WebScanBridge.Imaging;

internal static class BitmapTools
{
    public static Bitmap Decode(Stream stream)
    {
        using var image = Image.FromStream(stream);
        var copy = new Bitmap(image);
        copy.SetResolution(image.HorizontalResolution, image.VerticalResolution);
        return copy;
    }

    public static Bitmap Load(string path)
    {
        using var stream = File.OpenRead(path);
        return Decode(stream);
    }

    public static Bitmap ToRgb(Bitmap source)
    {
        var rgb = new Bitmap(source.Width, source.Height, PixelFormat.Format24bppRgb);
        rgb.SetResolution(source.HorizontalResolution, source.VerticalResolution);

        using var g = Graphics.FromImage(rgb);
        g.Clear(Color.White);
        g.DrawImage(source, 0, 0, source.Width, source.Height);
        return rgb;
    }

    public static void Desaturate(Bitmap bitmap, byte? threshold = null)
    {
        var area = new Rectangle(0, 0, bitmap.Width, bitmap.Height);
        var data = bitmap.LockBits(area, ImageLockMode.ReadWrite, PixelFormat.Format24bppRgb);

        try
        {
            var bytes = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);

            for (var row = 0; row < data.Height; row++)
            {
                var i = row * data.Stride;
                for (var x = 0; x < data.Width; x++, i += 3)
                {
                    var luma = (byte)((bytes[i] * 29 + bytes[i + 1] * 150 + bytes[i + 2] * 77) >> 8);
                    if (threshold is { } limit)
                        luma = luma < limit ? (byte)0 : (byte)255;

                    bytes[i] = bytes[i + 1] = bytes[i + 2] = luma;
                }
            }

            Marshal.Copy(bytes, 0, data.Scan0, bytes.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
    }
}
