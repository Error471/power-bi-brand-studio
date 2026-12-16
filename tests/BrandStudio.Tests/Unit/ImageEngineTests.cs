using System.Text;
using System.Xml;
using BrandStudio.Core.Common;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.Unit;

public class ImageInspectorTests
{
    private const string Svg = """<svg xmlns="http://www.w3.org/2000/svg" width="200" height="50" viewBox="0 0 200 50"><rect width="200" height="50" fill="#005A9C"/></svg>""";

    [Fact]
    public void DetectFormat_RecognizesSignatures()
    {
        Assert.Equal(ImageFormat.Png, ImageInspector.DetectFormat(TestImages.SolidPng(4, 4, 1, 2, 3)));
        Assert.Equal(ImageFormat.Jpeg, ImageInspector.DetectFormat(TestImages.Jpeg(4, 4)));
        Assert.Equal(ImageFormat.Bmp, ImageInspector.DetectFormat(TestImages.Bmp(4, 4)));
        Assert.Equal(ImageFormat.Gif, ImageInspector.DetectFormat(TestImages.Gif(4, 4)));
        Assert.Equal(ImageFormat.WebP, ImageInspector.DetectFormat("RIFF\0\0\0\0WEBPVP8 "u8));
        Assert.Equal(ImageFormat.Svg, ImageInspector.DetectFormat(Encoding.UTF8.GetBytes(Svg)));
        Assert.Equal(ImageFormat.Svg, ImageInspector.DetectFormat(Encoding.UTF8.GetBytes("﻿\r\n  <?xml version=\"1.0\"?>\n" + Svg)));
        Assert.Equal(ImageFormat.Unknown, ImageInspector.DetectFormat("<?xml version=\"1.0\"?><html/>"u8));
        Assert.Equal(ImageFormat.Unknown, ImageInspector.DetectFormat("hello world"u8));
        Assert.Equal(ImageFormat.Unknown, ImageInspector.DetectFormat([]));
        Assert.Equal(ImageFormat.Unknown, ImageInspector.DetectFormat([0x89, 0x50]));
    }

    [Fact]
    public void Inspect_ReturnsMetadata()
    {
        var png = TestImages.Png(120, 40, (x, _) => x < 10 ? ((byte)0, (byte)0, (byte)0, (byte)0) : ((byte)200, (byte)0, (byte)0, (byte)255));
        var m = ImageInspector.Inspect(png);
        Assert.Equal(ImageFormat.Png, m.Format);
        Assert.Equal(120, m.Width);
        Assert.Equal(40, m.Height);
        Assert.Equal(3.0, m.AspectRatio, 6);
        Assert.True(m.HasTransparency);
        Assert.Equal(png.Length, m.SizeBytes);

        Assert.False(ImageInspector.Inspect(TestImages.SolidPng(10, 10, 1, 2, 3)).HasTransparency);
        var j = ImageInspector.Inspect(TestImages.Jpeg(30, 20));
        Assert.Equal((ImageFormat.Jpeg, 30, 20, false), (j.Format, j.Width, j.Height, j.HasTransparency));

        var s = ImageInspector.Inspect(Encoding.UTF8.GetBytes(Svg));
        Assert.Equal((ImageFormat.Svg, 200, 50), (s.Format, s.Width, s.Height));
    }

    [Theory]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 300 100"/>""", 300, 100)]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg" width="150px" viewBox="0 0 300 100"/>""", 150, 50)]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg" height="20" viewBox="0,0,300,100"/>""", 60, 20)]
    [InlineData("""<svg xmlns="http://www.w3.org/2000/svg" width="100%" height="100%"/>""", 300, 150)]
    public void SvgSize_FromAttributesOrViewBox(string svg, int w, int h) =>
        Assert.Equal((w, h), SvgSanitizer.GetSize(Encoding.UTF8.GetBytes(svg)));
}

public class LogoComposerTests
{
    /// <summary>Logotipo 200×100 rojo con un agujero transparente en el centro.</summary>
    private static readonly byte[] Logo = TestImages.Png(200, 100, (x, y) =>
        x is >= 90 and < 110 && y is >= 40 and < 60 ? ((byte)0, (byte)0, (byte)0, (byte)0) : ((byte)200, (byte)16, (byte)46, (byte)255));

    [Theory]
    [InlineData(1200, 400, LogoFitMode.FitCentered)]
    [InlineData(1500, 1500, LogoFitMode.FitCentered)]
    [InlineData(1100, 2200, LogoFitMode.FitWidth)]
    [InlineData(2000, 1100, LogoFitMode.FitHeight)]
    public void ComposeRaster_LargeCanvas_KeepsCanvasSize_AspectRatio_AndTransparency(int cw, int ch, LogoFitMode fit)
    {
        var png = LogoComposer.ComposeRaster(Logo, cw, ch, new LogoPlacementOptions { Fit = fit });
        var (px, w, h) = TestImages.DecodeBgra(png);
        Assert.Equal((cw, ch), (w, h)); // lienzo idéntico al recurso original
        AssertLogoUndistortedAndCentered(px, w, h);
    }

