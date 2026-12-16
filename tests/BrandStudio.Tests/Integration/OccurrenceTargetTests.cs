using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Processing;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Integration;

/// <summary>Colores asignados a apariciones concretas (BrandingConfiguration.OccurrenceColorTargets).</summary>
public sealed class OccurrenceTargetTests : IDisposable
{
    private readonly TempDir _dir = new("occ");
    public void Dispose() => _dir.Dispose();

    private async Task<(ReportAnalysis before, ReportAnalysis after, JobResult r)> Run(Func<ReportAnalysis, BrandingConfiguration> cfg)
    {
        var src = S.WritePbix(_dir.File("origen.pbix"));
        var a = Fakes.Analyze(src);
        var r = await new BrandingPipeline(_dir.Sub("work"), null).RunAsync(new BrandingJob
        {
            SourcePath = src, OutputPath = _dir.File("salida\\x.pbix"), ClientName = "C", Configuration = cfg(a), ValidationLevel = ValidationLevel.Structural,
        }, null, TestContext.Current.CancellationToken);
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        return (a, Fakes.Analyze(r.OutputPath!), r);
    }

    [Fact]
    public async Task ThemeReference_IsReplacedByFixedColor_AndPassesValidation()
    {
        var (a, b, _) = await Run(x =>
        {
            var cfg = new BrandingConfiguration();
            var reference = x.Colors.Single(o => o.Kind == ColorOccurrenceKind.ThemeReference && o.Location.VisualId == "w1");
            Assert.True(reference.CanReplaceThemeReference);
            cfg.OccurrenceColorTargets[reference.StableKey] = "#FE5B00";
            return cfg;
        });
        var w1 = b.Colors.Where(o => o.Location.VisualId == "w1").ToList();
        Assert.DoesNotContain(w1, o => o.Kind == ColorOccurrenceKind.ThemeReference);
        Assert.Contains(w1, o => o.Kind == ColorOccurrenceKind.ExplicitLiteral && o.Color?.Hex == "#FE5B00");
        // El tema no cambia
        Assert.Equal(a.EffectiveTheme!.DataColors.Select(c => c.Hex), b.EffectiveTheme!.DataColors.Select(c => c.Hex));
    }

    [Fact]
    public async Task OccurrenceTarget_ChangesOnlyThatOccurrence_AndTakesPriorityOverMappings()
    {
        string? key = null;
        var (a, b, _) = await Run(x =>
        {
            var cfg = Fakes.Map((S.Primary, "#692D35"));
            var one = x.Colors.First(o => o.Kind == ColorOccurrenceKind.ExplicitLiteral && o.Color?.Hex == S.Primary && o.Location.VisualId != null);
            key = one.StableKey;
            cfg.OccurrenceColorTargets[key] = "#FFBD99";
            return cfg;
        });
        var target = b.Colors.Single(o => o.StableKey == key);
        Assert.Equal("#FFBD99", target.Color?.Hex);
        // El resto de apariciones del mismo color siguen la correspondencia por código
        Assert.Contains(b.Colors, o => o.StableKey != key && o.Color?.Hex == "#692D35");
        Assert.True(a.Colors.Count(o => o.Color?.Hex == S.Primary && o.Kind == ColorOccurrenceKind.ExplicitLiteral) > 1);
    }
}
