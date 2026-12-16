using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Pbix;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Validation;
using BrandStudio.Tests.Integration;
using BrandStudio.Tests.Support;
using Xunit;

namespace BrandStudio.Tests.Regression;

/// <summary>
/// Copia y analiza una sola vez el informe de ejemplo (73 MB). Nunca se trabaja sobre el original:
/// se registra su SHA-256 al principio y se comprueba al final de cada prueba.
/// </summary>
public sealed class SampleFixture : IDisposable
{
    public TempDir? Dir { get; }
    public string? Copy { get; }
    public string? OriginalHash { get; }
    public ReportAnalysis? Analysis { get; }

    public SampleFixture()
    {
        if (!TestPaths.HasSample) return;
        OriginalHash = Hashing.Sha256File(TestPaths.SamplePbix);
        Dir = new TempDir("sample");
        Copy = TestPaths.CopySample(Dir.Path, "analisis.pbix");
        Analysis = ReportAnalyzer.Analyze(ReportLoader.Load(Copy));
    }

    public void Dispose() => Dir?.Dispose();
}

public sealed class SampleRegressionTests(SampleFixture sample, ITestOutputHelper output) : IClassFixture<SampleFixture>, IDisposable
{
    private readonly TempDir _dir = new("sample_run");
    public void Dispose()
    {
        _dir.Dispose();
        if (sample.OriginalHash != null)
            Assert.Equal(sample.OriginalHash, Hashing.Sha256File(TestPaths.SamplePbix)); // el original nunca cambia
    }

    private ReportAnalysis A
    {
        get
        {
            Assert.SkipUnless(TestPaths.HasSample, "Informe de ejemplo no disponible");
            return sample.Analysis!;
        }
    }

    private static BrandingConfiguration PaletteConfiguration(ReportAnalysis a)
    {
        var palette = PaletteTools.PaletteFromColors([ColorValue.Parse("#692D35"), ColorValue.Parse("#0F766E"), ColorValue.Parse("#EAB308")]);
        var cfg = new BrandingConfiguration();
        foreach (var s in PaletteTools.SuggestMapping(a.Inventory, palette))
            cfg.ColorMappings.Add(new ColorMapping { Source = s.Source.Hex, Target = s.Target.Hex });
        return cfg;
    }

    [Fact]
    public void Inventory_MatchesKnownCounts()
    {
        var a = A;
        output.WriteLine($"páginas {a.PageCount}, visuales {a.VisualCount} (con grupos {a.Document.AllVisuals.Count()}), colores {a.Inventory.Count}, imágenes {a.Images.Count}, textos {a.Texts.Count}, ocultas {a.HiddenPageCount}, personalizados {a.CustomVisualCount}");
        Assert.Equal(ReportFormat.Pbir, a.Document.Format);
        Assert.Equal(12, a.PageCount);
        Assert.Equal(315, a.VisualCount);
        Assert.Equal(51, a.Inventory.Count); // 43 explícitos + 8 tonos derivados del tema (ThemeDataColor con Percent)
        Assert.Equal(14, a.Images.Count);
        Assert.True(a.Report.PackageInfo!.HasDataModel);
        Assert.Equal(a.Document.Pages.Count, a.Document.Pages.Select(p => p.Id).Distinct().Count());
        Assert.Equal(a.Document.AllVisuals.Count(), a.Document.AllVisuals.Select(v => v.Id).Distinct().Count());
    }

    [Fact]
    public void PaletteMapping_ProducesOperations_AndProtectsSemanticColors()
    {
        var a = A;
        var cfg = PaletteConfiguration(a);
        Assert.NotEmpty(cfg.ColorMappings);
        var plan = PlanBuilder.Build(a, cfg);
        output.WriteLine($"{cfg.ColorMappings.Count} correspondencias; aplicar {plan.ApplyCount}, protegidas {plan.ProtectedCount}");
        Assert.True(plan.ApplyCount > 50);
        Assert.True(plan.ProtectedCount > 0);
        // Ninguna operación aplicada toca colores clasificados como semánticos/ambiguos ni formato condicional
        var semantic = a.Inventory.Where(i => i.Semantic is SemanticClass.Semantic or SemanticClass.Ambiguous).Select(i => i.Color.Hex).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.NotEmpty(semantic);
        Assert.DoesNotContain(plan.ToApply, o => o.Kind == OperationKind.Color && ColorValue.TryParse(o.Before.Trim('\''), out var c) && semantic.Contains(c.Hex));
        // Plan determinista
        Assert.Equal(plan.ToApply.Select(o => o.Id), PlanBuilder.Build(a, cfg).ToApply.Select(o => o.Id));
    }

