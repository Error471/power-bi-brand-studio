using System.Text.Json;
using BrandStudio.Core.ColorEngine;
using Xunit;

namespace BrandStudio.Tests.Unit;

public class ColorValueTests
{
    [Theory]
    [InlineData("#abc", 0xAA, 0xBB, 0xCC, 255)]
    [InlineData("#ABCD", 0xAA, 0xBB, 0xCC, 0xDD)]
    [InlineData("#005A9C", 0x00, 0x5A, 0x9C, 255)]
    [InlineData("005a9c", 0x00, 0x5A, 0x9C, 255)]
    [InlineData("  #005A9C  ", 0x00, 0x5A, 0x9C, 255)]
    [InlineData("#005A9C80", 0x00, 0x5A, 0x9C, 0x80)]
    [InlineData("rgb(255, 0, 10)", 255, 0, 10, 255)]
    [InlineData("RGB(1,2,3)", 1, 2, 3, 255)]
    [InlineData("rgba(10, 20, 30, 0.5)", 10, 20, 30, 128)]
    [InlineData("rgba(10,20,30,1)", 10, 20, 30, 255)]
    [InlineData("rgba(10,20,30,0)", 10, 20, 30, 0)]
    [InlineData("rgba(10,20,30,128)", 10, 20, 30, 128)]
    public void TryParse_AcceptsSupportedNotations(string text, int r, int g, int b, int a)
    {
        Assert.True(ColorValue.TryParse(text, out var c));
        Assert.Equal(new ColorValue((byte)r, (byte)g, (byte)b, (byte)a), c);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#12")]
    [InlineData("#12345")]
    [InlineData("#1234567")]
    [InlineData("#GGGGGG")]
    [InlineData("red")]
    [InlineData("rgb(256,0,0)")]
    [InlineData("rgb(1,2)")]
    [InlineData("rgb(-1,0,0)")]
    [InlineData("hsl(10,20%,30%)")]
    public void TryParse_RejectsInvalid(string? text)
    {
        Assert.False(ColorValue.TryParse(text, out _));
        Assert.Throws<FormatException>(() => ColorValue.Parse(text ?? ""));
    }

    [Fact]
    public void Hex_IsUppercaseWithoutAlpha_AndHexWithAlphaOnlyWhenTranslucent()
    {
        var c = ColorValue.Parse("#0a1b2c");
        Assert.Equal("#0A1B2C", c.Hex);
        Assert.Equal("#0A1B2C", c.HexWithAlpha);
        Assert.False(c.HasAlpha);
        var t = c.WithAlpha(0x40);
        Assert.True(t.HasAlpha);
        Assert.Equal("#0A1B2C", t.Hex);
        Assert.Equal("#0A1B2C40", t.HexWithAlpha);
        Assert.Equal("#0A1B2C40", t.ToString());
    }

    [Theory]
    [InlineData("#005A9C", true)]
    [InlineData("#abc", true)]
    [InlineData("#005A9C80", true)]
    [InlineData("005A9C", false)] // sin '#', no se considera literal de color HEX
    [InlineData("#zzzzzz", false)]
    [InlineData(null, false)]
    public void IsHexColor(string? text, bool expected) => Assert.Equal(expected, ColorValue.IsHexColor(text));

    [Theory]
    [InlineData("#692D35", "#005A9C", "#692D35")]       // conserva la forma corta sin alfa
    [InlineData("#692D35", "#005A9C80", "#692D3580")]   // conserva el alfa del original
    [InlineData("#692D35", "#ABCD", "#692D35DD")]       // forma con alfa de 4 dígitos -> 8 dígitos con el alfa original
    [InlineData("#692D3510", "#005A9C", "#692D3510")]   // el alfa propio del nuevo color prevalece
    public void FormatLike_PreservesOriginalShapeAndAlpha(string newColor, string original, string expected) =>
        Assert.Equal(expected, ColorValue.Parse(newColor).FormatLike(original));

    [Fact]
    public void JsonConverter_RoundTrips()
    {
        var values = new[] { ColorValue.Parse("#005A9C"), ColorValue.Parse("#005A9C80") };
        var json = JsonSerializer.Serialize(values);
        Assert.Equal("[\"#005A9C\",\"#005A9C80\"]", json);
        Assert.Equal(values, JsonSerializer.Deserialize<ColorValue[]>(json));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ColorValue>("\"notacolor\""));
    }
}
