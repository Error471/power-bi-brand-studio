using BrandStudio.Core.ColorEngine;
using Xunit;

namespace BrandStudio.Tests.Unit;

/// <summary>Gama de series: colores de la misma familia que el principal y el secundario, distinguibles entre sí.</summary>
public sealed class SeriesRangeTests
{
    [Theory]
    [InlineData("#FE5B00", "#FFBD99")]
    [InlineData("#0A08EA", "#08EA54")]
    [InlineData("#692D35", "#C9A2A8")]
    [InlineData("#1F4E79", "#EAB308")]
    public void Range_IsDeterministic_AndDistinguishable(string p, string s)
    {
        var a = PaletteTools.SeriesRange(ColorValue.Parse(p), ColorValue.Parse(s), 10);
        var b = PaletteTools.SeriesRange(ColorValue.Parse(p), ColorValue.Parse(s), 10);
        Assert.Equal(10, a.Count);
        Assert.Equal(a, b);
        var all = a.Prepend(ColorValue.Parse(s)).Prepend(ColorValue.Parse(p)).ToList();
        // Las series 3.ª a 6.ª (las habituales) se distinguen claramente; con 12 colores de una misma familia los últimos
        // pueden acercarse, pero siguen siendo distinguibles
        for (var i = 0; i < all.Count; i++)
            for (var j = i + 1; j < all.Count; j++)
                Assert.True(ColorMath.DeltaEOk(all[i], all[j]) >= (j < 6 ? 0.07 : 0.03), $"{all[i].Hex} y {all[j].Hex} demasiado parecidos");
    }

    [Fact]
    public void OppositeColors_GiveIntermediateHuesFirst()
    {
        // Azul y verde: la tercera serie es un tono intermedio (turquesa), no otro azul ni otro verde
        var third = PaletteTools.SeriesRange(ColorValue.Parse("#0A08EA"), ColorValue.Parse("#08EA54"), 1)[0];
        var h = ColorMath.ToOkLch(third).H;
        var hp = ColorMath.ToOkLch(ColorValue.Parse("#0A08EA")).H;
        var hs = ColorMath.ToOkLch(ColorValue.Parse("#08EA54")).H;
        Assert.InRange(h, Math.Min(hp, hs) + 15, Math.Max(hp, hs) - 15);
    }

    [Fact]
    public void SameHue_StaysInTheSameFamily()
    {
        var p = ColorValue.Parse("#FE5B00");
        foreach (var c in PaletteTools.SeriesRange(p, ColorValue.Parse("#FFBD99"), 10))
        {
            var dh = Math.Abs(((ColorMath.ToOkLch(c).H - ColorMath.ToOkLch(p).H) % 360 + 540) % 360 - 180);
            Assert.True(dh < 25, $"{c.Hex} se sale de la familia del naranja ({dh:0}°)");
        }
    }
}
