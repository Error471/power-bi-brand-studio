using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace BrandStudio.Tests.Support;

/// <summary>Generación y lectura de imágenes sintéticas (WIC/WPF, sin archivos externos).</summary>
public static class TestImages
{
    public delegate (byte R, byte G, byte B, byte A) PixelFn(int x, int y);

    public static BitmapSource Bitmap(int w, int h, PixelFn px)
    {
        var buf = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var (r, g, b, a) = px(x, y);
                var i = (y * w + x) * 4;
                buf[i] = b; buf[i + 1] = g; buf[i + 2] = r; buf[i + 3] = a;
            }
        var bmp = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, buf, w * 4);
        bmp.Freeze();
        return bmp;
    }

    private static byte[] Encode(BitmapEncoder enc, BitmapSource src)
    {
        enc.Frames.Add(BitmapFrame.Create(src));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    public static byte[] Png(int w, int h, PixelFn px) => Encode(new PngBitmapEncoder(), Bitmap(w, h, px));

    public static byte[] SolidPng(int w, int h, byte r, byte g, byte b, byte a = 255) => Png(w, h, (_, _) => (r, g, b, a));

    public static byte[] Jpeg(int w, int h) => Encode(new JpegBitmapEncoder(), Bitmap(w, h, (_, _) => (200, 30, 30, 255)));
    public static byte[] Bmp(int w, int h) => Encode(new BmpBitmapEncoder(), Bitmap(w, h, (_, _) => (20, 30, 200, 255)));
    public static byte[] Gif(int w, int h) => Encode(new GifBitmapEncoder(), Bitmap(w, h, (_, _) => (20, 200, 30, 255)));

    /// <summary>Decodifica una imagen a BGRA32.</summary>
    public static (byte[] Bgra, int Width, int Height) DecodeBgra(byte[] data)
    {
        var dec = BitmapDecoder.Create(new MemoryStream(data), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var conv = new FormatConvertedBitmap(dec.Frames[0], PixelFormats.Bgra32, null, 0);
        var w = conv.PixelWidth; var h = conv.PixelHeight;
        var px = new byte[w * h * 4];
        conv.CopyPixels(px, w * 4, 0);
        return (px, w, h);
    }

    /// <summary>Caja envolvente de los píxeles con alfa por encima del umbral.</summary>
    public static (int X0, int Y0, int X1, int Y1)? OpaqueBounds(byte[] bgra, int w, int h, byte threshold = 128)
    {
        int x0 = int.MaxValue, y0 = int.MaxValue, x1 = -1, y1 = -1;
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (bgra[(y * w + x) * 4 + 3] >= threshold)
                {
                    x0 = Math.Min(x0, x); y0 = Math.Min(y0, y); x1 = Math.Max(x1, x); y1 = Math.Max(y1, y);
                }
        return x1 < 0 ? null : (x0, y0, x1, y1);
    }

    public static byte AlphaAt(byte[] bgra, int w, int x, int y) => bgra[(y * w + x) * 4 + 3];
}
