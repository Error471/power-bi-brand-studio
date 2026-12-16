using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.Unit;

/// <summary>Función de cada color en el informe (principal, secundario, acento, fondo, texto) según los visuales que lo usan.</summary>
public class ColorRoleTests
{
    private static ColorInventoryEntry With(string hex, int dataVisuals, int otherVisuals = 0, FormatPart otherPart = FormatPart.VisualBackground, int conditional = 0)
    {
        var e = new ColorInventoryEntry { Color = ColorValue.Parse(hex) };
        for (var i = 0; i < dataVisuals; i++) e.Occurrences.Add(Fakes.Occurrence(hex));
        for (var i = 0; i < otherVisuals; i++) e.Occurrences.Add(Fakes.Occurrence(hex, objectName: "background", propertyName: "color", part: otherPart));
        for (var i = 0; i < conditional; i++) e.Occurrences.Add(Fakes.Occurrence(hex, conditional: true));
        return e;
    }

    [Fact]
    public void PrimaryAndSecondary_AreTheChromaticColorsInMostDataVisuals()
    {
        var orange = With("#FE5B00", 40);
        var amber = With("#FE9102", 25);
        var red = With("#D11E00", 6);
        var entries = new[] { red, amber, orange };
        ColorInventory.AssignRoles(entries, 100);
        Assert.Equal(ColorRole.Primary, orange.Role);
        Assert.Equal(ColorRole.Secondary, amber.Role);
        Assert.Equal(ColorRole.Accent, red.Role);
        Assert.Equal(0.40, orange.VisualShare, 3);
    }

    [Fact]
    public void ConditionalFormatting_DoesNotCountTowardsRoles()
    {
        var corporate = With("#FE5B00", 10);
        var semaphore = With("#D64550", 0, conditional: 50);
        ColorInventory.AssignRoles([corporate, semaphore], 100);
        Assert.Equal(ColorRole.Primary, corporate.Role);
        Assert.Equal(ColorRole.None, semaphore.Role);
        Assert.Equal(0, semaphore.VisualShare);
    }

    [Fact]
    public void Neutrals_GetBackgroundAndTextRoles_NotPrimary()
    {
        var white = With("#FFFFFF", 0, otherVisuals: 120);
        var text = new ColorInventoryEntry { Color = ColorValue.Parse("#262626") };
        for (var i = 0; i < 40; i++) text.Occurrences.Add(Fakes.Occurrence("#262626", objectName: "labels", propertyName: "color", part: FormatPart.DataLabels));
        var grey = With("#808080", 30); // neutro medio: sin función
        var brand = With("#FE5B00", 5);
        ColorInventory.AssignRoles([white, text, grey, brand], 200);
        Assert.Equal(ColorRole.Background, white.Role);
        Assert.Equal(ColorRole.Text, text.Role);
        Assert.Equal(ColorRole.None, grey.Role);
        Assert.Equal(ColorRole.Primary, brand.Role);
    }

    [Fact]
    public void ValueText_IsTheColorOfNumbersAndLabels_NotADarkFill()
    {
        var brand = With("#FE5B00", 30);
        var darkShapes = With("#1A1A1A", 0, otherVisuals: 60); // rellenos oscuros de formas: no son texto
        var labels = new ColorInventoryEntry { Color = ColorValue.Parse("#0A0A0A") };
        for (var i = 0; i < 20; i++) labels.Occurrences.Add(Fakes.Occurrence("#0A0A0A", objectName: "labels", propertyName: "color", part: FormatPart.DataLabels));
        for (var i = 0; i < 10; i++) labels.Occurrences.Add(Fakes.Occurrence("#0A0A0A", objectName: "categoryAxis", propertyName: "labelColor", part: FormatPart.Axes));
        ColorInventory.AssignRoles([brand, darkShapes, labels], 100);
        Assert.Equal(ColorRole.Text, labels.Role);
        Assert.Equal("Texto de los valores", ColorInventoryEntry.RoleLabel(labels.Role));
        Assert.NotEqual(ColorRole.Text, darkShapes.Role);
        Assert.Equal(30, labels.ValueTextVisualCount);
    }

    [Fact]
    public void ValueText_ExcludesHeaderTooltipAndConditionalFormatting()
    {
        Assert.False(ColorInventoryEntry.IsValueText(Fakes.Occurrence("#FFFFFF", objectName: "visualHeaderTooltip", propertyName: "titleFontColor", part: FormatPart.Headers)));
        Assert.False(ColorInventoryEntry.IsValueText(Fakes.Occurrence("#000000", objectName: "values", propertyName: "fontColor", conditional: true)));
        Assert.True(ColorInventoryEntry.IsValueText(Fakes.Occurrence("#000000", objectName: "values", propertyName: "fontColorPrimary", part: FormatPart.Text)));
        Assert.True(ColorInventoryEntry.IsValueText(Fakes.Occurrence("#000000", objectName: "general", propertyName: "paragraphs", part: FormatPart.Text)));
    }

    [Fact]
    public void RareChromaticColors_AreNotAccents()
    {
        var a = With("#FE5B00", 50);
        var b = With("#FE9102", 30);
        var rare = With("#8CBA37", 1);
        ColorInventory.AssignRoles([a, b, rare], 300);
        Assert.Equal(ColorRole.None, rare.Role);
    }

    [Fact]
    public void Roles_AreDeterministicOnTies()
    {
        var x = With("#1F4E79", 10);
        var y = With("#2E75B6", 10);
        ColorInventory.AssignRoles([y, x], 50);
        Assert.Equal(ColorRole.Primary, x.Role); // desempate por código
        Assert.Equal(ColorRole.Secondary, y.Role);
    }

    [Fact]
    public void EmptyReport_HasNoRoles()
    {
        var e = With("#FE5B00", 0);
        ColorInventory.AssignRoles([e], 0);
        Assert.Equal(ColorRole.None, e.Role);
        Assert.Equal(0, e.VisualShare);
    }
}

/// <summary>Tonos derivados de los colores del tema (ThemeDataColor con Percent), como los calcula Power BI.</summary>
public class ThemePercentTests
{
    [Theory]
    [InlineData("#FE5B00", 0.6, "#FFBD99")]   // secundario del ejemplo unificado
    [InlineData("#FE5B00", 0, "#FE5B00")]
    [InlineData("#FE5B00", -0.5, "#7F2E00")]
    [InlineData("#000000", 0.4, "#666666")]
    [InlineData("#FFFFFF", -0.2, "#CCCCCC")]
    public void ApplyThemePercent_LightensTowardsWhite_AndDarkensTowardsBlack(string baseHex, double pct, string expected) =>
        Assert.Equal(expected, ColorMath.ApplyThemePercent(ColorValue.Parse(baseHex), pct).Hex);

    [Fact]
    public void TableDataBars_DoNotCountAsDataFills()
    {
        var bars = Fakes.Occurrence("#FE5B00", objectName: "columnFormatting", propertyName: "dataBars");
        var fill = Fakes.Occurrence("#FE5B00");
        Assert.False(ColorInventoryEntry.IsDataFill(bars));
        Assert.True(ColorInventoryEntry.IsDataFill(fill));
    }
}
