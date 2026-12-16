using System.Text.Json.Nodes;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Json;
using BrandStudio.Core.TextEngine;
using BrandStudio.Core.Themes;

namespace BrandStudio.Core.Processing;

/// <summary>Resultado del análisis estructural y semántico de un informe.</summary>
public sealed class ReportAnalysis
{
    public required LoadedReport Report { get; init; }
    public ReportDocument Document => Report.Document;
    public ThemeDocument? CustomTheme { get; init; }
    public ThemeDocument? BaseTheme { get; init; }
    public JsonUnit? CustomThemeUnit { get; init; }
    public required List<ColorOccurrence> Colors { get; init; }
    public required List<ColorInventoryEntry> Inventory { get; init; }
    public required List<ImageAsset> Images { get; init; }
    public required List<TextOccurrence> Texts { get; init; }
    public List<string> Warnings { get; } = [];
    public TimeSpan Duration { get; init; }

    public ThemeDocument? EffectiveTheme => CustomTheme ?? BaseTheme;
    public int PageCount => Document.Pages.Count;
    public int VisualCount => Document.AllVisuals.Count(v => !v.IsGroup);
    public int HiddenPageCount => Document.Pages.Count(p => p.IsHidden);
    public int TooltipPageCount => Document.Pages.Count(p => p.Kind == PageKind.Tooltip);
    public int DrillthroughPageCount => Document.Pages.Count(p => p.Kind == PageKind.Drillthrough);
    public int CustomVisualCount => Document.AllVisuals.Count(v => v.IsCustomVisual);
    public int ConditionalColorCount => Colors.Count(c => c.InConditionalFormatting);
}

public static class ReportAnalyzer
{
    public static ReportAnalysis Analyze(LoadedReport report, bool includePageNames = true, CancellationToken ct = default)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var doc = report.Document;
        ThemeDocument? custom = null, baseTheme = null;
        JsonUnit? themeUnit = null;
        var warnings = new List<string>();
        if (doc.Theme.CustomThemePath != null && doc.Files.Exists(doc.Theme.CustomThemePath))
        {
            try
            {
                themeUnit = JsonUnit.Load(doc.Files, doc.Theme.CustomThemePath);
                if (themeUnit.Root is JsonObject to)
                {
                    custom = new ThemeDocument(to);
                    doc.AllUnits.Add(themeUnit);
                }
            }
            catch (BrandStudioException ex) { warnings.Add($"Tema personalizado no legible: {ex.Message}"); }
        }
        if (doc.Theme.BaseThemePath != null && doc.Files.Exists(doc.Theme.BaseThemePath))
        {
            try
            {
                var bu = JsonUnit.Load(doc.Files, doc.Theme.BaseThemePath);
                if (bu.Root is JsonObject bo) baseTheme = new ThemeDocument(bo);
            }
            catch (BrandStudioException) { /* tema base de solo lectura */ }
        }
        ct.ThrowIfCancellationRequested();
        var resolveTheme = custom != null && custom.DataColors.Count > 0 ? custom : baseTheme ?? custom;
        var colors = ColorScanner.Scan(doc, resolveTheme);
        ct.ThrowIfCancellationRequested();
        var images = ImageAnalyzer.Analyze(doc);
        ct.ThrowIfCancellationRequested();
        var texts = TextScanner.Scan(doc, includePageNames);
        foreach (var v in doc.AllVisuals.Where(v => v.IsCustomVisual))
            warnings.Add($"Visual personalizado «{v.VisualType}» en {doc.DescribeVisual(v)}: solo se modificarán propiedades de color reconocidas; el resto se conserva intacto.");
        if (doc.Theme.CustomThemePath == null)
            warnings.Add("El informe no tiene un tema personalizado: los colores heredados proceden del tema base de Power BI.");
        warnings.AddRange(doc.Warnings);
        var analysis = new ReportAnalysis
        {
            Report = report, CustomTheme = custom, BaseTheme = baseTheme, CustomThemeUnit = themeUnit, Colors = colors,
            Inventory = ColorInventory.Build(colors), Images = images, Texts = texts, Duration = sw.Elapsed,
        };
        ColorInventory.AssignRoles(analysis.Inventory, analysis.VisualCount);
        analysis.Warnings.AddRange(warnings.Distinct());
        return analysis;
    }
}
