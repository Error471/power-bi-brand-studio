using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.Unit;

public class PaletteToolsTests
{
    private static readonly CorporatePalette Palette = new()
    {
        Primary = ColorValue.Parse("#692D35"), Secondary = ColorValue.Parse("#A0414E"),
        TextPrimary = ColorValue.Parse("#1F2937"), TextSecondary = ColorValue.Parse("#64748B"), Surface = ColorValue.Parse("#F7F8FA"),
    };

    [Fact]
    public void Variants_ReturnsLighterThenOriginalThenDarker_KeepingHue()
    {
        var c = ColorValue.Parse("#005A9C");
        var v = PaletteTools.Variants(c, 3, 2);
        Assert.Equal(6, v.Count);
        Assert.Equal(c, v[3]);
        var ls = v.Select(x => ColorMath.ToOkLab(x).L).ToList();
        for (var i = 1; i < ls.Count; i++) Assert.True(ls[i] < ls[i - 1], $"luminosidad no decreciente en {i}: {string.Join(", ", ls)}");
        var hue = ColorMath.ToOkLch(c).H;
        foreach (var x in v) Assert.True(Math.Abs(ColorMath.ToOkLch(x).H - hue) < 12, $"{x.Hex} cambia de tono");
    }

    [Fact]
    public void Variants_WithZeroCounts_ReturnsOnlyOriginal()
    {
        var c = ColorValue.Parse("#692D35");
        Assert.Equal([c], PaletteTools.Variants(c, 0, 0));
    }

    [Theory]
    [InlineData("#333333")] // neutro oscuro
    [InlineData("#2B3A4A")] // oscuro poco saturado (no neutro)
    [InlineData("#3B1F14")] // marrón muy oscuro
    public void SuggestMapping_DarkLowChromaTextColor_MapsToTextPrimary(string hex)
    {
        var inv = new List<ColorInventoryEntry> { Fakes.Entry("#005A9C", 10), Fakes.Entry(hex, 3, FormatPart.Text) };
        var s = PaletteTools.SuggestMapping(inv, Palette);
        var m = Assert.Single(s, x => x.Source.Hex == hex);
        Assert.Equal(Palette.TextPrimary, m.Target);
    }

    [Fact]
    public void SuggestMapping_DarkSaturatedColorUsedInTexts_MapsToTextPrimary()
    {
        // Azul marino oscuro y saturado usado principalmente en títulos: función visual de texto
        var inv = new List<ColorInventoryEntry> { Fakes.Entry("#0B1F8F", 4, FormatPart.Titles) };
        var m = Assert.Single(PaletteTools.SuggestMapping(inv, Palette));
        Assert.Equal(Palette.TextPrimary, m.Target);
    }

    [Fact]
    public void SuggestMapping_ByFrequency_PrimaryThenSecondary_AndSkipsWhiteAndSemantic()
    {
        var inv = new List<ColorInventoryEntry>
        {
            Fakes.Entry("#4472C4", 3),
            Fakes.Entry("#005A9C", 20),
            Fakes.Entry("#FFFFFF", 50),
            Fakes.Entry("#E81123", 30, semantic: SemanticClass.Semantic),
            Fakes.Entry("#EEEEEE", 5),
            Fakes.Entry("#808080", 5),
        };
        var s = PaletteTools.SuggestMapping(inv, Palette);
        Assert.Equal(Palette.Primary, s.Single(x => x.Source.Hex == "#005A9C").Target);
        Assert.Equal(Palette.Secondary, s.Single(x => x.Source.Hex == "#4472C4").Target);
        Assert.DoesNotContain(s, x => x.Source.Hex == "#FFFFFF");
        Assert.DoesNotContain(s, x => x.Source.Hex == "#E81123");
        Assert.Equal(Palette.Surface, s.Single(x => x.Source.Hex == "#EEEEEE").Target);
        Assert.Equal(Palette.TextSecondary, s.Single(x => x.Source.Hex == "#808080").Target);
        Assert.All(s, x => Assert.InRange(x.Confidence, 0, 1));
    }

