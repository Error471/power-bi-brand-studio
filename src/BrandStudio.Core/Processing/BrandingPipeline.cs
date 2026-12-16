using System.Diagnostics;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Pbip;
using BrandStudio.Core.PowerBI.Pbix;
using BrandStudio.Core.Validation;

namespace BrandStudio.Core.Processing;

public enum ValidationLevel
{
    /// <summary>Validación estructural, de modificaciones y del modelo (sin Power BI Desktop).</summary>
    Structural,
    /// <summary>Además, abre el PBIX final en Power BI Desktop para detectar errores de apertura.</summary>
    OpenInDesktop,
    /// <summary>Además, guarda el resultado con Power BI Desktop para regenerar sus partes de seguridad (recomendado).</summary>
    OpenAndSaveInDesktop,
}

public enum OverwritePolicy { CreateUnique, Overwrite, Fail }

public enum JobStatus { Pending, Running, Validated, CompletedWithWarnings, PendingManualValidation, Failed, Cancelled, Skipped, WaitingForUser }

public enum JobPhase
{
    Queued, ValidatingInput, PreparingWorkspace, DetectingDesktop, LoadingReport, Analyzing, Planning, Applying,
    ValidatingChanges, ValidatingModel, BuildingPbix, ValidatingOutput, DesktopValidation, Publishing, Reporting, CleaningUp, Done,
}

public static class JobLabels
{
    public static string Status(JobStatus s) => s switch
    {
        JobStatus.Pending => "Pendiente",
        JobStatus.Running => "En curso",
        JobStatus.Validated => "Validado correctamente",
        JobStatus.CompletedWithWarnings => "Generado con advertencias",
        JobStatus.PendingManualValidation => "Generado pendiente de validación manual",
        JobStatus.Failed => "Fallido",
        JobStatus.Cancelled => "Cancelado",
        JobStatus.Skipped => "Omitido",
        JobStatus.WaitingForUser => "Requiere intervención",
        _ => s.ToString(),
    };

    /// <summary>Etiqueta breve para insignias en listas compactas.</summary>
    public static string ShortStatus(JobStatus s) => s switch
    {
        JobStatus.Validated => "Validado",
        JobStatus.CompletedWithWarnings => "Con advertencias",
        JobStatus.PendingManualValidation => "Validación manual",
        _ => Status(s),
    };

    public static string Phase(JobPhase p) => p switch
    {
        JobPhase.Queued => "En cola",
        JobPhase.ValidatingInput => "Validando el archivo de entrada",
        JobPhase.PreparingWorkspace => "Creando copia de trabajo aislada",
        JobPhase.DetectingDesktop => "Detectando Power BI Desktop",
        JobPhase.LoadingReport => "Leyendo la estructura del informe",
        JobPhase.Analyzing => "Analizando páginas, visuales, colores, imágenes y textos",
        JobPhase.Planning => "Generando el plan de cambios",
        JobPhase.Applying => "Aplicando las modificaciones autorizadas",
        JobPhase.ValidatingChanges => "Verificando que solo cambian propiedades autorizadas",
        JobPhase.ValidatingModel => "Comparando el modelo semántico con el original",
        JobPhase.BuildingPbix => "Generando el PBIX",
        JobPhase.ValidatingOutput => "Validando el archivo generado",
        JobPhase.DesktopValidation => "Validando en Power BI Desktop",
        JobPhase.Publishing => "Guardando el resultado",
        JobPhase.Reporting => "Generando el informe de modificaciones",
        JobPhase.CleaningUp => "Limpiando archivos temporales",
        JobPhase.Done => "Finalizado",
        _ => p.ToString(),
    };
}

public sealed record JobProgress(JobPhase Phase, double Percent, string Message);

public sealed class BrandingJob
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..12];
    public required string SourcePath { get; init; }
    public required string OutputPath { get; set; }
    public string ClientName { get; init; } = "";
    public string? ProfileId { get; init; }
    public string ProfileName { get; init; } = "";
    public required BrandingConfiguration Configuration { get; init; }
    public ValidationLevel ValidationLevel { get; init; } = ValidationLevel.Structural;
    public OverwritePolicy OverwritePolicy { get; init; } = OverwritePolicy.CreateUnique;
    public bool KeepTempOnError { get; init; }
    public TimeSpan DesktopTimeout { get; init; } = TimeSpan.FromMinutes(4);
}

