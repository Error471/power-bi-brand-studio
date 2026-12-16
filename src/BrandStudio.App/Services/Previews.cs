using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using BrandStudio.Core.ImageEngine;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;

namespace BrandStudio.App.Services;

/// <summary>
/// Miniaturas de imágenes para la interfaz. Los SVG se validan con <see cref="SvgSanitizer"/> (sin scripts ni referencias externas)
/// y se dibujan localmente con SharpVectors; el resto de formatos usa el decodificador del núcleo.
/// </summary>
public static class Previews
{
    public static BitmapSource? Thumbnail(byte[] data, int size)
    {
        try
        {
            var bmp = ImageInspector.DetectFormat(data) == ImageFormat.Svg ? SvgThumbnail(data, size) : LogoComposer.Thumbnail(data, size);
            if (bmp is { IsFrozen: false, CanFreeze: true }) bmp.Freeze();
            return bmp;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null; // imagen no representable: la interfaz muestra el marcador vacío
        }
    }

    /// <summary>Píxeles RGBA de una imagen (los SVG se rasterizan localmente) para el análisis de colores.</summary>
    public static (byte[] Rgba, int Width, int Height) GetRgba(byte[] data, int maxSize)
    {
        if (ImageInspector.DetectFormat(data) != ImageFormat.Svg) return ImageInspector.GetRgba(data, maxSize);
        var bmp = SvgThumbnail(data, maxSize) ?? throw new InvalidDataException("El SVG no contiene elementos visibles.");
        var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
        int w = conv.PixelWidth, h = conv.PixelHeight;
        var px = new byte[w * h * 4];
        conv.CopyPixels(px, w * 4, 0);
        for (var i = 0; i < px.Length; i += 4)
        {
            (px[i], px[i + 2]) = (px[i + 2], px[i]); // BGRA → RGBA
            var a = px[i + 3];
            if (a is > 0 and < 255) // des-premultiplicar
                for (var k = 0; k < 3; k++) px[i + k] = (byte)Math.Min(255, px[i + k] * 255 / a);
        }
        return (px, w, h);
    }

    private static BitmapSource? SvgThumbnail(byte[] svg, int size)
    {
        SvgSanitizer.EnsureSafe(svg);
        var settings = new WpfDrawingSettings { IncludeRuntime = false, TextAsGeometry = false, OptimizePath = true, EnsureViewboxSize = true };
        using var reader = new FileSvgReader(settings) { SaveXaml = false, SaveZaml = false };
        using var ms = new MemoryStream(svg);
        var drawing = reader.Read(ms);
        if (drawing == null) return null;
        var b = drawing.Bounds;
        if (b.IsEmpty || b.Width <= 0 || b.Height <= 0) return null;
        var scale = Math.Min(size / b.Width, size / b.Height);
        int w = Math.Max(1, (int)Math.Round(b.Width * scale)), h = Math.Max(1, (int)Math.Round(b.Height * scale));
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            dc.PushTransform(new TranslateTransform(-b.X, -b.Y));
            dc.DrawDrawing(drawing);
        }
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(visual);
        return rtb;
    }
}
