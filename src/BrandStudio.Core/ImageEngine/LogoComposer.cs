using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using BrandStudio.Core.Common;

namespace BrandStudio.Core.ImageEngine;

public enum LogoFitMode
{
    /// <summary>Ajuste proporcional centrado dentro del espacio original (por defecto, nunca deforma).</summary>
    FitCentered,
    /// <summary>Ajustar al ancho del espacio (puede dejar márgenes verticales).</summary>
    FitWidth,
    /// <summary>Ajustar al alto del espacio (puede dejar márgenes horizontales).</summary>
    FitHeight,
    /// <summary>Mantener el tamaño de la nueva imagen (centrada, reduciendo solo si no cabe).</summary>
    KeepOriginalSize,
}

public sealed class LogoPlacementOptions
{
    public LogoFitMode Fit { get; set; } = LogoFitMode.FitCentered;
    /// <summary>Margen transparente en porcentaje del lado menor (0-40).</summary>
    public double MarginPercent { get; set; }
    /// <summary>Mantener posición y dimensiones originales del visual (no se tocan las coordenadas).</summary>
    public bool KeepVisualGeometry { get; set; } = true;
    public double? X { get; set; }
    public double? Y { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
}

/// <summary>
/// Compone el nuevo logotipo dentro del lienzo del recurso original conservando la relación de aspecto y la transparencia.
/// Así el visual que lo muestra mantiene su geometría y el logotipo nunca se deforma, sea cual sea el modo de escalado del visual.
/// </summary>
public static class LogoComposer
{
    /// <summary>Compone una imagen rasterizada (PNG con alfa) de tamaño <paramref name="canvasW"/>×<paramref name="canvasH"/>.</summary>
    public static byte[] ComposeRaster(byte[] newLogo, int canvasW, int canvasH, LogoPlacementOptions options)
    {
        canvasW = Math.Clamp(canvasW, 8, 4096);
        canvasH = Math.Clamp(canvasH, 8, 4096);
        // Lienzo con mayor resolución si el original es pequeño (mejor nitidez al escalar en Power BI)
        var upscale = Math.Max(1, Math.Min(4, (int)Math.Floor(1024.0 / Math.Max(canvasW, canvasH))));
        var cw = canvasW * upscale; var ch = canvasH * upscale;
        var src = ImageInspector.Decode(newLogo);
        var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var margin = Math.Clamp(options.MarginPercent, 0, 40) / 100.0 * Math.Min(cw, ch);
        var availW = Math.Max(1, cw - 2 * margin); var availH = Math.Max(1, ch - 2 * margin);
        var scale = options.Fit switch
        {
            LogoFitMode.FitWidth => availW / conv.PixelWidth,
            LogoFitMode.FitHeight => availH / conv.PixelHeight,
            LogoFitMode.KeepOriginalSize => Math.Min(1.0, Math.Min(availW / conv.PixelWidth, availH / conv.PixelHeight)),
            _ => Math.Min(availW / conv.PixelWidth, availH / conv.PixelHeight),
        };
        // Nunca exceder el lienzo, aunque el modo sea ajustar al ancho/alto
        scale = Math.Min(scale, Math.Min(availW / conv.PixelWidth, availH / conv.PixelHeight));
        var tw = Math.Max(1, (int)Math.Round(conv.PixelWidth * scale));
        var th = Math.Max(1, (int)Math.Round(conv.PixelHeight * scale));
        BitmapSource scaled = (tw == conv.PixelWidth && th == conv.PixelHeight)
            ? conv
            : new FormatConvertedBitmap(new TransformedBitmap(conv, new ScaleTransform(tw / (double)conv.PixelWidth, th / (double)conv.PixelHeight)), PixelFormats.Bgra32, null, 0);
        tw = scaled.PixelWidth; th = scaled.PixelHeight;
        var logoPx = new byte[tw * th * 4];
        scaled.CopyPixels(logoPx, tw * 4, 0);
        var canvas = new byte[cw * ch * 4];
        var ox = (cw - tw) / 2; var oy = (ch - th) / 2;
        for (var y = 0; y < th; y++)
        {
            var dy = y + oy;
            if (dy < 0 || dy >= ch) continue;
            var copyW = Math.Min(tw, cw - ox);
            Buffer.BlockCopy(logoPx, y * tw * 4, canvas, (dy * cw + ox) * 4, copyW * 4);
        }
        var result = BitmapSource.Create(cw, ch, 96, 96, PixelFormats.Bgra32, null, canvas, cw * 4);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(result));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Envuelve un SVG en un lienzo con la relación de aspecto del recurso original, centrado y sin deformación
    /// (preserveAspectRatio="xMidYMid meet"). No rasteriza: el resultado sigue siendo vectorial.
    /// </summary>
    public static byte[] ComposeSvg(byte[] svg, int canvasW, int canvasH, LogoPlacementOptions options)
    {
        SvgSanitizer.EnsureSafe(svg);
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var doc = new XmlDocument { XmlResolver = null };
        using (var r = XmlReader.Create(new MemoryStream(svg), settings)) doc.Load(r);
        var inner = doc.DocumentElement ?? throw new BrandStudioException(ErrorCode.InvalidImage, "SVG sin elemento raíz.");
        var (w0, h0) = SvgSanitizer.GetSize(svg);
        if (string.IsNullOrEmpty(inner.GetAttribute("viewBox")))
            inner.SetAttribute("viewBox", $"0 0 {w0} {h0}");
        var margin = Math.Clamp(options.MarginPercent, 0, 40) / 100.0 * Math.Min(canvasW, canvasH);
        string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        inner.SetAttribute("x", F(margin));
        inner.SetAttribute("y", F(margin));
        inner.SetAttribute("width", F(canvasW - 2 * margin));
        inner.SetAttribute("height", F(canvasH - 2 * margin));
        var align = options.Fit switch { LogoFitMode.FitWidth => "xMidYMid meet", LogoFitMode.FitHeight => "xMidYMid meet", _ => "xMidYMid meet" };
        inner.SetAttribute("preserveAspectRatio", align);
        const string ns = "http://www.w3.org/2000/svg";
        var outer = $"<svg xmlns=\"{ns}\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"{canvasW}\" height=\"{canvasH}\" viewBox=\"0 0 {canvasW} {canvasH}\">{inner.OuterXml}</svg>";
        return System.Text.Encoding.UTF8.GetBytes(outer);
    }