public sealed class JobResult
{
    public required BrandingJob Job { get; init; }
    public JobStatus Status { get; set; } = JobStatus.Pending;
    public string? OutputPath { get; set; }
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.Now;
    public TimeSpan Duration { get; set; }
    public string AppVersion { get; init; } = typeof(JobResult).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";
    public string? DesktopVersion { get; set; }
    public string SourceFormat { get; set; } = "";
    public ChangePlan? Plan { get; set; }
    public ModificationReport? Diff { get; set; }
    public List<ValidationCheck> Checks { get; } = [];
    public List<string> Warnings { get; } = [];
    public List<string> Errors { get; } = [];
    public List<ContrastIssue> Contrast { get; } = [];
    public int PagesAnalyzed { get; set; }
    public int VisualsAnalyzed { get; set; }
    public string? WorkDirectory { get; set; }
    public string StatusLabel => JobLabels.Status(Status);
    public int ModificationCount => Plan?.ApplyCount ?? 0;
}

/// <summary>
/// Flujo transaccional de personalización. Trabaja siempre sobre una copia aislada; el archivo original nunca se modifica
/// y el resultado solo se publica en la ruta definitiva tras superar las validaciones exigidas.
/// </summary>
public sealed class BrandingPipeline
{
    private readonly IDesktopService? _desktop;
    private readonly string _tempRoot;
    private static readonly SemaphoreSlim DesktopGate = new(1, 1);

    public BrandingPipeline(string tempRoot, IDesktopService? desktop)
    {
        _tempRoot = tempRoot;
        _desktop = desktop;
    }

    public Func<InterventionRequest, Task<bool>>? OnIntervention { get; set; }

