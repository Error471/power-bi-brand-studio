using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using BrandStudio.Core.Common;

namespace BrandStudio.Core.ImageEngine;

public enum ImageFormat { Unknown, Png, Jpeg, Bmp, Gif, WebP, Svg }

public sealed record ImageMetadata(ImageFormat Format, int Width, int Height, bool HasTransparency, long SizeBytes)
{
    public double AspectRatio => Height == 0 ? 0 : Width / (double)Height;
    public string FormatName => Format switch
    {
        ImageFormat.Png => "PNG", ImageFormat.Jpeg => "JPEG", ImageFormat.Bmp => "BMP", ImageFormat.Gif => "GIF",
        ImageFormat.WebP => "WebP", ImageFormat.Svg => "SVG", _ => "Desconocido",
    };
}

/// <summary>Detección de formato, validación y decodificación de imágenes mediante WIC (local, sin servicios externos).</summary>
public static class ImageInspector
{
    public const long MaxImageBytes = 50L * 1024 * 1024;
    public const int MaxPixelDimension = 16384;

    public static ImageFormat DetectFormat(ReadOnlySpan<byte> data)
    {
        if (data.Length >= 8 && data[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return ImageFormat.Png;
        if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF) return ImageFormat.Jpeg;
        if (data.Length >= 2 && data[0] == 0x42 && data[1] == 0x4D) return ImageFormat.Bmp;
        if (data.Length >= 6 && data[0] == 0x47 && data[1] == 0x49 && data[2] == 0x46) return ImageFormat.Gif;
        if (data.Length >= 12 && data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return ImageFormat.WebP;
        var head = System.Text.Encoding.UTF8.GetString(data[..Math.Min(data.Length, 1024)]).TrimStart('﻿', ' ', '\r', '\n', '\t');
        if (head.StartsWith("<svg", StringComparison.OrdinalIgnoreCase) || (head.StartsWith("<?xml", StringComparison.OrdinalIgnoreCase) && head.Contains("<svg", StringComparison.OrdinalIgnoreCase)))
            return ImageFormat.Svg;
        return ImageFormat.Unknown;
    }

    /// <summary>Valida una imagen (tamaño, formato, decodificación y, para SVG, contenido seguro) y devuelve sus metadatos.</summary>
    public static ImageMetadata Inspect(byte[] data)
    {
        if (data.Length == 0) throw new BrandStudioException(ErrorCode.InvalidImage, "La imagen está vacía.");
        if (data.Length > MaxImageBytes) throw new BrandStudioException(ErrorCode.InvalidImage, "La imagen supera el tamaño máximo admitido (50 MB).");
        var fmt = DetectFormat(data);
        switch (fmt)
        {
            case ImageFormat.Unknown:
                throw new BrandStudioException(ErrorCode.InvalidImage, "Formato de imagen no reconocido. Use PNG, JPEG, SVG, BMP o WebP.");
            case ImageFormat.Svg:
            {
                SvgSanitizer.EnsureSafe(data);
                var (w, h) = SvgSanitizer.GetSize(data);
                return new ImageMetadata(fmt, w, h, true, data.Length);
            }
            default:
            {
                var bmp = Decode(data);
                return new ImageMetadata(fmt, bmp.PixelWidth, bmp.PixelHeight, HasAlpha(bmp), data.Length);
            }
        }
    }

    public static BitmapSource Decode(byte[] data, int? decodePixelWidth = null)
    {
        try
        {
            using var ms = new MemoryStream(data, writable: false);
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat;
            if (decodePixelWidth is > 0) bi.DecodePixelWidth = decodePixelWidth.Value;
            bi.StreamSource = ms;
            bi.EndInit();
            bi.Freeze();
            if (bi.PixelWidth <= 0 || bi.PixelHeight <= 0 || bi.PixelWidth > MaxPixelDimension || bi.PixelHeight > MaxPixelDimension)
                throw new BrandStudioException(ErrorCode.InvalidImage, "Dimensiones de imagen no válidas.");
            return bi;
        }
        catch (BrandStudioException) { throw; }
        catch (Exception ex)
        {
            var hint = DetectFormat(data) == ImageFormat.WebP ? " Para WebP se necesita el códec «Extensiones de imagen WebP» de Windows." : "";
            throw new BrandStudioException(ErrorCode.InvalidImage, "No se pudo decodificar la imagen." + hint, ex);
        }
    }

    /// <summary>Obtiene los píxeles en formato RGBA (8 bits por canal), escalando si es muy grande.</summary>
    public static (byte[] Rgba, int Width, int Height) GetRgba(byte[] data, int maxSide = 512)
    {
        BitmapSource src = Decode(data);
        if (Math.Max(src.PixelWidth, src.PixelHeight) > maxSide)
        {
            var scale = maxSide / (double)Math.Max(src.PixelWidth, src.PixelHeight);
            src = new TransformedBitmap(src, new ScaleTransform(scale, scale));
        }
        var conv = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var w = conv.PixelWidth; var h = conv.PixelHeight;
        var bgra = new byte[w * h * 4];
        conv.CopyPixels(bgra, w * 4, 0);
        for (var i = 0; i < bgra.Length; i += 4) (bgra[i], bgra[i + 2]) = (bgra[i + 2], bgra[i]);
        return (bgra, w, h);
    }

    public static bool HasAlpha(BitmapSource bmp)
    {
        var f = bmp.Format;
        if (f != PixelFormats.Bgra32 && f != PixelFormats.Pbgra32 && f != PixelFormats.Prgba64 && f != PixelFormats.Rgba64 && f != PixelFormats.Rgba128Float && f != PixelFormats.Prgba128Float && f != PixelFormats.Indexed8 && f != PixelFormats.Indexed4 && f != PixelFormats.Indexed2 && f != PixelFormats.Indexed1)
            return false;
        var conv = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
        var scale = Math.Max(1, Math.Max(conv.PixelWidth, conv.PixelHeight) / 256);
        BitmapSource s = scale > 1 ? new TransformedBitmap(conv, new ScaleTransform(1.0 / scale, 1.0 / scale)) : conv;
        var px = new byte[s.PixelWidth * s.PixelHeight * 4];
        s.CopyPixels(px, s.PixelWidth * 4, 0);
        for (var i = 3; i < px.Length; i += 4) if (px[i] < 250) return true;
        return false;
    }
}

/// <summary>Validación segura de SVG: sin scripts, sin manejadores de eventos, sin referencias externas ni DTD.</summary>
public static class SvgSanitizer
{
    private static readonly HashSet<string> ForbiddenElements = new(StringComparer.OrdinalIgnoreCase) { "script", "foreignObject", "iframe", "object", "embed", "audio", "video", "handler", "listener" };

    public static void EnsureSafe(byte[] data)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 20_000_000, IgnoreComments = true };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(data), settings);
            var sawSvg = false;
            var styleDepth = -1;
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement && reader.Depth == styleDepth) styleDepth = -1;
                if (styleDepth >= 0 && reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA
                    && Regex.IsMatch(reader.Value, @"@import|url\(\s*['""]?(https?:|file:|//|javascript:)|expression\s*\(", RegexOptions.IgnoreCase))
                    throw new BrandStudioException(ErrorCode.UnsafeContent, "El SVG contiene estilos con referencias externas, que no están permitidas.");
                if (reader.NodeType != XmlNodeType.Element) continue;
                if (reader.LocalName.Equals("style", StringComparison.OrdinalIgnoreCase) && !reader.IsEmptyElement) styleDepth = reader.Depth;
                if (reader.LocalName.Equals("svg", StringComparison.OrdinalIgnoreCase)) sawSvg = true;
                if (ForbiddenElements.Contains(reader.LocalName))
                    throw new BrandStudioException(ErrorCode.UnsafeContent, $"El SVG contiene un elemento no permitido (<{reader.LocalName}>).");

                if (!reader.HasAttributes) continue;
                while (reader.MoveToNextAttribute())
                {
                    var name = reader.LocalName;
                    var value = reader.Value.Trim();
                    if (name.StartsWith("on", StringComparison.OrdinalIgnoreCase))
                        throw new BrandStudioException(ErrorCode.UnsafeContent, "El SVG contiene manejadores de eventos (atributos on*).");
                    if (name.Equals("href", StringComparison.OrdinalIgnoreCase) && !value.StartsWith('#') && !value.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase))
                        throw new BrandStudioException(ErrorCode.UnsafeContent, "El SVG contiene referencias externas, que no están permitidas.");
                    if (value.Contains("javascript:", StringComparison.OrdinalIgnoreCase) || Regex.IsMatch(value, @"url\(\s*['""]?(https?:|file:|//)", RegexOptions.IgnoreCase))
                        throw new BrandStudioException(ErrorCode.UnsafeContent, "El SVG contiene contenido activo o remoto no permitido.");
                }
                reader.MoveToElement();
            }
            if (!sawSvg) throw new BrandStudioException(ErrorCode.InvalidImage, "El archivo no contiene un elemento <svg> raíz.");
        }
        catch (XmlException ex)
        {
            throw new BrandStudioException(ErrorCode.InvalidImage, "El SVG no es un XML válido o usa DTD (no permitido).", ex);
        }
    }

    public static (int Width, int Height) GetSize(byte[] data)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = XmlReader.Create(new MemoryStream(data), settings);
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || !reader.LocalName.Equals("svg", StringComparison.OrdinalIgnoreCase)) continue;
            var w = ParseLength(reader.GetAttribute("width"));
            var h = ParseLength(reader.GetAttribute("height"));
            var vb = reader.GetAttribute("viewBox");
            if ((w is null || h is null) && vb != null)
            {
                var parts = vb.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 4 && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var vw) && double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out var vh))
                {
                    if (w is null && h is null) { w = vw; h = vh; }
                    else if (w is null) w = h * vw / vh;
                    else h = w * vh / vw;
                }
            }
            return ((int)Math.Round(w ?? 300), (int)Math.Round(h ?? 150));
        }
        return (300, 150);
    }

    private static double? ParseLength(string? s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.EndsWith('%')) return null;
        var m = Regex.Match(s, @"^\s*([0-9.]+)");
        return m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : null;
    }
}
