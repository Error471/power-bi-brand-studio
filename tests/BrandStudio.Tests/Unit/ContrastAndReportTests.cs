using System.Text.Json;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Domain;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Reporting;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Unit;

public sealed class ContrastAnalyzerTests : IDisposable
{
    private readonly TempDir _dir = new("contrast");
    private readonly string _pbix;
    public ContrastAnalyzerTests() => _pbix = S.WritePbix(_dir.File("r.pbix"));
    public void Dispose() => _dir.Dispose();

    [Fact]
    public void LowContrastTitle_Fails_WithAccessibleSuggestion()
    {
        var a = Fakes.Analyze(_pbix);
        var issues = ContrastAnalyzer.Analyze(a, null, null);
        var card = Assert.Single(issues, i => i.Location.VisualId == "v6" && i.Element == "Título");
        Assert.Equal(ContrastResult.Fail, card.Result);
        Assert.Equal(4.5, card.Required);
        Assert.Equal("#EEEEEE", card.Foreground!.Value.Hex);
        Assert.Equal("#FFFFFF", card.Background!.Value.Hex);
        Assert.True(card.Ratio < 1.5);
        Assert.True(ColorMath.ContrastRatio(card.Suggested!.Value, card.Background.Value) >= 4.5);

        var chart = Assert.Single(issues, i => i.Location.VisualId == "v1" && i.Element == "Título");
        Assert.Equal(ContrastResult.Pass, chart.Result);
        Assert.Null(chart.Suggested);
    }

    [Fact]
    public void Contrast_IsEvaluatedOnColorsAfterThePlan()
    {
        var a = Fakes.Analyze(_pbix);
        var cfg = Fakes.Map((S.Dark, "#F0F0F0"));
        var plan = PlanBuilder.Build(a, cfg);
        var title = ContrastAnalyzer.Analyze(a, plan, cfg).Single(i => i.Location.VisualId == "v1" && i.Element == "Título");
        Assert.Equal(ContrastResult.Fail, title.Result);
        Assert.Equal("#F0F0F0", title.Foreground!.Value.Hex);
        Assert.Equal(S.Dark, title.OriginalForeground!.Value.Hex);
    }

    [Fact]
    public void EvaluateLogo_UsesGraphicThreshold()
    {
        var loc = new ElementLocation { Scope = ElementScope.Resource };
        Assert.Equal(ContrastResult.Fail, ContrastAnalyzer.EvaluateLogo(loc, ColorValue.Parse("#F7F8FA"), ColorValue.Parse("#FFFFFF")).Result);
        var ok = ContrastAnalyzer.EvaluateLogo(loc, ColorValue.Parse("#005A9C"), ColorValue.Parse("#FFFFFF"));
        Assert.Equal(ContrastResult.Pass, ok.Result);
        Assert.Equal(3, ok.Required);
    }

    [Fact]
    public void SimilarThemeColors_AreFlagged()
    {
        var a = Fakes.Analyze(_pbix);
        var cfg = Fakes.Map((S.Dark, "#015B9D")); // casi idéntico a dataColors[0]
        Assert.Contains(ContrastAnalyzer.Analyze(a, PlanBuilder.Build(a, cfg), cfg), i => i.Kind == ContrastKind.SeriesSimilarity && i.Location.Scope == ElementScope.Theme);
    }
}

public sealed class ModificationReportWriterTests : IDisposable
{
    private readonly TempDir _dir = new("report");
    public void Dispose() => _dir.Dispose();

    private async Task<JobResult> RunJob()
    {
        var src = S.WritePbix(_dir.File("Informe_Original.pbix"));
        var cfg = Fakes.Map((S.Primary, "#692D35"), (S.Red, "#00AA44"));
        cfg.TextRules.Add(new BrandStudio.Core.TextEngine.TextRule { Find = "Tarjeta", Replace = "=Cliente;\"XYZ\"", ExactMatch = true });
        var job = new BrandingJob { SourcePath = src, OutputPath = _dir.File("out\\Informe_Cliente.pbix"), ClientName = "Cliente <b>XYZ</b>", ProfileName = "Perfil", Configuration = cfg };
        var r = await new BrandingPipeline(_dir.Sub("tmp"), null).RunAsync(job, null, TestContext.Current.CancellationToken);
        Assert.Equal(JobStatus.PendingManualValidation, r.Status);
        return r;
    }

    [Theory]
    [InlineData(ReportFormatKind.Html)]
    [InlineData(ReportFormatKind.Json)]
    [InlineData(ReportFormatKind.Csv)]
    [InlineData(ReportFormatKind.Txt)]
    public async Task AllFormats_AreProduced_AndContainNoDataModelContent(ReportFormatKind kind)
    {
        var r = await RunJob();
        var path = _dir.File("informes\\informe" + ModificationReportWriter.Extension(kind));
        ModificationReportWriter.Write(r, path, kind);
        Assert.True(File.Exists(path));
        var text = File.ReadAllText(path);
        if (kind != ReportFormatKind.Csv) Assert.Contains("Informe_Original.pbix", text); // el CSV solo lista operaciones
        Assert.Contains("#692D35", text);
        foreach (var secret in new[] { S.ModelMarker, S.MeasureName, "SUM(Ventas[Importe])", "Sql.Database" })
            Assert.DoesNotContain(secret, text);
        switch (kind)
        {
            case ReportFormatKind.Html:
                Assert.StartsWith("<!DOCTYPE html>", text);
                Assert.DoesNotContain("<b>XYZ</b>", text); // contenido escapado
                Assert.Contains("Cliente &lt;b&gt;XYZ&lt;/b&gt;", text);
                break;
            case ReportFormatKind.Json:
                using (var doc = JsonDocument.Parse(text))
                {
                    Assert.Equal("powerbi-brand-studio/modification-report", doc.RootElement.GetProperty("schema").GetString());
                    Assert.Equal("PendingManualValidation", doc.RootElement.GetProperty("status").GetString());
                    Assert.True(doc.RootElement.GetProperty("operations").GetArrayLength() > 0);
                    Assert.True(doc.RootElement.GetProperty("validation").GetArrayLength() > 0);
                }
                break;
            case ReportFormatKind.Csv:
                var bytes = File.ReadAllBytes(path);
                Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]); // BOM para Excel
                Assert.StartsWith("Tipo;Estado;Página", text.TrimStart('﻿'));
                Assert.Contains("\"'=Cliente;\"\"XYZ\"\"\"", text); // inyección de fórmulas neutralizada y comillas escapadas
                break;
            case ReportFormatKind.Txt:
                Assert.Contains("INFORME DE MODIFICACIONES", text);
                Assert.Contains("VALIDACIÓN", text);
                break;
        }
    }

    [Fact]
    public void Extension_PerFormat() =>
        Assert.Equal([".html", ".json", ".csv", ".txt"], new[] { ReportFormatKind.Html, ReportFormatKind.Json, ReportFormatKind.Csv, ReportFormatKind.Txt }.Select(ModificationReportWriter.Extension).ToArray());
}