    public async Task<JobResult> RunAsync(BrandingJob job, IProgress<JobProgress>? progress, CancellationToken ct)
    {
        var result = new JobResult { Job = job, Status = JobStatus.Running };
        var sw = Stopwatch.StartNew();
        var work = Path.Combine(_tempRoot, "job_" + job.Id);
        result.WorkDirectory = work;
        void Report(JobPhase phase, double pct, string? msg = null) => progress?.Report(new JobProgress(phase, pct, msg ?? JobLabels.Phase(phase)));
        var success = false;
        try
        {
            // 1-2. Validación de entrada
            Report(JobPhase.ValidatingInput, 2);
            var src = Path.GetFullPath(job.SourcePath);
            if (!File.Exists(src)) throw new BrandStudioException(ErrorCode.FileNotFound, "No se encuentra el informe original.");
            if (!ReportLoader.IsSupportedInput(src)) throw new BrandStudioException(ErrorCode.UnsupportedFormat, "Formato no admitido.");
            var isPbip = src.EndsWith(".pbip", StringComparison.OrdinalIgnoreCase);
            var originalHash = isPbip ? null : Hashing.Sha256File(src);
            var finalOut = Path.GetFullPath(job.OutputPath);
            if (!finalOut.EndsWith(".pbix", StringComparison.OrdinalIgnoreCase)) finalOut += ".pbix";
            if (string.Equals(finalOut, src, StringComparison.OrdinalIgnoreCase))
                throw new BrandStudioException(ErrorCode.OutputExists, "La ruta de salida coincide con el informe original. El original nunca se sobrescribe.");
            if (File.Exists(finalOut) && job.OverwritePolicy == OverwritePolicy.Fail)
                throw new BrandStudioException(ErrorCode.OutputExists, $"Ya existe un archivo con el nombre {Path.GetFileName(finalOut)}.");
            ct.ThrowIfCancellationRequested();

            // 3. Copia de trabajo aislada
            Report(JobPhase.PreparingWorkspace, 6);
            Directory.CreateDirectory(work);
            var inputSize = isPbip ? PbipProject.Open(src).EnumerateProjectFiles().Sum(f => new FileInfo(f).Length) : new FileInfo(src).Length;
            DiskSpace.EnsureAvailable(work, inputSize * 3 + 64L * 1024 * 1024, "carpeta temporal");
            DiskSpace.EnsureAvailable(Path.GetDirectoryName(finalOut)!, inputSize + 32L * 1024 * 1024, "carpeta de destino");
            string workInput;
            PbipProject? project = null;
            if (isPbip)
            {
                project = PbipProject.Open(src).CopyTo(Path.Combine(work, "project"), ct);
                workInput = project.PbipFile;
            }
            else
            {
                workInput = Path.Combine(work, "source.pbix");
                await CopyFileAsync(src, workInput, ct);
                if (Hashing.Sha256File(workInput) != originalHash) throw new BrandStudioException(ErrorCode.CorruptFile, "La copia de trabajo no coincide con el original.");
            }

            // 4. Power BI Desktop
            Report(JobPhase.DetectingDesktop, 10);
            var install = _desktop?.Detect();
            result.DesktopVersion = install?.IsInstalled == true ? $"{install.Version} ({install.EditionLabel})" : null;

            // 6-7. Análisis
            Report(JobPhase.LoadingReport, 14);
            var report = ReportLoader.Load(workInput);
            result.SourceFormat = $"{(isPbip ? "PBIP" : "PBIX")} · {(report.Document.Format == ReportFormat.Pbir ? "PBIR" : "PBIR-Legacy")}";
            if (report.PackageInfo?.SensitivityLabel != null) result.Warnings.Add($"Etiqueta de confidencialidad detectada («{report.PackageInfo.SensitivityLabel}»): se conserva sin cambios.");
            Report(JobPhase.Analyzing, 20);
            var analysis = ReportAnalyzer.Analyze(report, job.Configuration.IncludePageNamesInText, ct);
            result.PagesAnalyzed = analysis.Document.Pages.Count;
            result.VisualsAnalyzed = analysis.Document.AllVisuals.Count();
            result.Warnings.AddRange(analysis.Warnings);
            ct.ThrowIfCancellationRequested();

            // 15-16. Plan (simulación)
            Report(JobPhase.Planning, 30);
            var plan = PlanBuilder.Build(analysis, job.Configuration);
            result.Plan = plan;
            foreach (var w in plan.Warnings) result.Warnings.Add(w.Message);
            result.Contrast.AddRange(ContrastAnalyzer.Analyze(analysis, plan, job.Configuration).Where(c => c.Result == ContrastResult.Fail));
            if (plan.HasCritical) throw new BrandStudioException(ErrorCode.ValidationFailed, "El plan contiene advertencias críticas: " + string.Join(" ", plan.Warnings.Where(w => w.Severity == WarningSeverity.Critical).Select(w => w.Message)));
            if (plan.ApplyCount == 0) result.Warnings.Add("El plan no contiene modificaciones aplicables: el informe generado será equivalente al original.");
            ct.ThrowIfCancellationRequested();

            // 17. Aplicación
            Report(JobPhase.Applying, 38);
            var authorized = PlanApplier.Apply(plan, analysis.Document);

            // 18. Validación de modificaciones
            Report(JobPhase.ValidatingChanges, 44);
            var diff = ModificationValidator.Compare(analysis.Document.Files, authorized, ct);
            result.Diff = diff;
            var unauthorized = diff.Unauthorized.Count() + diff.UnauthorizedFiles.Count;
            result.Checks.Add(new ValidationCheck("Modificaciones", "Solo cambios autorizados",
                unauthorized == 0 ? CheckStatus.Passed : CheckStatus.Failed,
                unauthorized == 0 ? $"{diff.Differences.Count} diferencia(s), todas autorizadas por el plan."
                    : $"{unauthorized} modificación(es) no autorizada(s): " + string.Join("; ", diff.Unauthorized.Take(5).Select(d => d.FileKey + " " + d.Path).Concat(diff.UnauthorizedFiles.Take(5)))));
            if (unauthorized > 0) throw new BrandStudioException(ErrorCode.UnauthorizedModification, "Se detectaron modificaciones no autorizadas; el resultado se bloquea.");
            result.Checks.AddRange(ModificationValidator.ValidateStructure(analysis.Document, []));
            result.Checks.Add(VerifyProtections(analysis, plan));
            if (result.Checks.Any(c => c.Status == CheckStatus.Failed))
                throw new BrandStudioException(ErrorCode.ValidationFailed, "La validación estructural ha fallado: " + string.Join(" ", result.Checks.Where(c => c.Status == CheckStatus.Failed).Select(c => c.Detail)));
            ct.ThrowIfCancellationRequested();

            var produced = Path.Combine(work, "output.pbix");
            var manualPending = false;
            if (!isPbip)
            {
                // 19-21. PBIX → PBIX: reescritura directa; el modelo y los datos se copian byte a byte
                Report(JobPhase.ValidatingModel, 50);
                var protectedHashes = PbixInspector.HashProtectedParts(report.Package!, ct);
                Report(JobPhase.BuildingPbix, 56);
                var write = PbixWriter.Write(report.Package!, analysis.Document, produced, ct);
                if (write.SecurityBindingsRemoved)
                    result.Warnings.Add("La definición del informe ha cambiado: se ha omitido la parte SecurityBindings del paquete, que Power BI Desktop regenera al guardar.");
                Report(JobPhase.ValidatingOutput, 66);
                result.Checks.AddRange(ModificationValidator.ValidateOutputPackage(produced, protectedHashes, ct));
                result.Checks.Add(VerifyReanalysis(produced, plan));
                if (result.Checks.Any(c => c.Status == CheckStatus.Failed))
                    throw new BrandStudioException(ErrorCode.ValidationFailed, "El PBIX generado no supera la validación.");

                // Validación en Power BI Desktop
                if (job.ValidationLevel != ValidationLevel.Structural)
                {
                    Report(JobPhase.DesktopValidation, 72);
                    manualPending = !await ValidateInDesktopAsync(job, result, produced, protectedHashes, write.SecurityBindingsRemoved, ct);
                }
                else
                {
                    manualPending = true;
                    result.Checks.Add(new ValidationCheck("Power BI Desktop", "Apertura en Power BI Desktop", CheckStatus.Skipped, "Nivel de validación estructural: abra el informe en Power BI Desktop para validarlo."));
                }
            }
            else
            {
                // PBIP → PBIX: se escriben los cambios en la copia del proyecto y Power BI Desktop la guarda como PBIX
                Report(JobPhase.ValidatingModel, 50);
                var before = PbipProject.Open(src).HashModel(ct);
                project!.ApplyChanges(analysis.Document.Files);
                var after = project.HashModel(ct);
                var same = before.Count == after.Count && before.All(kv => after.TryGetValue(kv.Key, out var h) && h == kv.Value);
                result.Checks.Add(new ValidationCheck("Modelo", "Definición y caché del modelo semántico (PBIP)", same ? CheckStatus.Passed : CheckStatus.Failed,
                    same ? $"{before.Count} archivo(s) del modelo idénticos al original (SHA-256)." : "Los archivos del modelo difieren del original."));
                if (!same) throw new BrandStudioException(ErrorCode.ValidationFailed, "El modelo semántico de la copia difiere del original.");
                if (!project.HasDataCache && project.SemanticModelFolder != null)
                    result.Warnings.Add("El proyecto no incluye la caché de datos (.pbi/cache.abf): el PBIX generado no contendrá datos importados hasta actualizar.");
                Report(JobPhase.BuildingPbix, 56);
                if (_desktop is null || install?.IsInstalled != true)
                    throw new BrandStudioException(ErrorCode.PowerBINotInstalled, "La conversión de PBIP a PBIX requiere Power BI Desktop. Instálelo o utilice el modo asistido.");
                DesktopResult save;
                await DesktopGate.WaitAsync(ct);
                try { save = await _desktop.SaveProjectAsPbixAsync(project.PbipFile, produced, job.DesktopTimeout, OnIntervention, ct); }
                finally { DesktopGate.Release(); }
                result.Checks.Add(new ValidationCheck("Power BI Desktop", "Conversión PBIP → PBIX", save.Success ? CheckStatus.Passed : CheckStatus.Failed, save.Message));
                if (!save.Success)
                    throw new BrandStudioException(save.Outcome == DesktopOutcome.InterventionRequired ? ErrorCode.ManualInterventionRequired : ErrorCode.AutomationFailed, save.Message);
                Report(JobPhase.ValidatingOutput, 70);
                var pkg = ZipPackage.Open(produced);
                var crc = pkg.VerifyCrc(ct);
                result.Checks.Add(new ValidationCheck("Archivo", "Integridad del paquete (CRC)", crc.Count == 0 ? CheckStatus.Passed : CheckStatus.Failed, crc.Count == 0 ? $"{pkg.Entries.Count} entradas verificadas." : string.Join(", ", crc)));
                var info = PbixInspector.Inspect(pkg);
                var cacheSize = project.HasDataCache ? new FileInfo(Path.Combine(project.SemanticModelFolder!, ".pbi", "cache.abf")).Length : 0;
                result.Checks.Add(new ValidationCheck("Modelo", "Datos importados en el PBIX", info.HasDataModel ? CheckStatus.Warning : CheckStatus.Failed,
                    info.HasDataModel ? $"El PBIX contiene el modelo con datos ({info.DataModelSize:N0} bytes; caché del proyecto {cacheSize:N0} bytes). Power BI Desktop vuelve a serializar el modelo al guardar, por lo que no puede compararse byte a byte: revise los valores en el informe."
                        : "El PBIX generado no contiene el modelo de datos."));
                result.Checks.Add(VerifyReanalysis(produced, plan));
                if (result.Checks.Any(c => c.Status == CheckStatus.Failed)) throw new BrandStudioException(ErrorCode.ValidationFailed, "El PBIX generado no supera la validación.");
                result.Checks.Add(new ValidationCheck("Power BI Desktop", "Apertura en Power BI Desktop", CheckStatus.Passed, "Power BI Desktop abrió el proyecto modificado y generó el PBIX sin errores."));
            }
            ct.ThrowIfCancellationRequested();

            // 22. Publicación atómica
            Report(JobPhase.Publishing, 90);
            result.OutputPath = Publish(produced, finalOut, job.OverwritePolicy);

            // Comprobación final: el original permanece intacto
            if (originalHash != null)
            {
                var intact = Hashing.Sha256File(src) == originalHash;
                result.Checks.Add(new ValidationCheck("Original", "Informe original intacto", intact ? CheckStatus.Passed : CheckStatus.Failed,
                    intact ? "El archivo original no se ha modificado (SHA-256 idéntico)." : "El archivo original ha cambiado durante el proceso."));
            }

            result.Status = result.Checks.Any(c => c.Status == CheckStatus.Failed) ? JobStatus.Failed
                : manualPending ? JobStatus.PendingManualValidation
                : result.Checks.Any(c => c.Status == CheckStatus.Warning) || result.Warnings.Count > 0 || result.Contrast.Count > 0 ? JobStatus.CompletedWithWarnings
                : JobStatus.Validated;
            success = result.Status != JobStatus.Failed;
            Report(JobPhase.Done, 100, result.StatusLabel);
        }
        catch (OperationCanceledException)
        {
            result.Status = JobStatus.Cancelled;
            result.Errors.Add("Operación cancelada por el usuario. No se ha publicado ningún archivo.");
        }
        catch (BrandStudioException ex)
        {
            result.Status = ex.Code == ErrorCode.ManualInterventionRequired ? JobStatus.WaitingForUser : JobStatus.Failed;
            result.Errors.Add(ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            result.Status = JobStatus.Failed;
            result.Errors.Add(ex is UnauthorizedAccessException ? "Permisos insuficientes: " + ex.Message : "Error de E/S: " + ex.Message);
        }
        finally
        {
            sw.Stop();
            result.Duration = sw.Elapsed;
            progress?.Report(new JobProgress(JobPhase.CleaningUp, success ? 100 : 0, JobLabels.Phase(JobPhase.CleaningUp)));
            if (success || !job.KeepTempOnError) TryDelete(work);
            else result.Warnings.Add($"Se conservan los archivos temporales para diagnóstico en {work}.");
        }
        return result;
    }

    /// <summary>Validación y normalización en Power BI Desktop. Devuelve false si queda pendiente de validación manual.</summary>
    private async Task<bool> ValidateInDesktopAsync(BrandingJob job, JobResult result, string produced, Dictionary<string, string> protectedHashes, bool bindingsRemoved, CancellationToken ct)
    {
        var install = _desktop?.Detect();
        if (_desktop is null || install?.IsInstalled != true)
        {
            result.Checks.Add(new ValidationCheck("Power BI Desktop", "Apertura en Power BI Desktop", CheckStatus.Skipped, "Power BI Desktop no está instalado: el informe queda pendiente de validación manual."));
            return false;
        }
        await DesktopGate.WaitAsync(ct);
        try
        {
            if (job.ValidationLevel == ValidationLevel.OpenAndSaveInDesktop && bindingsRemoved)
            {
                var copy = produced + ".desktop.pbix";
                File.Copy(produced, copy, true);
                var save = await _desktop.OpenAndSaveAsync(copy, job.DesktopTimeout, OnIntervention, ct);
                if (save.Success)
                {
                    var pkg = ZipPackage.Open(copy);
                    var hashes = PbixInspector.HashProtectedParts(pkg, ct);
                    var dmSame = hashes.TryGetValue(PbixParts.DataModel, out var h) && protectedHashes.TryGetValue(PbixParts.DataModel, out var h0) && h == h0;
                    var crc = pkg.VerifyCrc(ct);
                    var reanalysis = VerifyReanalysis(copy, result.Plan!);
                    if (dmSame && crc.Count == 0 && reanalysis.Status == CheckStatus.Passed)
                    {
                        File.Copy(copy, produced, true);
                        result.Warnings.RemoveAll(w => w.StartsWith("La definición del informe ha cambiado", StringComparison.Ordinal));
                        result.Checks.Add(new ValidationCheck("Power BI Desktop", "Apertura y guardado en Power BI Desktop", CheckStatus.Passed,
                            $"Power BI Desktop abrió y guardó el informe sin errores ({save.Duration.TotalSeconds:0} s). El modelo de datos permanece idéntico (SHA-256) y las modificaciones están presentes."));
                        return true;
                    }
                    result.Checks.Add(new ValidationCheck("Power BI Desktop", "Guardado en Power BI Desktop", CheckStatus.Warning,
                        dmSame ? "El archivo guardado por Power BI Desktop no supera la verificación; se conserva la versión validada sin normalizar." : "Power BI Desktop modificó el modelo de datos al guardar; se conserva la versión sin normalizar, que mantiene el modelo idéntico."));
                }
                else if (save.Outcome == DesktopOutcome.OpenFailed)
                {
                    result.Checks.Add(new ValidationCheck("Power BI Desktop", "Apertura en Power BI Desktop", CheckStatus.Failed, save.Message));
                    return false;
                }
                else
                {
                    result.Checks.Add(new ValidationCheck("Power BI Desktop", "Apertura y guardado en Power BI Desktop", CheckStatus.Skipped, save.Message));
                    return false;
                }
            }
            var open = await _desktop.OpenAndValidateAsync(produced, job.DesktopTimeout, OnIntervention, ct);
            result.Checks.Add(new ValidationCheck("Power BI Desktop", "Apertura en Power BI Desktop",
                open.Outcome switch { DesktopOutcome.Opened => CheckStatus.Passed, DesktopOutcome.OpenFailed => CheckStatus.Failed, _ => CheckStatus.Skipped },
                open.Message));
            return open.Outcome == DesktopOutcome.Opened;
        }
        finally { DesktopGate.Release(); }
    }

    /// <summary>Reanaliza el PBIX producido y comprueba que contiene las modificaciones previstas.</summary>
    private static ValidationCheck VerifyReanalysis(string pbix, ChangePlan plan)
    {
        try
        {
            var re = ReportLoader.Load(pbix);
            var a = ReportAnalyzer.Analyze(re);
            var expectedColors = plan.ToApply.Where(o => o.Kind is OperationKind.Color or OperationKind.ThemeColor)
                .Select(o => ColorValue.TryParse(o.After, out var c) ? c.Hex : null).OfType<string>().Distinct().ToList();
            var present = a.Colors.Select(c => c.Color?.Hex).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            var missing = expectedColors.Where(c => !present.Contains(c)).ToList();
            var expectedTexts = plan.ToApply.Where(o => o.Kind is OperationKind.Text or OperationKind.PageName).Select(o => o.After).Distinct().ToList();
            var allText = a.Texts.Select(t => t.Text).ToHashSet();
            var missingTexts = expectedTexts.Where(t => !allText.Contains(t)).ToList();
            var ok = missing.Count == 0 && missingTexts.Count == 0;
            return new ValidationCheck("Modificaciones", "Modificaciones presentes en el PBIX", ok ? CheckStatus.Passed : CheckStatus.Failed,
                ok ? $"Reanálisis correcto: {a.Document.Pages.Count} páginas, {a.Document.AllVisuals.Count()} visuales; {expectedColors.Count} color(es) y {expectedTexts.Count} texto(s) nuevos presentes."
                   : $"No se encuentran en el resultado: {string.Join(", ", missing.Concat(missingTexts).Take(8))}");
        }
        catch (BrandStudioException ex)
        {
            return new ValidationCheck("Modificaciones", "Modificaciones presentes en el PBIX", CheckStatus.Failed, "El PBIX generado no se puede analizar: " + ex.Message);
        }
    }

    /// <summary>Verifica que los colores protegidos y el formato condicional no forman parte de las operaciones aplicadas.</summary>
    private static ValidationCheck VerifyProtections(ReportAnalysis analysis, ChangePlan plan)
    {
        var protectedOps = plan.Operations.Where(o => o.Status is OperationStatus.Protected or OperationStatus.Excluded).ToList();
        var applied = plan.ToApply.SelectMany(o => o.Authorized).ToList();
        var violated = protectedOps.Where(p => p.Authorized.Any(pa => applied.Any(a => a.FileKey == pa.FileKey && a.Path == pa.Path))).ToList();
        return new ValidationCheck("Protecciones", "Colores protegidos, exclusiones y formato condicional",
            violated.Count == 0 ? CheckStatus.Passed : CheckStatus.Failed,
            violated.Count == 0 ? $"{plan.ProtectedCount} elemento(s) protegido(s) y {plan.ExcludedCount} excluido(s) conservados sin cambios."
                : $"{violated.Count} elemento(s) protegido(s) afectado(s).");
    }

    private static string Publish(string produced, string finalOut, OverwritePolicy policy)
    {
        var dir = Path.GetDirectoryName(finalOut)!;
        Directory.CreateDirectory(dir);
        var target = finalOut;
        if (File.Exists(target))
        {
            if (policy == OverwritePolicy.Fail) throw new BrandStudioException(ErrorCode.OutputExists, $"Ya existe {Path.GetFileName(target)}.");
            if (policy == OverwritePolicy.CreateUnique) target = PathSafety.MakeUnique(target);
        }
        // Copia a un temporal en la misma carpeta y renombrado atómico
        var staging = Path.Combine(dir, "." + Path.GetFileName(target) + "." + Guid.NewGuid().ToString("N")[..6] + ".tmp");
        try
        {
            File.Copy(produced, staging, false);
            if (Hashing.Sha256File(staging) != Hashing.Sha256File(produced)) throw new BrandStudioException(ErrorCode.CorruptFile, "La copia del resultado no coincide con el archivo validado.");
            File.Move(staging, target, policy == OverwritePolicy.Overwrite);
        }
        catch (IOException ex) when (File.Exists(target) && policy == OverwritePolicy.Overwrite)
        {
            throw new BrandStudioException(ErrorCode.FileLocked, $"No se puede sobrescribir {Path.GetFileName(target)}: está abierto en otra aplicación.", ex);
        }
        finally
        {
            if (File.Exists(staging)) File.Delete(staging);
        }
        return target;
    }

    private static async Task CopyFileAsync(string src, string dst, CancellationToken ct)
    {
        await using var i = new FileStream(src, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, true);
        await using var o = new FileStream(dst, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 20, true);
        await i.CopyToAsync(o, ct);
    }

    public static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

public static class DiskSpace
{
    public static long Available(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path));
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) return long.MaxValue;
        try { return new DriveInfo(root).AvailableFreeSpace; }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException) { return long.MaxValue; }
    }

    public static void EnsureAvailable(string path, long required, string label)
    {
        var free = Available(path);
        if (free < required)
            throw new BrandStudioException(ErrorCode.InsufficientDiskSpace,
                $"Espacio insuficiente en la {label}: se necesitan {required / 1048576.0:N0} MB y hay {free / 1048576.0:N0} MB disponibles.");
    }
}
