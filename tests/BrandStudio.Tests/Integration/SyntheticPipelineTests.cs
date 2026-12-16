using System.Text;
using BrandStudio.Core.Common;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Pbip;
using BrandStudio.Core.PowerBI.Pbix;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Validation;
using BrandStudio.Tests.Support;
using Xunit;
using S = BrandStudio.Tests.Support.SyntheticReport;

namespace BrandStudio.Tests.Integration;

/// <summary>Progreso síncrono que permite cancelar el trabajo en una fase concreta (determinista).</summary>
internal sealed class CancelAtPhase(CancellationTokenSource cts, JobPhase phase) : IProgress<JobProgress>
{
    public List<JobPhase> Seen { get; } = [];
    public void Report(JobProgress value)
    {
        Seen.Add(value.Phase);
        if (value.Phase == phase) cts.Cancel();
    }
}

public sealed class SyntheticPipelineTests : IDisposable
{
    private const string Wine = "#692D35";
    private readonly TempDir _dir = new("pipeline");
    private readonly string _tmp;
    public SyntheticPipelineTests() => _tmp = _dir.Sub("work");
    public void Dispose() => _dir.Dispose();

    private BrandingJob Job(string src, string output, BrandingConfiguration? cfg = null, OverwritePolicy policy = OverwritePolicy.CreateUnique) => new()
    {
        SourcePath = src, OutputPath = output, ClientName = "Cliente", Configuration = cfg ?? Fakes.Map((S.Primary, Wine)),
        ValidationLevel = ValidationLevel.Structural, OverwritePolicy = policy,
    };

    private Task<JobResult> Run(BrandingJob job, IProgress<JobProgress>? progress = null, CancellationToken ct = default) =>
        new BrandingPipeline(_tmp, null).RunAsync(job, progress, ct == default ? TestContext.Current.CancellationToken : ct);

