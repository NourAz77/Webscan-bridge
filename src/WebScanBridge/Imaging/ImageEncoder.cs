using System.Drawing.Imaging;
using WebScanBridge.Scanning;

namespace WebScanBridge.Imaging;

internal static class ImageEncoder
{
    private static readonly ImageCodecInfo JpegCodec =
        ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

    public static ScannedPage Encode(Bitmap bitmap, int index, ScanOptions options)
    {
        var data = options.Format == OutputFormat.Png ? ToPng(bitmap) : ToJpeg(bitmap, options.Quality);
        return new ScannedPage(index, bitmap.Width, bitmap.Height, DpiOf(bitmap, options.Dpi), options.Format, data);
    }

    public static byte[] ToPng(Bitmap bitmap)
    {
        using var output = new MemoryStream();
        bitmap.Save(output, ImageFormat.Png);
        return output.ToArray();
    }

    public static byte[] ToJpeg(Bitmap bitmap, int quality)
    {
        using var output = new MemoryStream();
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);

        if (bitmap.PixelFormat == PixelFormat.Format24bppRgb)
        {
            bitmap.Save(output, JpegCodec, parameters);
        }
        else
        {
            using var rgb = BitmapTools.ToRgb(bitmap);
            rgb.Save(output, JpegCodec, parameters);
        }

        return output.ToArray();
    }

    private static int DpiOf(Bitmap bitmap, int requested)
    {
        var dpi = (int)Math.Round(bitmap.HorizontalResolution);
        return dpi <= 1 || (dpi == 96 && requested != 96) ? requested : dpi;
    }
}