    [Fact]
    public void SuggestMapping_VeryLightChromatic_MapsToLightVariantOfPrimary()
    {
        var inv = new List<ColorInventoryEntry> { Fakes.Entry("#FFE08A", 2) };
        var m = Assert.Single(PaletteTools.SuggestMapping(inv, Palette));
        Assert.Equal(PaletteTools.Variants(Palette.Primary, 3, 0)[0], m.Target);
    }

    private static byte[] Rgba(params (ColorValue c, int n)[] parts)
    {
        var list = new List<byte>();
        foreach (var (c, n) in parts)
            for (var i = 0; i < n; i++) list.AddRange([c.R, c.G, c.B, c.A]);
        return list.ToArray();
    }

    [Fact]
    public void ExtractDominant_IgnoresTransparentPixels()
    {
        var px = Rgba((new ColorValue(0, 200, 0, 0), 5000), (new ColorValue(0, 200, 0, 100), 2000), (new ColorValue(200, 20, 30), 1000));
        var res = PaletteTools.ExtractDominant(px, 3, excludeNeutrals: false);
        var top = Assert.Single(res);
        Assert.True(ColorMath.DeltaEOk(top.Color, new ColorValue(200, 20, 30)) < 0.02, top.Color.Hex);
        Assert.Equal(1.0, top.Share, 3);
    }

    [Fact]
    public void ExtractDominant_CanExcludeNeutrals()
    {
        var white = new ColorValue(255, 255, 255); var black = new ColorValue(0, 0, 0); var gray = new ColorValue(128, 128, 128);
        var red = new ColorValue(200, 20, 30); var blue = new ColorValue(0, 90, 156);
        var px = Rgba((white, 4000), (black, 2000), (gray, 2000), (red, 1500), (blue, 500));

        var with = PaletteTools.ExtractDominant(px, 5, excludeNeutrals: false);
        Assert.Contains(with, x => ColorMath.IsNeutral(x.Color));

        var without = PaletteTools.ExtractDominant(px, 5, excludeNeutrals: true);
        Assert.Equal(2, without.Count);
        Assert.All(without, x => Assert.False(ColorMath.IsNeutral(x.Color, 0.035), x.Color.Hex));
        Assert.True(ColorMath.DeltaEOk(without[0].Color, red) < 0.02, "el más frecuente primero");
        Assert.True(ColorMath.DeltaEOk(without[1].Color, blue) < 0.02);
        Assert.Equal(0.75, without[0].Share, 2);
    }

    [Fact]
    public void ExtractDominant_IsDeterministic_AndHandlesEmptyInput()
    {
        var rnd = new Random(1);
        var px = new byte[4 * 3000];
        rnd.NextBytes(px);
        for (var i = 3; i < px.Length; i += 4) px[i] = 255;
        Assert.Equal(PaletteTools.ExtractDominant(px, 4, true), PaletteTools.ExtractDominant(px, 4, true));
        Assert.Empty(PaletteTools.ExtractDominant([], 4, false));
        Assert.Empty(PaletteTools.ExtractDominant(Rgba((new ColorValue(255, 255, 255), 100)), 4, true));
    }

    [Fact]
    public void PaletteFromColors_PicksSaturatedPrimary_AndBuildsSeries()
    {
        var p = PaletteTools.PaletteFromColors([ColorValue.Parse("#CCCCCC"), ColorValue.Parse("#C8102E"), ColorValue.Parse("#F2C6CD")]);
        Assert.Equal(ColorValue.Parse("#C8102E"), p.Primary);
        Assert.Equal(8, p.Series.Count);
        Assert.True(ColorMath.ContrastRatio(p.TextPrimary, p.Surface) >= 4.5);
    }

    [Fact]
    public void SimilarPairs_DetectsNearlyIdenticalSeriesColors()
    {
        var pairs = PaletteTools.SimilarPairs([ColorValue.Parse("#005A9C"), ColorValue.Parse("#005B9E"), ColorValue.Parse("#E81123")]);
        var p = Assert.Single(pairs);
        Assert.Equal("#005A9C", p.A.Hex);
    }
}
