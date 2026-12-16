using System.Text.Json.Nodes;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Domain;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Json;
using BrandStudio.Core.Processing;

namespace BrandStudio.Tests.Support;

/// <summary>Construcción de objetos de dominio sintéticos para pruebas unitarias.</summary>
public static class Fakes
{
    private static int _seq;

    public static ColorOccurrence Occurrence(string hex, string visualType = "clusteredColumnChart", string objectName = "dataPoint",
        string propertyName = "fill", FormatPart part = FormatPart.DataColors, string? selector = null, bool conditional = false,
        ColorOccurrenceKind kind = ColorOccurrenceKind.ExplicitLiteral, string? themeKey = null, SemanticClass semantic = SemanticClass.Corporate)
    {
        var loc = kind == ColorOccurrenceKind.ThemeDefinition
            ? new ElementLocation { Scope = ElementScope.Theme }
            : new ElementLocation { Scope = ElementScope.Visual, PageId = "p1", PageName = "Página 1", VisualId = "v" + Interlocked.Increment(ref _seq), VisualType = visualType };
        return new ColorOccurrence
        {
            Id = "c" + Interlocked.Increment(ref _seq), Kind = kind, Location = loc,
            Unit = new JsonUnit { FilePath = "x.json", Root = new JsonObject() }, JsonPath = "$",
            ObjectName = objectName, PropertyName = propertyName, Part = part, HasSelector = selector != null, SelectorSummary = selector,
            InConditionalFormatting = conditional, Color = ColorValue.Parse(hex), RawValue = hex, ThemeKey = themeKey, Semantic = semantic,
        };
    }

    /// <summary>Entrada del inventario con <paramref name="count"/> apariciones de la parte indicada.</summary>
    public static ColorInventoryEntry Entry(string hex, int count = 1, FormatPart part = FormatPart.DataColors, SemanticClass semantic = SemanticClass.Corporate)
    {
        var e = new ColorInventoryEntry { Color = ColorValue.Parse(hex) };
        for (var i = 0; i < count; i++) e.Occurrences.Add(Occurrence(hex, part: part, semantic: semantic));
        return e;
    }

    /// <summary>Carga y analiza un informe (PBIX o PBIP).</summary>
    public static ReportAnalysis Analyze(string path) => ReportAnalyzer.Analyze(ReportLoader.Load(path));

    public static BrandingConfiguration Map(params (string From, string To)[] maps)
    {
        var cfg = new BrandingConfiguration();
        foreach (var (f, t) in maps) cfg.ColorMappings.Add(new ColorMapping { Source = f, Target = t });
        return cfg;
    }

    /// <summary>Hexes de los literales de color explícitos de un visual tras recargar el archivo.</summary>
    public static List<string> VisualColors(ReportAnalysis a, string visualId) =>
        a.Colors.Where(c => c.Location.VisualId == visualId && c.Kind != ColorOccurrenceKind.ThemeReference).Select(c => c.Color!.Value.Hex).ToList();
}