    [Theory]
    [InlineData(240, 80)]
    [InlineData(100, 300)]
    [InlineData(500, 500)]
    public void ComposeRaster_SmallCanvas_IsAnIntegerUpscaleOfTheOriginalCanvas(int cw, int ch)
    {
        // Para recursos pequeños el lienzo se genera a mayor resolución (factor entero 1-4) con la misma proporción
        var (px, w, h) = TestImages.DecodeBgra(LogoComposer.ComposeRaster(Logo, cw, ch, new LogoPlacementOptions()));
        Assert.Equal(0, w % cw);
        var k = w / cw;
        Assert.InRange(k, 1, 4);
        Assert.Equal(ch * k, h);
        AssertLogoUndistortedAndCentered(px, w, h);
    }

    private static void AssertLogoUndistortedAndCentered(byte[] px, int w, int h)
    {
        var b = TestImages.OpaqueBounds(px, w, h)!.Value;
        var bw = b.X1 - b.X0 + 1; var bh = b.Y1 - b.Y0 + 1;
        Assert.InRange(bw / (double)bh, 2.0 * 0.97, 2.0 * 1.03); // relación 2:1 del logotipo
        Assert.True(bw <= w && bh <= h);
        Assert.True(bw >= w - 2 || bh >= h - 2, "ajuste proporcional: ocupa todo el ancho o todo el alto");
        Assert.InRange(b.X0 - (w - 1 - b.X1), -2, 2); // centrado horizontal
        Assert.InRange(b.Y0 - (h - 1 - b.Y1), -2, 2); // centrado vertical
        // Transparencia: márgenes del lienzo y agujero interior transparentes
        if (b.X0 > 1) Assert.Equal(0, TestImages.AlphaAt(px, w, 0, h / 2));
        if (b.Y0 > 1) Assert.Equal(0, TestImages.AlphaAt(px, w, w / 2, 0));
        Assert.Equal(0, TestImages.AlphaAt(px, w, (b.X0 + b.X1) / 2, (b.Y0 + b.Y1) / 2));
        Assert.Equal(255, TestImages.AlphaAt(px, w, b.X0 + bw / 8, b.Y0 + bh / 8));
    }

    [Fact]
    public void ComposeRaster_KeepOriginalSize_DoesNotUpscale_AndMarginIsTransparent()
    {
        var (px, w, h) = TestImages.DecodeBgra(LogoComposer.ComposeRaster(Logo, 2000, 2000, new LogoPlacementOptions { Fit = LogoFitMode.KeepOriginalSize }));
        var b = TestImages.OpaqueBounds(px, w, h)!.Value;
        Assert.Equal(200, b.X1 - b.X0 + 1);
        Assert.Equal(100, b.Y1 - b.Y0 + 1);

        var (px2, w2, h2) = TestImages.DecodeBgra(LogoComposer.ComposeRaster(Logo, 1200, 1200, new LogoPlacementOptions { MarginPercent = 10 }));
        var b2 = TestImages.OpaqueBounds(px2, w2, h2)!.Value;
        Assert.True(b2.X0 >= 119 && w2 - 1 - b2.X1 >= 119, "margen transparente del 10 %");
    }

    [Fact]
    public void ComposeRaster_InvalidImage_Throws()
    {
        var ex = Assert.Throws<BrandStudioException>(() => LogoComposer.ComposeRaster("not an image"u8.ToArray(), 100, 100, new LogoPlacementOptions()));
        Assert.Equal(ErrorCode.InvalidImage, ex.Code);
    }

    [Fact]
    public void ComposeSvg_WrapsInOriginalCanvas_WithoutDistortion()
    {
        var svg = """<svg xmlns="http://www.w3.org/2000/svg" width="200" height="50"><rect width="200" height="50" fill="#692D35"/></svg>"""u8.ToArray();
        var outBytes = LogoComposer.ComposeSvg(svg, 300, 300, new LogoPlacementOptions { MarginPercent = 10 });
        var doc = new XmlDocument();
        doc.LoadXml(Encoding.UTF8.GetString(outBytes));
        var root = doc.DocumentElement!;
        Assert.Equal(("300", "300", "0 0 300 300"), (root.GetAttribute("width"), root.GetAttribute("height"), root.GetAttribute("viewBox")));
        var inner = (XmlElement)root.FirstChild!;
        Assert.Equal("xMidYMid meet", inner.GetAttribute("preserveAspectRatio"));
        Assert.Equal("0 0 200 50", inner.GetAttribute("viewBox"));
        Assert.Equal(("30", "30", "240", "240"), (inner.GetAttribute("x"), inner.GetAttribute("y"), inner.GetAttribute("width"), inner.GetAttribute("height")));
        // El resultado sigue siendo un SVG seguro y válido
        SvgSanitizer.EnsureSafe(outBytes);
        Assert.Equal((300, 300), SvgSanitizer.GetSize(outBytes));
    }

    [Fact]
    public void PerceptualHash_IdenticalImagesMatch_DifferentImagesDiffer()
    {
        var a = TestImages.Png(64, 64, (x, y) => ((byte)(x * 4), (byte)(y * 4), 0, 255));
        var a2 = TestImages.Png(128, 128, (x, y) => ((byte)(x * 2), (byte)(y * 2), 0, 255));
        var b = TestImages.Png(64, 64, (x, y) => ((byte)(255 - x * 4), 0, (byte)(y * 4), 255));
        var ha = PerceptualHash.Compute(a)!.Value;
        Assert.True(PerceptualHash.Distance(ha, PerceptualHash.Compute(a2)!.Value) <= 6);
        Assert.True(PerceptualHash.Distance(ha, PerceptualHash.Compute(b)!.Value) > 6);
        Assert.Null(PerceptualHash.Compute("<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray()));
    }
}
