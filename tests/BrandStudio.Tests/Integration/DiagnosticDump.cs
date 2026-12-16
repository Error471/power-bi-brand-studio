using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Tests.Support;
using Xunit;
namespace BrandStudio.Tests.Integration;
public class DiagnosticDump(ITestOutputHelper o)
{
    [Fact(Explicit = true)]
    public void DumpSemantic()
    {
        var dir = TestPaths.NewTempDir("diag");
        var a = ReportAnalyzer.Analyze(ReportLoader.Load(TestPaths.CopySample(dir)));
        foreach (var hex in new[] { "#FE5B00", "#FE9102", "#3B1F14" })
            foreach (var g in a.Colors.Where(c => c.Color?.Hex == hex).GroupBy(c => $"{c.Kind} {c.Semantic} {c.PropertyLabel} cond={c.InConditionalFormatting} :: {c.SemanticReason}").OrderByDescending(g => g.Count()).Take(12))
                o.WriteLine($"{hex} x{g.Count()} {g.Key}");
    }

    /// <summary>Escribe el informe sintético de las pruebas (datos inventados) en BRANDSTUDIO_SYNTHETIC_OUT, p. ej. para capturas.</summary>
    [Fact(Explicit = true)]
    public void WriteSyntheticReport()
    {
        var target = Environment.GetEnvironmentVariable("BRANDSTUDIO_SYNTHETIC_OUT");
        Assert.SkipWhen(string.IsNullOrEmpty(target), "Defina BRANDSTUDIO_SYNTHETIC_OUT");
        SyntheticReport.WritePbix(target!);
        o.WriteLine("Escrito " + target);
    }

    /// <summary>Gama de series para pares de colores (BRANDSTUDIO_RANGE="#P,#S;#P,#S").</summary>
    [Fact(Explicit = true)]
    public void DumpSeriesRange()
    {
        var pairs = Environment.GetEnvironmentVariable("BRANDSTUDIO_RANGE") ?? "#FE5B00,#FFBD99;#0A08EA,#08EA54";
        foreach (var pair in pairs.Split(';'))
        {
            var x = pair.Split(',');
            o.WriteLine("RANGE " + pair + " => " + string.Join(" ", PaletteTools.SeriesRange(ColorValue.Parse(x[0]), ColorValue.Parse(x[1]), 10).Select(c => c.Hex)));
        }
    }

    /// <summary>Volcado del inventario completo de colores (diagnÃ³stico; la ruta se toma de BRANDSTUDIO_DUMP o del ejemplo).</summary>
    [Fact(Explicit = true)]
    public void DumpInventory()
    {
        var dir = TestPaths.NewTempDir("diag");
        var src = Environment.GetEnvironmentVariable("BRANDSTUDIO_DUMP");
        var path = string.IsNullOrEmpty(src) ? TestPaths.CopySample(dir) : src;
        var a = ReportAnalyzer.Analyze(ReportLoader.Load(path));
        var inv = a.Inventory;
        o.WriteLine($"colores={inv.Count} visuales={a.VisualCount}");
        foreach (var e in inv.OrderByDescending(e => e.VisualCount).ThenByDescending(e => e.TotalCount))
        {
            var kinds = string.Join(",", e.Occurrences.GroupBy(x => x.Kind).Select(g => $"{g.Key}:{g.Count()}"));
            var props = string.Join(",", e.Occurrences.GroupBy(x => x.PropertyLabel).OrderByDescending(g => g.Count()).Take(5).Select(g => $"{g.Key}:{g.Count()}"));
            var types = string.Join(",", e.Occurrences.Select(x => x.Location.VisualType).Where(t => t != null).Distinct().Take(8));
            var tkeys = string.Join(",", e.Occurrences.Select(x => x.ThemeKey).Where(t => t != null).Distinct().Take(5));
            o.WriteLine($"{e.Hex} role={e.Role} idx={e.ThemeDataColorIndex} vis={e.VisualCount} tot={e.TotalCount} sem={e.Semantic} cond={e.HasConditionalUsage} [{kinds}] props[{props}] types[{types}] theme[{tkeys}]");
        }
        if (Environment.GetEnvironmentVariable("BRANDSTUDIO_DUMP_DETAIL") is { Length: > 0 } det)
            foreach (var hex in det.Split(','))
                foreach (var c in a.Colors.Where(c => c.Color?.Hex == hex))
                    o.WriteLine($"  {hex} {c.Kind} {c.Location.PageName} | {c.Location.VisualType} '{c.Location.VisualLabel}' {c.Location.VisualId} | {c.PropertyLabel} sel={c.SelectorSummary} cond={c.InConditionalFormatting} sem={c.Semantic} raw={c.RawValue}");
        if (Environment.GetEnvironmentVariable("BRANDSTUDIO_DUMP_SERIES") is { Length: > 0 })
            foreach (var g in a.Colors.Where(c => c.SelectorSummary is { Length: > 0 } && c.Part == FormatPart.DataColors)
                         .GroupBy(c => c.SelectorSummary).OrderBy(g => g.Key))
                o.WriteLine($"SERIE {g.Key} => " + string.Join(" ", g.GroupBy(c => c.Color?.Hex ?? c.RawValue).Select(x => $"{x.Key}x{x.Count()}")));
        foreach (var g in ColorInventory.GroupSimilar(inv).Where(g => g.Count > 1))
            o.WriteLine("SIMILARES: " + string.Join(" ", g.Select(e => $"{e.Hex}({e.VisualCount})")));
    }
}