    /// <summary>Miniatura PNG (para la galería) a partir de una imagen raster.</summary>
    public static BitmapSource? Thumbnail(byte[] data, int maxSide = 160)
    {
        try
        {
            if (ImageInspector.DetectFormat(data) is ImageFormat.Svg or ImageFormat.Unknown) return null;
            return ImageInspector.Decode(data, maxSide);
        }
        catch { return null; }
    }
}

/// <summary>Hash perceptual (dHash 64 bits) para detectar imágenes visualmente iguales con distinto nombre.</summary>
public static class PerceptualHash
{
    public static ulong? Compute(byte[] data)
    {
        try
        {
            if (ImageInspector.DetectFormat(data) is ImageFormat.Svg or ImageFormat.Unknown) return null;
            var src = ImageInspector.Decode(data);
            var gray = new FormatConvertedBitmap(src, PixelFormats.Gray8, null, 0);
            var scaled = new TransformedBitmap(gray, new ScaleTransform(9.0 / gray.PixelWidth, 8.0 / gray.PixelHeight));
            var g8 = new FormatConvertedBitmap(scaled, PixelFormats.Gray8, null, 0);
            int w = g8.PixelWidth, h = g8.PixelHeight;
            var px = new byte[w * h];
            g8.CopyPixels(px, w, 0);
            ulong hash = 0; var bit = 0;
            for (var y = 0; y < Math.Min(8, h); y++)
                for (var x = 0; x < Math.Min(8, w - 1); x++, bit++)
                    if (px[y * w + x] > px[y * w + x + 1]) hash |= 1UL << bit;
            return hash;
        }
        catch { return null; }
    }

    public static int Distance(ulong a, ulong b) => System.Numerics.BitOperations.PopCount(a ^ b);
}