    [Fact]
    public async Task StructuralPipeline_OnSpecialCharacterPath_KeepsModelPartsByteIdentical()
    {
        var a = A;
        var folder = _dir.Sub("Carpeta & datos (Ñ) #1");
        var src = TestPaths.CopySample(folder, "Ñandú & Co (copia) #1.pbix");
        var job = new BrandingJob
        {
            SourcePath = src, OutputPath = Path.Combine(folder, "salida", "Ñandú & Co (copia) #1_Cliente.pbix"),
            ClientName = "Cliente", Configuration = PaletteConfiguration(a), ValidationLevel = ValidationLevel.Structural,
        };
        var r = await new BrandingPipeline(_dir.Sub("work"), null).RunAsync(job, null, TestContext.Current.CancellationToken);
        foreach (var c in r.Checks) output.WriteLine($"{c.Area} · {c.Name}: {c.Status} {c.Detail}");
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        Assert.DoesNotContain(r.Checks, c => c.Status == CheckStatus.Failed);

        var o = ZipPackage.Open(src);
        var n = ZipPackage.Open(r.OutputPath!);
        var protectedParts = PbixParts.Protected.Where(o.Contains).ToList();
        Assert.Contains("DataModel", protectedParts);
        foreach (var part in protectedParts)
            Assert.Equal(o.HashEntry(part), n.HashEntry(part));
        Assert.Empty(n.VerifyCrc(TestContext.Current.CancellationToken));

        var b = ReportAnalyzer.Analyze(ReportLoader.Load(r.OutputPath!));
        Assert.Equal(a.Document.Pages.Select(p => (p.Id, p.DisplayName, p.Order, p.IsHidden)), b.Document.Pages.Select(p => (p.Id, p.DisplayName, p.Order, p.IsHidden)));
        Assert.Equal(a.Document.AllVisuals.Select(v => (v.Id, v.VisualType, v.Position.X, v.Position.Y, v.Position.Width, v.Position.Height)),
                     b.Document.AllVisuals.Select(v => (v.Id, v.VisualType, v.Position.X, v.Position.Y, v.Position.Width, v.Position.Height)));
        Assert.Equal(a.Texts.Select(t => t.Text), b.Texts.Select(t => t.Text));
        Assert.Contains(b.Colors, c => c.Color?.Hex == "#692D35");
        Assert.Empty(Directory.EnumerateFileSystemEntries(_dir.File("work")));
    }

    [Fact]
    public async Task Cancellation_WhileBuildingPbix_LeavesNoOutput()
    {
        var a = A;
        var src = TestPaths.CopySample(_dir.Path, "cancelar.pbix");
        var hash = Hashing.Sha256File(src);
        using var cts = new CancellationTokenSource();
        var progress = new CancelAtPhase(cts, JobPhase.BuildingPbix);
        var outDir = _dir.File("salida");
        var job = new BrandingJob { SourcePath = src, OutputPath = Path.Combine(outDir, "x.pbix"), Configuration = PaletteConfiguration(a), ValidationLevel = ValidationLevel.Structural };
        var r = await new BrandingPipeline(_dir.Sub("work"), null).RunAsync(job, progress, cts.Token);
        Assert.Equal(JobStatus.Cancelled, r.Status);
        Assert.False(Directory.Exists(outDir) && Directory.EnumerateFileSystemEntries(outDir).Any());
        Assert.Empty(Directory.EnumerateFileSystemEntries(_dir.File("work")));
        Assert.Equal(hash, Hashing.Sha256File(src));
    }

    [Fact]
    public void LockedCopy_IsRejectedAsLocked()
    {
        _ = A;
        var src = TestPaths.CopySample(_dir.Path, "bloqueado.pbix");
        using var _lock = new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(ErrorCode.FileLocked, Assert.Throws<BrandStudioException>(() => ReportLoader.Load(src)).Code);
    }

    [Fact]
    public void DiskSpaceCheck_RejectsWorkThatDoesNotFit()
    {
        _ = A;
        var size = new FileInfo(TestPaths.SamplePbix).Length;
        DiskSpace.EnsureAvailable(_dir.Path, size, "carpeta temporal");
        var ex = Assert.Throws<BrandStudioException>(() => DiskSpace.EnsureAvailable(_dir.Path, DiskSpace.Available(_dir.Path) + size, "carpeta temporal"));
        Assert.Equal(ErrorCode.InsufficientDiskSpace, ex.Code);
    }
}
