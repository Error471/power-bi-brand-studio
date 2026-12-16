using BrandStudio.Automation;
using BrandStudio.Core.Processing;
using BrandStudio.Core.TextEngine;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.EndToEnd;

/// <summary>
/// Pruebas extremo a extremo con Power BI Desktop real. Se ejecutan de forma explícita
/// (test.ps1 -EndToEnd) porque abren Power BI Desktop y tardan varios minutos.
/// </summary>
public class DesktopPipelineTests(ITestOutputHelper output)
{
    [Fact(Explicit = true)]
    public async Task Pbix_ColorsAndText_OpenAndSaveInDesktop_IsValidated()
    {
        Assert.SkipUnless(TestPaths.HasSample, "Informe de ejemplo no disponible");
        var desktop = new PowerBIDesktopService { Log = m => output.WriteLine("[desktop] " + m) };
        Assert.SkipUnless(desktop.Detect().IsInstalled, "Power BI Desktop no instalado");
        var dir = TestPaths.NewTempDir("e2e");
        var src = TestPaths.CopySample(dir, "Informe_SLA_Original.pbix");
        var cfg = new BrandingConfiguration();
        cfg.ColorMappings.Add(new ColorMapping { Source = "#FE5B00", Target = "#692D35" });
        cfg.ColorMappings.Add(new ColorMapping { Source = "#3B1F14", Target = "#421C24" });
        cfg.TextRules.Add(new TextRule { Find = "Llamadas", Replace = "Contactos" });
        var job = new BrandingJob
        {
            SourcePath = src, OutputPath = Path.Combine(dir, "out", "Informe_SLA_ClienteA.pbix"), ClientName = "ClienteA",
            Configuration = cfg, ValidationLevel = ValidationLevel.OpenAndSaveInDesktop,
        };
        var pipeline = new BrandingPipeline(Path.Combine(dir, "tmp"), desktop);
        var progress = new Progress<JobProgress>(p => output.WriteLine($"{p.Percent:0}% {p.Message}"));
        var result = await pipeline.RunAsync(job, progress, TestContext.Current.CancellationToken);
        foreach (var c in result.Checks) output.WriteLine($"[{c.StatusLabel}] {c.Area} · {c.Name}: {c.Detail}");
        foreach (var w in result.Warnings) output.WriteLine("W: " + w);
        foreach (var e in result.Errors) output.WriteLine("E: " + e);
        output.WriteLine($"Estado: {result.StatusLabel}  Salida: {result.OutputPath}  Operaciones: {result.ModificationCount}  Duración: {result.Duration}");
        Assert.True(result.Status is JobStatus.Validated or JobStatus.CompletedWithWarnings, result.StatusLabel);
        Assert.True(File.Exists(result.OutputPath));
        Assert.Contains(result.Checks, c => c.Name.Contains("Power BI Desktop") && c.Status == BrandStudio.Core.Validation.CheckStatus.Passed);
    }
}
