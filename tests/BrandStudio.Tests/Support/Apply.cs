using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Validation;
using Xunit;

namespace BrandStudio.Tests.Support;

public sealed record ApplyOutcome(ReportAnalysis Before, ChangePlan Plan, ModificationReport Diff, string Output, ReportAnalysis After, PbixWriteResult Write);

public static class Apply
{
    /// <summary>Analiza, planifica, aplica y escribe un PBIX nuevo; después lo vuelve a analizar.</summary>
    public static ApplyOutcome Run(string pbix, BrandingConfiguration cfg, string output)
    {
        var report = ReportLoader.Load(pbix);
        var a = ReportAnalyzer.Analyze(report, cfg.IncludePageNamesInText);
        var plan = PlanBuilder.Build(a, cfg);
        var authorized = PlanApplier.Apply(plan, a.Document);
        var diff = ModificationValidator.Compare(a.Document.Files, authorized);
        Assert.False(diff.HasUnauthorized, "Modificaciones no autorizadas: " + string.Join("; ", diff.Unauthorized.Select(d => d.FileKey + " " + d.Path).Concat(diff.UnauthorizedFiles)));
        var w = PbixWriter.Write(report.Package!, a.Document, output);
        var after = ReportAnalyzer.Analyze(ReportLoader.Load(output), cfg.IncludePageNamesInText);
        return new ApplyOutcome(a, plan, diff, output, after, w);
    }
}
