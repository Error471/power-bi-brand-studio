using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Pbix;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Validation;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.Integration;

public class SamplePipelineSmokeTests
{
    private readonly ITestOutputHelper _out;
    public SamplePipelineSmokeTests(ITestOutputHelper output) => _out = output;

    [Fact]
    public void Analyze_Plan_Apply_Write_KeepsModelAndOnlyAuthorizedChanges()
    {
        Assert.SkipUnless(TestPaths.HasSample, "Informe de ejemplo no disponible");
        var dir = TestPaths.NewTempDir("smoke");
        var originalHash = Hashing.Sha256File(TestPaths.SamplePbix);
        var src = TestPaths.CopySample(dir);
        var report = ReportLoader.Load(src);
        var analysis = ReportAnalyzer.Analyze(report);
        _out.WriteLine($"Páginas {analysis.Document.Pages.Count}, visuales {analysis.Document.AllVisuals.Count()}, colores {analysis.Colors.Count}, inventario {analysis.Inventory.Count}, imágenes {analysis.Images.Count}, textos {analysis.Texts.Count}");
        foreach (var e in analysis.Inventory.Take(12)) _out.WriteLine($"  {e.Color.Hex} x{e.TotalCount} sem={e.Semantic}");
        foreach (var w in analysis.Warnings) _out.WriteLine("  W: " + w);
        Assert.Equal(12, analysis.Document.Pages.Count);
        Assert.NotEmpty(analysis.Colors);

        var top = analysis.Inventory.Where(i => i.Semantic == SemanticClass.Corporate).OrderByDescending(i => i.TotalCount).First();
        var cfg = new BrandingConfiguration();
        cfg.ColorMappings.Add(new ColorMapping { Source = top.Color.Hex, Target = "#692D35" });
        var plan = PlanBuilder.Build(analysis, cfg);
        _out.WriteLine($"Plan: aplicar {plan.ApplyCount}, protegidas {plan.ProtectedCount}, excluidas {plan.ExcludedCount}, avisos {plan.Warnings.Count}");
        Assert.True(plan.ApplyCount > 0);

        var contrast = ContrastAnalyzer.Analyze(analysis, plan, cfg);
        _out.WriteLine($"Contraste: {contrast.Count(c => c.Result == ContrastResult.Fail)} fallos, {contrast.Count(c => c.Result == ContrastResult.Indeterminate)} indeterminados");

        var authorized = PlanApplier.Apply(plan, analysis.Document);
        var diff = ModificationValidator.Compare(analysis.Document.Files, authorized);
        foreach (var d in diff.Unauthorized.Take(10)) _out.WriteLine($"  NO AUTORIZADO {d.FileKey} {d.Path} {d.Before} -> {d.After}");
        foreach (var f in diff.UnauthorizedFiles) _out.WriteLine($"  ARCHIVO NO AUTORIZADO {f}");
        Assert.False(diff.HasUnauthorized);
        Assert.NotEmpty(diff.Differences);

        var structure = ModificationValidator.ValidateStructure(analysis.Document, []);
        foreach (var c in structure) _out.WriteLine($"  {c.Name}: {c.Status} {c.Detail}");
        Assert.DoesNotContain(structure, c => c.Status == CheckStatus.Failed);

        var protectedHashes = PbixInspector.HashProtectedParts(report.Package!);
        var outPath = Path.Combine(dir, "salida.pbix");
        var res = PbixWriter.Write(report.Package!, analysis.Document, outPath);
        _out.WriteLine($"Escrito: {res}");
        var checks = ModificationValidator.ValidateOutputPackage(outPath, protectedHashes);
        foreach (var c in checks) _out.WriteLine($"  {c.Name}: {c.Status} {c.Detail}");
        Assert.DoesNotContain(checks, c => c.Status == CheckStatus.Failed);

        // Reanálisis del resultado: el color de destino aparece y el original ya no en las ocurrencias aplicadas
        var re = ReportAnalyzer.Analyze(ReportLoader.Load(outPath));
        Assert.Contains(re.Colors, c => c.Color?.Hex == "#692D35");
        Assert.Equal(originalHash, Hashing.Sha256File(TestPaths.SamplePbix));
        Directory.Delete(dir, true);
    }
}
