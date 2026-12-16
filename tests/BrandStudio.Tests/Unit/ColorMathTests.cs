using BrandStudio.Core.ColorEngine;
using Xunit;

namespace BrandStudio.Tests.Unit;

public class ColorMathTests
{
    private static readonly ColorValue Black = new(0, 0, 0);
    private static readonly ColorValue White = new(255, 255, 255);

    public static TheoryData<string> SampleColors => new()
    {
        "#000000", "#FFFFFF", "#FF0000", "#00FF00", "#0000FF", "#005A9C", "#692D35", "#E81123", "#EAB308", "#7F7F7F", "#123456", "#FEDCBA", "#01FE02",
    };

    [Theory]
    [MemberData(nameof(SampleColors))]
    public void OkLab_RoundTrip_IsExactIn8Bits(string hex)
    {
        var c = ColorValue.Parse(hex);
        Assert.Equal(c, ColorMath.FromOkLab(ColorMath.ToOkLab(c)));
        Assert.Equal(c, ColorMath.FromOkLch(ColorMath.ToOkLch(c)));
    }

    [Fact]
    public void OkLab_KnownValues()
    {
        var w = ColorMath.ToOkLab(White);
        Assert.Equal(1.0, w.L, 3);
        Assert.Equal(0.0, w.Chroma, 3);
        var k = ColorMath.ToOkLab(Black);
        Assert.Equal(0.0, k.L, 6);
        // Rojo sRGB puro en OKLab: L≈0.628, a≈0.225, b≈0.126 (Ottosson)
        var r = ColorMath.ToOkLab(new ColorValue(255, 0, 0));
        Assert.Equal(0.628, r.L, 2);
        Assert.Equal(0.225, r.A, 2);
        Assert.Equal(0.126, r.B, 2);
    }

    [Fact]
    public void FromOkLch_OutOfGamut_IsClampedIntoGamut()
    {
        // Croma imposible: debe reducirse hasta entrar en gama sin lanzar excepciones
        var c = ColorMath.FromOkLch(new OkLch(0.6, 0.9, 140));
        var lch = ColorMath.ToOkLch(c);
        Assert.InRange(lch.L, 0.5, 0.7);
        Assert.InRange(lch.H, 120, 160);
    }

    [Fact]
    public void ContrastRatio_KnownValues()
    {
        Assert.Equal(21.0, ColorMath.ContrastRatio(Black, White), 6);
        Assert.Equal(21.0, ColorMath.ContrastRatio(White, Black), 6);
        Assert.Equal(1.0, ColorMath.ContrastRatio(ColorValue.Parse("#005A9C"), ColorValue.Parse("#005A9C")), 6);
        // #767676 es el gris más claro que cumple 4.5:1 sobre blanco
        Assert.Equal(4.54, ColorMath.ContrastRatio(ColorValue.Parse("#767676"), White), 2);
        Assert.True(ColorMath.ContrastRatio(ColorValue.Parse("#777777"), White) < 4.5);
        // Rojo puro sobre blanco ≈ 4.0:1
        Assert.Equal(4.0, ColorMath.ContrastRatio(new ColorValue(255, 0, 0), White), 1);
    }

    [Fact]
    public void ContrastRatio_TransparentForeground_IsCompositedOverBackground()
    {
        // Negro totalmente transparente sobre blanco equivale a blanco sobre blanco
        Assert.Equal(1.0, ColorMath.ContrastRatio(new ColorValue(0, 0, 0, 0), White), 6);
        var half = ColorMath.Composite(new ColorValue(0, 0, 0, 128), White);
        Assert.InRange(half.R, 126, 128);
    }

    [Fact]
    public void RelativeLuminance_Bounds()
    {
        Assert.Equal(0.0, ColorMath.RelativeLuminance(Black), 9);
        Assert.Equal(1.0, ColorMath.RelativeLuminance(White), 9);
    }

    [Theory]
    [InlineData("#AAAAAA", "#FFFFFF", 4.5)]
    [InlineData("#F2B8C6", "#FFFFFF", 4.5)]
    [InlineData("#EAB308", "#FFFFFF", 3.0)]
    [InlineData("#1F4E79", "#000000", 4.5)]
    [InlineData("#333333", "#1F2937", 4.5)]
    [InlineData("#E81123", "#FFFFFF", 7.0)]
    public void SuggestAccessible_MeetsTarget(string fg, string bg, double ratio)
    {
        var f = ColorValue.Parse(fg); var b = ColorValue.Parse(bg);
        var s = ColorMath.SuggestAccessible(f, b, ratio);
        Assert.True(ColorMath.ContrastRatio(s, b) >= ratio, $"{s.Hex} sobre {bg} = {ColorMath.ContrastRatio(s, b):0.00}");
    }

    [Fact]
    public void SuggestAccessible_KeepsColorThatAlreadyPasses_AndPreservesHue()
    {
        var ok = ColorValue.Parse("#003366");
        Assert.Equal(ok, ColorMath.SuggestAccessible(ok, White, 4.5));
        var light = ColorValue.Parse("#7FB2E5");
        var s = ColorMath.SuggestAccessible(light, White, 4.5);
        Assert.True(Math.Abs(ColorMath.ToOkLch(s).H - ColorMath.ToOkLch(light).H) < 15, "el tono debe conservarse");
        Assert.True(ColorMath.ToOkLab(s).L < ColorMath.ToOkLab(light).L, "sobre fondo claro se oscurece");
    }

    [Fact]
    public void DeltaE_IdentityAndSymmetry()
    {
        var a = ColorValue.Parse("#005A9C"); var b = ColorValue.Parse("#692D35");
        Assert.Equal(0.0, ColorMath.DeltaEOk(a, a), 9);
        Assert.Equal(0.0, ColorMath.DeltaE2000(a, a), 9);
        Assert.Equal(ColorMath.DeltaE2000(a, b), ColorMath.DeltaE2000(b, a), 6);
        Assert.True(ColorMath.DeltaE2000(Black, White) > 99);
        Assert.True(ColorMath.DeltaE2000(ColorValue.Parse("#005A9C"), ColorValue.Parse("#005A9D")) < 1);
    }

    [Theory]
    [InlineData("#808080", true)]
    [InlineData("#F7F8FA", true)]
    [InlineData("#005A9C", false)]
    [InlineData("#E81123", false)]
    public void IsNeutral(string hex, bool expected) => Assert.Equal(expected, ColorMath.IsNeutral(ColorValue.Parse(hex)));

    [Fact]
    public void NearWhiteAndNearBlack()
    {
        Assert.True(ColorMath.IsNearWhite(White));
        Assert.True(ColorMath.IsNearBlack(Black));
        Assert.False(ColorMath.IsNearWhite(ColorValue.Parse("#FFFF00")));
        Assert.False(ColorMath.IsNearBlack(ColorValue.Parse("#003366")));
    }
}
