using BrandStudio.Automation;
using BrandStudio.Core.Processing;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.EndToEnd;

/// <summary>
/// PBIP → PBIX con Power BI Desktop real. Requiere un proyecto PBIP de prueba indicado en la variable de entorno
/// BRANDSTUDIO_TEST_PBIP (ruta del .pbip). La carpeta del proyecto se copia completa a una carpeta temporal:
/// el proyecto original nunca se modifica.
/// </summary>
public class PbipPipelineTests(ITestOutputHelper output)
{
    [Fact(Explicit = true)]
    public async Task Pbip_Colors_SavedAsPbixByDesktop()
    {
        var pbip = Environment.GetEnvironmentVariable("BRANDSTUDIO_TEST_PBIP");
        Assert.SkipWhen(string.IsNullOrEmpty(pbip) || !File.Exists(pbip), "Defina BRANDSTUDIO_TEST_PBIP con la ruta de un .pbip de prueba");
        var desktop = new PowerBIDesktopService { Log = m => output.WriteLine("[desktop] " + m) };
        Assert.SkipUnless(desktop.Detect().IsInstalled, "Power BI Desktop no instalado");

        var dir = TestPaths.NewTempDir("e2e_pbip");
        var srcRoot = Path.GetDirectoryName(pbip)!;
        var name = Path.GetFileNameWithoutExtension(pbip);
        var copyRoot = Path.Combine(dir, "src");
        Directory.CreateDirectory(copyRoot);
        File.Copy(pbip, Path.Combine(copyRoot, Path.GetFileName(pbip)));
        foreach (var sub in new[] { name + ".Report", name + ".SemanticModel" })
            CopyDir(Path.Combine(srcRoot, sub), Path.Combine(copyRoot, sub));
        var src = Path.Combine(copyRoot, Path.GetFileName(pbip));

        var cfg = new BrandingConfiguration();
        cfg.ColorMappings.Add(new ColorMapping { Source = "#FE5B00", Target = "#692D35" });
        var job = new BrandingJob
        {
            SourcePath = src, OutputPath = Path.Combine(dir, "out", "Informe_PBIP_ClienteA.pbix"), ClientName = "ClienteA",
            Configuration = cfg, ValidationLevel = ValidationLevel.OpenInDesktop,
        };
        var interventions = new List<string>();
        var pipeline = new BrandingPipeline(Path.Combine(dir, "tmp"), desktop)
        {
            // La prueba no elige etiquetas de confidencialidad ni introduce credenciales: registra la solicitud y cancela
            OnIntervention = req => { interventions.Add(req.Title); output.WriteLine("INTERVENCIÓN: " + req.Title + " — " + req.Instructions); return Task.FromResult(false); },
        };
        var result = await pipeline.RunAsync(job, new Progress<JobProgress>(p => output.WriteLine($"{p.Percent:0}% {p.Message}")), TestContext.Current.CancellationToken);
        foreach (var c in result.Checks) output.WriteLine($"[{c.StatusLabel}] {c.Area} · {c.Name}: {c.Detail}");
        foreach (var w in result.Warnings) output.WriteLine("W: " + w);
        foreach (var e in result.Errors) output.WriteLine("E: " + e);
        output.WriteLine($"Estado: {result.StatusLabel}  Salida: {result.OutputPath}  Operaciones: {result.ModificationCount}  Duración: {result.Duration}");
        if (interventions.Count > 0)
        {
            // Directiva de la organización que exige elegir etiqueta al guardar: la aplicación debe detectarlo y detenerse sin resultado
            Assert.Equal(JobStatus.Failed, result.Status);
            Assert.True(string.IsNullOrEmpty(result.OutputPath) || !File.Exists(result.OutputPath));
            Assert.Skip("Power BI Desktop solicitó intervención (" + string.Join(", ", interventions) + "); detectada correctamente y la operación se detuvo sin publicar nada.");
        }
        Assert.True(result.Status is JobStatus.Validated or JobStatus.CompletedWithWarnings, result.StatusLabel);
        Assert.True(File.Exists(result.OutputPath));
    }

    private static void CopyDir(string from, string to)
    {
        if (!Directory.Exists(from)) return;
        foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(d.Replace(from, to));
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) File.Copy(f, f.Replace(from, to));
    }
}
