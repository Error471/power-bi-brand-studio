using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.Unit;

public class SemanticClassifierTests
{
    private const string Red = "#E81123";

    [Fact]
    public void Red_InKpiVisual_IsAmbiguous()
    {
        var (cls, _) = SemanticClassifier.Classify(Fakes.Occurrence(Red, visualType: "kpi", objectName: "background", propertyName: "color", part: FormatPart.VisualBackground), null);
        Assert.Equal(SemanticClass.Ambiguous, cls);
    }

    [Fact]
    public void Red_InGauge_IsAmbiguous() =>
        Assert.Equal(SemanticClass.Ambiguous, SemanticClassifier.Classify(Fakes.Occurrence(Red, visualType: "gauge"), null).cls);

    [Fact]
    public void Red_InCorporateContext_IsCorporate()
    {
        // Mismo rojo en un gráfico de columnas sin indicios de estado: corporativo
        var (cls, _) = SemanticClassifier.Classify(Fakes.Occurrence(Red), "Ventas por región");
        Assert.Equal(SemanticClass.Corporate, cls);
    }

    [Fact]
    public void Red_InChartWhoseTitleMentionsStatus_IsAmbiguous()
    {
        Assert.Equal(SemanticClass.Ambiguous, SemanticClassifier.Classify(Fakes.Occurrence(Red), "Cumplimiento del SLA").cls);
        // Un azul corporativo en el mismo visual no es un tono de estado
        Assert.Equal(SemanticClass.Corporate, SemanticClassifier.Classify(Fakes.Occurrence("#005A9C"), "Cumplimiento del SLA").cls);
    }

    [Theory]
    [InlineData("Incumplido")]
    [InlineData("Fuera de plazo")]
    [InlineData("Estado · Crítico")]
    [InlineData("OK")]
    public void SeriesSelectorWithStatusMeaning_IsSemantic_EvenForBlue(string selector)
    {
        var (cls, reason) = SemanticClassifier.Classify(Fakes.Occurrence("#005A9C", selector: selector), null);
        Assert.Equal(SemanticClass.Semantic, cls);
        Assert.False(string.IsNullOrWhiteSpace(reason));
    }

    [Theory]
    [InlineData("Bookings")] // contiene «ok» pero no como palabra
    [InlineData("Marketing")]
    public void ShortKeywords_RequireWholeWord(string selector) =>
        Assert.Equal(SemanticClass.Corporate, SemanticClassifier.Classify(Fakes.Occurrence(Red, selector: selector), null).cls);

    [Theory]
    [InlineData("dataPoint", "badColor")]
    [InlineData("dataPoint", "positiveColor")]
    [InlineData("indicator", "fontColor")]
    [InlineData("goals", "color")]
    public void SemanticPropertiesAndObjects_AreSemantic(string obj, string prop) =>
        Assert.Equal(SemanticClass.Semantic, SemanticClassifier.Classify(Fakes.Occurrence("#005A9C", objectName: obj, propertyName: prop), null).cls);

    [Fact]
    public void ThemeStatusKeys_AreSemantic_OtherThemeKeysAreNot()
    {
        var bad = Fakes.Occurrence(Red, kind: ColorOccurrenceKind.ThemeDefinition, themeKey: "bad", objectName: "tema", propertyName: "bad");
        Assert.Equal(SemanticClass.Semantic, SemanticClassifier.Classify(bad, null).cls);
        var dc = Fakes.Occurrence(Red, kind: ColorOccurrenceKind.ThemeDefinition, themeKey: "dataColors[0]", objectName: "tema", propertyName: "dataColors[0]");
        Assert.Equal(SemanticClass.Corporate, SemanticClassifier.Classify(dc, null).cls);
    }

    [Fact]
    public void ConditionalFormatting_TakesPrecedence()
    {
        var o = Fakes.Occurrence("#005A9C", conditional: true, objectName: "dataPoint", propertyName: "badColor");
        Assert.Equal(SemanticClass.Conditional, SemanticClassifier.Classify(o, null).cls);
    }

    [Theory]
    [InlineData("#FFFFFF")]
    [InlineData("#000000")]
    [InlineData("#808080")]
    public void Neutrals_AreNeutral_EvenInKpi(string hex) =>
        Assert.Equal(SemanticClass.Neutral, SemanticClassifier.Classify(Fakes.Occurrence(hex, visualType: "kpi"), null).cls);

    [Theory]
    [InlineData("#E81123", true)]   // rojo
    [InlineData("#1AAB40", true)]   // verde
    [InlineData("#FFA500", true)]   // ámbar
    [InlineData("#005A9C", false)]  // azul
    [InlineData("#8E44AD", false)]  // violeta
    [InlineData("#FFC0CB", false)]  // rosa claro: poco croma
    public void IsStatusHue(string hex, bool expected) => Assert.Equal(expected, SemanticClassifier.IsStatusHue(ColorValue.Parse(hex)));

    [Fact]
    public void Normalize_RemovesAccentsAndCase() => Assert.Equal("semaforo critico", SemanticClassifier.Normalize("Semáforo CRÍTICO"));

    [Fact]
    public void InventoryEntry_MajorityRule()
    {
        var e = new ColorInventoryEntry { Color = ColorValue.Parse(Red) };
        e.Occurrences.Add(Fakes.Occurrence(Red, semantic: SemanticClass.Semantic));
        e.Occurrences.Add(Fakes.Occurrence(Red, semantic: SemanticClass.Corporate));
        e.Occurrences.Add(Fakes.Occurrence(Red, semantic: SemanticClass.Corporate));
        Assert.Equal(SemanticClass.Corporate, e.Semantic);
        Assert.Equal(1, e.ProtectedCount); // la protección se aplica aparición por aparición
        e.Occurrences.Add(Fakes.Occurrence(Red, semantic: SemanticClass.Semantic));
        e.Occurrences.Add(Fakes.Occurrence(Red, semantic: SemanticClass.Semantic));
        Assert.Equal(SemanticClass.Semantic, e.Semantic);
    }
}
