using System.Text;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Processing;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Integration;

/// <summary>Correcciones de contraste: series demasiado parecidas con propuesta aplicable solo a su visual.</summary>
public sealed class ContrastFixTests : IDisposable
{
    private readonly TempDir _dir = new("cfix");
    public void Dispose() => _dir.Dispose();

    private static string Fill(string hex, string value) =>
        "{\"properties\":{\"fill\":{\"solid\":{\"color\":{\"expr\":{\"Literal\":{\"Value\":\"'" + hex + "'\"}}}}}},\"selector\":{\"data\":[{\"scopeId\":{\"Comparison\":{\"ComparisonKind\":0,"
        + "\"Left\":{\"Column\":{\"Expression\":{\"SourceRef\":{\"Entity\":\"T\"}},\"Property\":\"Estado\"}},\"Right\":{\"Literal\":{\"Value\":\"'" + value + "'\"}}}}}]}}";

    [Fact]
    public async Task SimilarSeries_GetAProposalLimitedToTheirVisual_ThatSeparatesThem()
    {
        const string a = "#FE5B00", b = "#F86010";
        var path = S.WritePbix(_dir.File("c.pbix"), files =>
        {
            const string query = "{\"queryState\":{\"Series\":{\"projections\":[{\"field\":{\"Column\":{\"Expression\":{\"SourceRef\":{\"Entity\":\"T\"}},\"Property\":\"Estado\"}},\"queryRef\":\"T.Estado\"}]}}}";
            files["definition/pages/p2/visuals/sv1/visual.json"] = Encoding.UTF8.GetBytes(
                "{\"name\":\"sv1\",\"position\":{\"x\":0,\"y\":0,\"z\":0,\"width\":300,\"height\":200},\"visual\":{\"visualType\":\"clusteredColumnChart\",\"query\":" + query
                + ",\"objects\":{\"dataPoint\":[" + Fill(a, "Abierta") + "," + Fill(b, "Cerrada") + "]}}}");
        });
        var analysis = Fakes.Analyze(path);
        var cfg = new BrandingConfiguration();
        var issue = ContrastAnalyzer.Analyze(analysis, PlanBuilder.Build(analysis, cfg), cfg)
            .Single(i => i.Kind == ContrastKind.SeriesSimilarity && i.Location.VisualId == "sv1");
        Assert.Equal(ContrastResult.Fail, issue.Result);
        Assert.NotNull(issue.Suggested);
        Assert.Single(issue.FixOccurrenceKeys);
        Assert.True(ColorMath.DeltaE2000(ColorValue.Parse(a), issue.Suggested!.Value) >= 10);

        // Aplicada como color de esa aparición: el plan la autoriza y el resultado ya no repite el aviso
        cfg.OccurrenceColorTargets[issue.FixOccurrenceKeys[0]] = issue.Suggested.Value.Hex;
        // Como hace la aplicación al marcar la corrección: «Cerrada» tiene nombre de estado, pero el usuario la autoriza
        cfg.UnprotectedColors.Add(b);
        cfg.ConfirmedCorporateColors.Add(b);
        var r = await new BrandingPipeline(_dir.Sub("w"), null).RunAsync(new BrandingJob
        {
            SourcePath = path, OutputPath = _dir.File("out.pbix"), ClientName = "X", Configuration = cfg, ValidationLevel = ValidationLevel.Structural,
        }, null, TestContext.Current.CancellationToken);
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        var after = Fakes.Analyze(r.OutputPath!);
        // El análisis del plan ya refleja la corrección (sin generar el informe)
        Assert.DoesNotContain(ContrastAnalyzer.Analyze(analysis, PlanBuilder.Build(analysis, cfg), cfg),
            i => i.Kind == ContrastKind.SeriesSimilarity && i.Location.VisualId == "sv1");
        var empty = new BrandingConfiguration();
        Assert.DoesNotContain(ContrastAnalyzer.Analyze(after, PlanBuilder.Build(after, empty), empty),
            i => i.Kind == ContrastKind.SeriesSimilarity && i.Location.VisualId == "sv1");
    }
}