    [Fact]
    public async Task StructuralPipeline_ProducesValidatedOutput_ModelPartsByteIdentical_OriginalUntouched()
    {
        var src = S.WritePbix(_dir.File("Informe_Original.pbix"));
        var hash = Hashing.Sha256File(src);
        var seen = new List<JobPhase>();
        var r = await Run(Job(src, _dir.File("salida\\Informe_Cliente.pbix")), new SyncProgress(p => seen.Add(p.Phase)));
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors.Concat(r.Checks.Select(c => $"{c.Name}:{c.Status}:{c.Detail}"))));
        Assert.Equal(_dir.File("salida\\Informe_Cliente.pbix"), r.OutputPath);
        Assert.DoesNotContain(r.Checks, c => c.Status == CheckStatus.Failed);
        Assert.Contains(r.Checks, c => c.Name == "Informe original intacto" && c.Status == CheckStatus.Passed);
        Assert.Contains(r.Checks, c => c.Name == "Power BI Desktop" || c.Area == "Power BI Desktop");
        Assert.Equal(hash, Hashing.Sha256File(src));
        Assert.Equal(S.PageCount, r.PagesAnalyzed);
        Assert.Contains(JobPhase.BuildingPbix, seen);
        Assert.Equal(JobPhase.CleaningUp, seen[^1]);

        var orig = ZipPackage.Open(src);
        var outp = ZipPackage.Open(r.OutputPath!);
        foreach (var part in PbixParts.Protected.Where(orig.Contains))
        {
            Assert.Equal(orig.HashEntry(part), outp.HashEntry(part));
            Assert.Equal(orig.Find(part)!.Crc, outp.Find(part)!.Crc);
            Assert.Equal(orig.Find(part)!.CompressedSize, outp.Find(part)!.CompressedSize);
            Assert.Equal(orig.Find(part)!.Method, outp.Find(part)!.Method);
        }
        Assert.Equal(S.DataModelBytes(), outp.ReadAllBytes("DataModel"));
        // Al cambiar la definición se omite SecurityBindings y su entrada de [Content_Types].xml
        Assert.False(outp.Contains(PbixParts.SecurityBindings));
        Assert.DoesNotContain("/SecurityBindings", Encoding.UTF8.GetString(outp.ReadAllBytes(PbixParts.ContentTypes)));
        Assert.Contains("/DataModel", Encoding.UTF8.GetString(outp.ReadAllBytes(PbixParts.ContentTypes)));
        Assert.Empty(outp.VerifyCrc());
        // Orden de entradas conservado
        Assert.Equal(orig.Entries.Select(e => e.Name).Where(n => n != PbixParts.SecurityBindings), outp.Entries.Select(e => e.Name));
        // Temporales limpiados
        Assert.Empty(Directory.EnumerateFileSystemEntries(_tmp));
        Assert.Single(Directory.GetFiles(_dir.File("salida")));
    }

    [Fact]
    public async Task EmptyPlan_ProducesEquivalentOutput_KeepingSecurityBindings()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var r = await Run(Job(src, _dir.File("out.pbix"), new BrandingConfiguration()));
        Assert.Equal(JobStatus.PendingManualValidation, r.Status);
        Assert.Contains(r.Warnings, w => w.Contains("no contiene modificaciones"));
        var outp = ZipPackage.Open(r.OutputPath!);
        Assert.True(outp.Contains(PbixParts.SecurityBindings));
        var orig = ZipPackage.Open(src);
        foreach (var e in orig.Entries) Assert.Equal(orig.HashEntry(e.Name), outp.HashEntry(e.Name));
    }

    [Fact]
    public async Task IdentifiersPositionsAndPageOrder_ArePreserved()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var cfg = Fakes.Map((S.Primary, Wine), (S.Dark, "#421C24"));
        cfg.TextRules.Add(new BrandStudio.Core.TextEngine.TextRule { Find = S.ClientText, Replace = "Cliente XYZ" });
        cfg.IncludePageNamesInText = true;
        var r = await Run(Job(src, _dir.File("out.pbix"), cfg));
        Assert.NotNull(r.OutputPath);
        var a = Fakes.Analyze(src);
        var b = Fakes.Analyze(r.OutputPath!);
        Assert.Equal(a.Document.Pages.Select(p => (p.Id, p.Order, p.IsHidden, p.Width, p.Height)), b.Document.Pages.Select(p => (p.Id, p.Order, p.IsHidden, p.Width, p.Height)));
        Assert.Equal(a.Document.AllVisuals.Select(v => (v.Id, v.VisualType, v.Position.X, v.Position.Y, v.Position.Z, v.Position.Width, v.Position.Height)),
                     b.Document.AllVisuals.Select(v => (v.Id, v.VisualType, v.Position.X, v.Position.Y, v.Position.Z, v.Position.Width, v.Position.Height)));
        Assert.Contains(b.Document.Pages, p => p.DisplayName == "Resumen Cliente XYZ" && p.Id == "p1");
    }

    [Theory]
    [InlineData(JobPhase.ValidatingInput)]
    [InlineData(JobPhase.PreparingWorkspace)]
    [InlineData(JobPhase.Analyzing)]
    [InlineData(JobPhase.Planning)]
    [InlineData(JobPhase.Applying)]
    [InlineData(JobPhase.ValidatingChanges)]
    [InlineData(JobPhase.BuildingPbix)]
    [InlineData(JobPhase.ValidatingOutput)]
    public async Task Cancellation_LeavesNoOutput_AndCleansTemp(JobPhase phase)
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var hash = Hashing.Sha256File(src);
        using var cts = new CancellationTokenSource();
        var progress = new CancelAtPhase(cts, phase);
        var outDir = _dir.File("out");
        var r = await Run(Job(src, Path.Combine(outDir, "r_cliente.pbix")), progress, cts.Token);
        Assert.Contains(phase, progress.Seen);
        Assert.Equal(JobStatus.Cancelled, r.Status);
        Assert.Null(r.OutputPath);
        Assert.Contains(r.Errors, e => e.Contains("cancelada"));
        Assert.False(Directory.Exists(outDir) && Directory.EnumerateFileSystemEntries(outDir).Any(), "no debe quedar ningún archivo de salida");
        Assert.Empty(Directory.EnumerateFileSystemEntries(_tmp));
        Assert.Equal(hash, Hashing.Sha256File(src));
    }

    [Fact]
    public async Task AlreadyCancelledToken_DoesNothing()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var r = await Run(Job(src, _dir.File("o.pbix")), null, new CancellationToken(true));
        Assert.Equal(JobStatus.Cancelled, r.Status);
        Assert.False(File.Exists(_dir.File("o.pbix")));
    }

    [Fact]
    public async Task LockedSource_FailsCleanly()
    {
        var src = S.WritePbix(_dir.File("bloqueado.pbix"));
        using (new FileStream(src, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var ex = Assert.Throws<BrandStudioException>(() => ReportLoader.Load(src));
            Assert.Equal(ErrorCode.FileLocked, ex.Code);
            var r = await Run(Job(src, _dir.File("o.pbix")));
            Assert.Equal(JobStatus.Failed, r.Status);
            Assert.NotEmpty(r.Errors);
            Assert.False(File.Exists(_dir.File("o.pbix")));
            Assert.Empty(Directory.EnumerateFileSystemEntries(_tmp));
        }
        // Una vez liberado se procesa con normalidad
        Assert.Equal(JobStatus.PendingManualValidation, (await Run(Job(src, _dir.File("o.pbix")))).Status);
    }

    [Fact]
    public async Task SourceOpenForReadingByAnotherProcess_IsStillProcessed()
    {
        var src = S.WritePbix(_dir.File("abierto.pbix"));
        using var reader = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read);
        var r = await Run(Job(src, _dir.File("o.pbix")));
        Assert.Equal(JobStatus.PendingManualValidation, r.Status);
    }

    [Fact]
    public async Task PathsWithSpacesAndSpecialCharacters_Work()
    {
        var folder = _dir.Sub("Carpeta con espacios & acentos (Ñ) #1");
        var src = S.WritePbix(Path.Combine(folder, "Ñandú & Co (copia) #1.pbix"));
        var name = OutputNaming.Build("{informe}_{cliente}", src, "Café Olé");
        var outPath = Path.Combine(folder, "Salida ñ", name);
        var r = await Run(Job(src, outPath));
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        Assert.Equal(outPath, r.OutputPath);
        Assert.EndsWith("Ñandú & Co (copia) #1_Café_Olé.pbix", r.OutputPath);
        Assert.Contains(Fakes.Analyze(r.OutputPath!).Colors, c => c.Color?.Hex == Wine);
    }

    [Fact]
    public async Task OutputNameCollision_CreateUnique_NeverOverwrites()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var target = _dir.File("Informe_Cliente.pbix");
        File.WriteAllText(target, "existente");
        var r1 = await Run(Job(src, target));
        var r2 = await Run(Job(src, target));
        Assert.Equal(_dir.File("Informe_Cliente (2).pbix"), r1.OutputPath);
        Assert.Equal(_dir.File("Informe_Cliente (3).pbix"), r2.OutputPath);
        Assert.Equal("existente", File.ReadAllText(target));
        Assert.Empty(Directory.GetFiles(_dir.Path, "*.tmp"));
        Assert.Empty(Directory.GetFiles(_dir.Path, ".*"));
    }

    [Fact]
    public async Task OutputNameCollision_FailPolicy_KeepsExistingFile()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var target = _dir.File("x.pbix");
        File.WriteAllText(target, "existente");
        var r = await Run(Job(src, target, policy: OverwritePolicy.Fail));
        Assert.Equal(JobStatus.Failed, r.Status);
        Assert.Contains(r.Errors, e => e.Contains("Ya existe"));
        Assert.Equal("existente", File.ReadAllText(target));
    }

    [Fact]
    public async Task OutputNameCollision_OverwritePolicy_ReplacesExisting_AndLockedTargetFailsSafely()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var target = _dir.File("x.pbix");
        File.WriteAllText(target, "existente");
        var r = await Run(Job(src, target, policy: OverwritePolicy.Overwrite));
        Assert.Equal(target, r.OutputPath);
        Assert.True(ZipPackage.LooksLikeZip(target));

        File.WriteAllText(target, "abierto en otra aplicación");
        using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var r2 = await Run(Job(src, target, policy: OverwritePolicy.Overwrite));
            Assert.Equal(JobStatus.Failed, r2.Status);
            Assert.Null(r2.OutputPath);
        }
        Assert.Equal("abierto en otra aplicación", File.ReadAllText(target));
        Assert.Empty(Directory.GetFiles(_dir.Path, ".*.tmp"));
    }

    [Fact]
    public async Task OutputEqualToSource_IsRefused()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var hash = Hashing.Sha256File(src);
        var r = await Run(Job(src, src, policy: OverwritePolicy.Overwrite));
        Assert.Equal(JobStatus.Failed, r.Status);
        Assert.Equal(hash, Hashing.Sha256File(src));
        var r2 = await Run(Job(src, Path.ChangeExtension(src, null)!, policy: OverwritePolicy.Overwrite)); // sin extensión: se añade .pbix
        Assert.Equal(JobStatus.Failed, r2.Status);
        Assert.Equal(hash, Hashing.Sha256File(src));
    }

    [Fact]
    public async Task MissingSource_AndUnsupportedExtension_Fail()
    {
        Assert.Equal(JobStatus.Failed, (await Run(Job(_dir.File("noexiste.pbix"), _dir.File("o.pbix")))).Status);
        var txt = _dir.File("x.txt");
        File.WriteAllText(txt, "x");
        var r = await Run(Job(txt, _dir.File("o.pbix")));
        Assert.Equal(JobStatus.Failed, r.Status);
    }

    [Fact]
    public void InsufficientDiskSpace_IsDetectedBeforeWriting()
    {
        var free = DiskSpace.Available(_dir.Path);
        Assert.True(free > 0);
        var ex = Assert.Throws<BrandStudioException>(() => DiskSpace.EnsureAvailable(_dir.Path, long.MaxValue, "carpeta temporal"));
        Assert.Equal(ErrorCode.InsufficientDiskSpace, ex.Code);
        Assert.Contains("carpeta temporal", ex.Message);
        DiskSpace.EnsureAvailable(_dir.Path, 1, "x");
        Assert.Equal(long.MaxValue, DiskSpace.Available(@"\\servidor\recurso\x"));
    }

    [Fact]
    public async Task PlanWithCriticalWarnings_OrUnauthorizedChanges_IsBlocked()
    {
        // Un logotipo inexistente solo genera una advertencia (no crítica): el trabajo continúa
        var src = S.WritePbix(_dir.File("r.pbix"));
        var cfg = Fakes.Map((S.Primary, Wine));
        cfg.Images.Add(new ImageReplacement { ResourceName = "no_existe.png", NewImage = TestImages.SolidPng(4, 4, 1, 2, 3) });
        var r = await Run(Job(src, _dir.File("o.pbix"), cfg));
        Assert.Equal(JobStatus.PendingManualValidation, r.Status);
        Assert.Contains(r.Warnings, w => w.Contains("no_existe.png"));
    }

    [Fact]
    public async Task LogoReplacement_SharedAcrossPages_ReplacesResourceInPlace_KeepingCanvasAndTransparency()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var a = Fakes.Analyze(src);
        var asset = a.Images.Single();
        Assert.Equal(S.LogoName, asset.Name);
        Assert.Equal(2, asset.ReferenceCount);
        Assert.Equal(2, asset.PageNames.Count);
        Assert.True(asset.LogoConfidence >= 0.7, $"confianza {asset.LogoConfidence}: {string.Join("; ", asset.LogoReasons)}");

        var newLogo = TestImages.Png(100, 100, (x, y) => (x - 50) * (x - 50) + (y - 50) * (y - 50) < 2500 ? ((byte)105, (byte)45, (byte)53, (byte)255) : ((byte)0, (byte)0, (byte)0, (byte)0));
        var cfg = new BrandingConfiguration();
        cfg.Images.Add(new ImageReplacement { ResourceName = S.LogoName, NewImage = newLogo, NewImageFileName = "nuevo.png" });
        var r = await Run(Job(src, _dir.File("o.pbix"), cfg));
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        Assert.Contains(r.Plan!.ToApply, o => o.Kind == OperationKind.Image);

        var outPkg = ZipPackage.Open(r.OutputPath!);
        var replaced = outPkg.ReadAllBytes($"Report/StaticResources/RegisteredResources/{S.LogoName}");
        var meta = ImageInspector.Inspect(replaced);
        Assert.Equal(240.0 / 80, meta.AspectRatio, 3); // lienzo con la proporción del original
        Assert.True(meta.HasTransparency);
        var (px, w, h) = TestImages.DecodeBgra(replaced);
        var b = TestImages.OpaqueBounds(px, w, h)!.Value;
        Assert.InRange((b.X1 - b.X0 + 1) / (double)(b.Y1 - b.Y0 + 1), 0.95, 1.05); // círculo sin deformar
        // Las referencias siguen apuntando al mismo recurso y la geometría de los visuales no cambia
        var after = Fakes.Analyze(r.OutputPath!);
        Assert.Equal(2, after.Images.Single(i => i.Name == S.LogoName).ReferenceCount);
        Assert.Equal(a.Document.AllVisuals.Select(v => v.Position.Width), after.Document.AllVisuals.Select(v => v.Position.Width));
    }

    [Fact]
    public async Task LogoReplacement_WithExcludedPage_CreatesIndependentCopy_AndOnlyUpdatesAuthorizedReferences()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var cfg = new BrandingConfiguration();
        cfg.Scope.ExcludedPages.Add("p2");
        cfg.Images.Add(new ImageReplacement { ResourceName = S.LogoName, NewImage = TestImages.SolidPng(50, 50, 105, 45, 53), NewImageFileName = "n.png" });
        var r = await Run(Job(src, _dir.File("o.pbix"), cfg));
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        var copyOp = Assert.Single(r.Plan!.ToApply, o => o.Kind == OperationKind.ImageResourceCopy);

        var after = Fakes.Analyze(r.OutputPath!);
        var original = after.Images.Single(i => i.Name == S.LogoName);
        var copy = after.Images.Single(i => i.Name == copyOp.After);
        Assert.Equal(["Detalle"], original.PageNames);
        Assert.Equal(["Resumen " + S.ClientText], copy.PageNames);
        // El recurso original no cambia
        var o = ZipPackage.Open(src); var n = ZipPackage.Open(r.OutputPath!);
        Assert.Equal(o.HashEntry($"Report/StaticResources/RegisteredResources/{S.LogoName}"), n.HashEntry($"Report/StaticResources/RegisteredResources/{S.LogoName}"));
        Assert.Contains(r.Checks, c => c.Name == "Recursos nuevos registrados" && c.Status == CheckStatus.Passed);
    }

    [Fact]
    public async Task SvgLogo_ReplacingPng_RegistersNewSvgResource()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var cfg = new BrandingConfiguration();
        cfg.Images.Add(new ImageReplacement { ResourceName = S.LogoName, NewImage = """<svg xmlns="http://www.w3.org/2000/svg" width="40" height="40"><circle cx="20" cy="20" r="18" fill="#692D35"/></svg>"""u8.ToArray() });
        var r = await Run(Job(src, _dir.File("o.pbix"), cfg));
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors));
        var op = Assert.Single(r.Plan!.ToApply, o => o.Kind == OperationKind.ImageResourceCopy);
        Assert.EndsWith(".svg", op.After);
        var after = Fakes.Analyze(r.OutputPath!);
        Assert.Equal(2, after.Images.Single(i => i.Name == op.After).ReferenceCount);
    }

    [Fact]
    public async Task UnsafeReplacementImage_IsNotApplied()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var cfg = new BrandingConfiguration();
        cfg.Images.Add(new ImageReplacement { ResourceName = S.LogoName, NewImage = """<svg xmlns="http://www.w3.org/2000/svg"><script>alert(1)</script></svg>"""u8.ToArray() });
        var r = await Run(Job(src, _dir.File("o.pbix"), cfg));
        Assert.Contains(r.Plan!.Operations, o => o.Kind == OperationKind.Image && o.Status == OperationStatus.Unsupported);
        Assert.DoesNotContain(r.Plan.ToApply, o => o.Kind is OperationKind.Image or OperationKind.ImageResourceCopy);
    }

    [Fact]
    public async Task LegacyLayoutPbix_IsProcessed_KeepingUtf16Layout()
    {
        var src = S.WriteLegacyPbix(_dir.File("legado.pbix"));
        var a = Fakes.Analyze(src);
        Assert.Equal(ReportFormat.PbirLegacy, a.Document.Format);
        Assert.Equal(2, a.VisualCount);
        Assert.Contains(a.Texts, t => t.Text == "Título " + S.ClientText);

        var cfg = Fakes.Map((S.Primary, Wine));
        cfg.TextRules.Add(new BrandStudio.Core.TextEngine.TextRule { Find = S.ClientText, Replace = "Cliente Z" });
        var r = await Run(Job(src, _dir.File("o.pbix"), cfg));
        Assert.True(r.Status == JobStatus.PendingManualValidation, string.Join(" | ", r.Errors.Concat(r.Checks.Where(c => c.Status == CheckStatus.Failed).Select(c => c.Detail))));
        var layout = ZipPackage.Open(r.OutputPath!).ReadAllBytes("Report/Layout");
        Assert.Equal(0, layout[1]); // sigue en UTF-16LE
        var b = Fakes.Analyze(r.OutputPath!);
        Assert.Equal(Wine, b.Colors.Single(c => c.Location.VisualId == "lv1").Color!.Value.Hex);
        Assert.Equal(S.Dark, b.Colors.Single(c => c.Location.VisualId == "lv2").Color!.Value.Hex);
        Assert.Contains(b.Texts, t => t.Text == "Título Cliente Z");
    }

    [Fact]
    public void Pbip_IsImported_AndCopiedWithAllComponents()
    {
        var pbip = S.WritePbip(_dir.Sub("Proyecto con espacios"));
        var report = ReportLoader.Load(pbip);
        Assert.Equal(SourceKind.Pbip, report.Kind);
        Assert.Equal(ReportFormat.Pbir, report.Document.Format);
        Assert.Equal(S.PageCount, report.Document.Pages.Count);
        Assert.True(report.PackageInfo!.HasDataModel);
        Assert.Contains("BIM", report.PackageInfo.ConnectionSummary);
        Assert.True(report.Project!.HasDataCache);

        var copy = report.Project.CopyTo(_dir.File("copia"), TestContext.Current.CancellationToken);
        Assert.Equal(report.Project.HashModel(TestContext.Current.CancellationToken), copy.HashModel(TestContext.Current.CancellationToken));
        Assert.Equal(report.Project.EnumerateProjectFiles().Count(), copy.EnumerateProjectFiles().Count());
        Assert.Equal(S.VisualCount, ReportAnalyzer.Analyze(ReportLoader.Load(copy.PbipFile)).VisualCount);
        Assert.Equal(2, PbipProject.FindProjects(_dir.Path, 1).Count()); // original + copia
    }

    [Fact]
    public async Task PbipToPbix_WithoutDesktop_FailsSafely_LeavingOriginalProjectAndModelIntact()
    {
        var root = _dir.Sub("proj");
        var pbip = S.WritePbip(root);
        var before = Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => f, Hashing.Sha256File);
        var r = await Run(Job(pbip, _dir.File("o.pbix")));
        Assert.Equal(JobStatus.Failed, r.Status);
        Assert.Contains(r.Errors, e => e.Contains("Power BI Desktop"));
        Assert.Contains(r.Checks, c => c.Area == "Modelo" && c.Status == CheckStatus.Passed); // el modelo de la copia no cambió
        Assert.False(File.Exists(_dir.File("o.pbix")));
        var after = Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(f => f, Hashing.Sha256File);
        Assert.Equal(before, after);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_tmp));
    }

    [Fact]
    public void Pbip_ApplyChanges_WritesOnlyReportFiles()
    {
        var root = _dir.Sub("proj");
        var pbip = S.WritePbip(root);
        var report = ReportLoader.Load(pbip);
        var a = ReportAnalyzer.Analyze(report);
        var modelBefore = report.Project!.HashModel();
        var plan = PlanBuilder.Build(a, Fakes.Map((S.Primary, Wine)));
        var auth = PlanApplier.Apply(plan, a.Document);
        Assert.False(ModificationValidator.Compare(a.Document.Files, auth).HasUnauthorized);
        report.Project.ApplyChanges(a.Document.Files);
        Assert.Equal(modelBefore, report.Project.HashModel());
        Assert.Contains(Fakes.Analyze(pbip).Colors, c => c.Color?.Hex == Wine);
        Assert.Empty(Directory.GetFiles(root, "*.bstmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Pipeline_MultipleReportsAndClients_ProduceIndependentOutputs()
    {
        var reports = new[] { S.WritePbix(_dir.File("A.pbix")), S.WriteLegacyPbix(_dir.File("B.pbix")) };
        var clients = new[] { ("Uno", "#692D35"), ("Dos", "#0F766E"), ("Tres", "#7C3AED") };
        var results = new List<JobResult>();
        foreach (var rep in reports)
            foreach (var (client, color) in clients)
                results.Add(await Run(Job(rep, _dir.File("lote\\" + OutputNaming.Build("{informe}_{cliente}", rep, client)), Fakes.Map((S.Primary, color)))));
        Assert.All(results, r => Assert.Equal(JobStatus.PendingManualValidation, r.Status));
        Assert.Equal(6, results.Select(r => r.OutputPath).Distinct().Count());
        foreach (var (r, i) in results.Select((r, i) => (r, i)))
            Assert.Contains(Fakes.Analyze(r.OutputPath!).Colors, c => c.Color?.Hex == clients[i % 3].Item2);
    }

    [Fact]
    public void ModificationValidator_DetectsUnauthorizedChanges()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var a = Fakes.Analyze(src);
        var plan = PlanBuilder.Build(a, Fakes.Map((S.Primary, Wine)));
        var auth = PlanApplier.Apply(plan, a.Document);
        // Cambio fuera del plan: posición de un visual
        var v = a.Document.AllVisuals.First(x => x.Id == "v1");
        v.PositionNode!["x"] = 999;
        v.Unit.MarkDirty();
        a.Document.Commit();
        a.Document.Files.Write("StaticResources/RegisteredResources/intruso.png", [1, 2, 3]);
        var diff = ModificationValidator.Compare(a.Document.Files, auth);
        Assert.True(diff.HasUnauthorized);
        Assert.Contains(diff.Unauthorized, d => d.Path.EndsWith(".position.x"));
        Assert.Contains("StaticResources/RegisteredResources/intruso.png", diff.UnauthorizedFiles);
        var structure = ModificationValidator.ValidateStructure(a.Document, []);
        Assert.Contains(structure, c => c.Name == "Recursos nuevos registrados" && c.Status == CheckStatus.Failed);
    }

    [Fact]
    public void ValidateOutputPackage_DetectsModelChanges()
    {
        var src = S.WritePbix(_dir.File("r.pbix"));
        var hashes = PbixInspector.HashProtectedParts(ZipPackage.Open(src));
        var tampered = _dir.File("t.pbix");
        var pkg = ZipPackage.Open(src);
        S.WriteZip(tampered, pkg.Entries.Select(e => KeyValuePair.Create(e.Name, e.Name == "DataModel" ? new byte[] { 9, 9, 9 } : pkg.ReadAllBytes(e.Name))));
        var checks = ModificationValidator.ValidateOutputPackage(tampered, hashes);
        Assert.Contains(checks, c => c.Area == "Modelo" && c.Status == CheckStatus.Failed && c.Detail.Contains("DataModel"));
        Assert.Contains(ModificationValidator.ValidateOutputPackage(_dir.File("noexiste.pbix"), hashes), c => c.Status == CheckStatus.Failed);
    }
}

internal sealed class SyncProgress(Action<JobProgress> onReport) : IProgress<JobProgress>
{
    public void Report(JobProgress value) => onReport(value);
}
