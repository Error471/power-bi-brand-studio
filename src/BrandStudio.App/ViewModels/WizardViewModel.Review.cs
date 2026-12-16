using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using BrandStudio.App.Services;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Reporting;
using BrandStudio.Core.TextEngine;
using BrandStudio.Core.Validation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrandStudio.App.ViewModels;

public sealed record TextPreview(string Before, string After, int Count);
public sealed record LogoPreview(ImageRow Row);

public sealed partial class WizardViewModel
{
    // ---------- Plan ----------
    [ObservableProperty] private ChangePlan? _plan;
    [ObservableProperty] private bool _isPlanning;
    [ObservableProperty] private string _operationFilter = "Todas";
    [ObservableProperty] private string _operationSearch = "";
    [ObservableProperty] private string _reviewTab = "Resumen";
    public ObservableCollection<OperationRow> Operations { get; } = [];
    public ICollectionView OperationsView => _operationsView ??= CreateOpsView();
    private ICollectionView? _operationsView;
    public ObservableCollection<PlanWarning> PlanWarnings { get; } = [];
    public ObservableCollection<ContrastRow> ContrastRows { get; } = [];
    public ObservableCollection<MappingPreview> MappingPreviews { get; } = [];
    public ObservableCollection<TextPreview> TextPreviews { get; } = [];
    public ObservableCollection<ImageRow> LogoPreviews { get; } = [];
    public IReadOnlyList<string> OperationFilters { get; } = ["Todas", "Se aplicarán", "Protegidas", "Excluidas", "No admitidas", "Colores", "Imágenes", "Textos", "Tema"];
    private readonly HashSet<string> _disabledOps = [];
    private readonly List<ColorMapping> _contrastFixes = [];
    /// <summary>Correcciones de contraste limitadas a apariciones concretas (series de un visual): clave estable → color.</summary>
    private readonly Dictionary<string, string> _contrastOccurrenceFixes = new(StringComparer.Ordinal);
    private bool _planDirty = true;

    public int ApplyCount => Plan?.ApplyCount ?? 0;
    public int PlanProtected => Plan?.ProtectedCount ?? 0;
    public int PlanExcluded => Plan?.ExcludedCount ?? 0;
    public int AffectedPageCount => Plan?.AffectedPages.Count ?? 0;
    public int AffectedVisualCount => Plan?.AffectedVisuals ?? 0;
    public bool HasCritical => Plan?.HasCritical == true;
    public int ContrastFails => ContrastRows.Count(c => c.Result == ContrastResult.Fail);
    public int ContrastIndeterminate => ContrastRows.Count(c => c.Result == ContrastResult.Indeterminate);
    public int WarningCount => PlanWarnings.Count;
    public string AffectedPagesLabel => Plan is null ? "" : string.Join(", ", Plan.AffectedPages.Take(12)) + (Plan.AffectedPages.Count > 12 ? "…" : "");
    public bool DesktopAvailable => App.DesktopInfo.IsInstalled;
    public string ValidationDescription => ValidationLevel switch
    {
        ValidationLevel.OpenAndSaveInDesktop => "Power BI Desktop abre el informe generado, lo guarda (regenera las partes de seguridad del paquete) y se comprueba que el modelo y los datos siguen idénticos. Resultado: «Validado correctamente».",
        ValidationLevel.OpenInDesktop => "Power BI Desktop abre el informe generado y se comprueba que no hay errores de apertura. No se guarda.",
        _ => "Solo comprobaciones locales (estructura, integridad y modelo). El resultado quedará «Pendiente de validación manual» en Power BI Desktop.",
    };
    partial void OnValidationLevelChanged(ValidationLevel value) => OnPropertyChanged(nameof(ValidationDescription));

    private ICollectionView CreateOpsView()
    {
        var v = CollectionViewSource.GetDefaultView(Operations);
        v.Filter = o => o is OperationRow r && MatchOp(r);
        return v;
    }

    private bool MatchOp(OperationRow r)
    {
        var ok = OperationFilter switch
        {
            "Se aplicarán" => r.StatusValue == OperationStatus.Apply,
            "Protegidas" => r.StatusValue == OperationStatus.Protected,
            "Excluidas" => r.StatusValue == OperationStatus.Excluded,
            "No admitidas" => r.StatusValue is OperationStatus.Unsupported or OperationStatus.Warning,
            "Colores" => r.Op.Kind is OperationKind.Color or OperationKind.ThemeColor or OperationKind.ThemeFreeze,
            "Imágenes" => r.Op.Kind is OperationKind.Image or OperationKind.ImageResourceCopy or OperationKind.Position,
            "Textos" => r.Op.Kind is OperationKind.Text or OperationKind.PageName,
            "Tema" => r.Op.Kind is OperationKind.ThemeColor or OperationKind.ThemeOverlay or OperationKind.ThemeFreeze,
            _ => true,
        };
        if (!ok) return false;
        var q = OperationSearch.Trim();
        return q.Length == 0 || r.Page.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.Element.Contains(q, StringComparison.CurrentCultureIgnoreCase)
               || r.Property.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.Before.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.After.Contains(q, StringComparison.CurrentCultureIgnoreCase);
    }

    partial void OnOperationFilterChanged(string value) => OperationsView.Refresh();
    partial void OnOperationSearchChanged(string value) => OperationsView.Refresh();

    private void InvalidatePlan()
    {
        _planDirty = true;
        if (Step == WizardStep.Review && Mode == WizardMode.Editing) Debounce(RebuildPlan);
    }

    /// <summary>Simulación (dry run): construye el plan y analiza el contraste sin modificar ningún archivo.</summary>
    [RelayCommand]
    public void RebuildPlan()
    {
        if (Analysis is null || IsPlanning) return;
        IsPlanning = true;
        var cfg = BuildConfiguration();
        var analysis = Analysis;
        _ = Task.Run(() =>
        {
            var plan = PlanBuilder.Build(analysis, cfg);
            var contrast = ContrastAnalyzer.Analyze(analysis, plan, cfg);
            return (plan, contrast);
        }).ContinueWith(t =>
        {
            IsPlanning = false;
            if (t.Exception is { } ex)
            {
                Dialogs.Error("No se pudo generar el plan de cambios", ex.InnerException?.Message ?? ex.Message);
                return;
            }
            var (plan, contrast) = t.Result;
            if (!ReferenceEquals(analysis, Analysis)) return;
            _planDirty = false;
            LoadPlan(plan, contrast);
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void LoadPlan(ChangePlan plan, List<ContrastIssue> contrast)
    {
        Plan = plan;
        Operations.Clear();
        foreach (var op in plan.Operations) Operations.Add(new OperationRow(op, OnOperationToggled));
        OperationsView.Refresh();
        PlanWarnings.Clear();
        foreach (var w in plan.Warnings.OrderByDescending(w => w.Severity)) PlanWarnings.Add(w);

        var fixes = _contrastFixes.Select(f => f.Source + ">" + f.Target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        ContrastRows.Clear();
        foreach (var c in contrast.Where(c => c.Result != ContrastResult.Pass).OrderBy(c => c.Result).ThenBy(c => c.Ratio ?? 99))
        {
            var row = new ContrastRow(c);
            if (row.CanFix && (c.FixOccurrenceKeys.Count > 0
                    ? c.FixOccurrenceKeys.All(k => _contrastOccurrenceFixes.ContainsKey(k))
                    : fixes.Contains(c.OriginalForeground!.Value.Hex + ">" + c.Suggested!.Value.Hex)))
                row.ApplyFix = true;
            ContrastRows.Add(row);
        }

        MappingPreviews.Clear();
        foreach (var g in plan.ToApply.Where(o => o.Kind is OperationKind.Color or OperationKind.ThemeColor).GroupBy(o => (o.Before.ToUpperInvariant(), o.After.ToUpperInvariant())).OrderByDescending(g => g.Count()))
            MappingPreviews.Add(new MappingPreview(g.Key.Item1, g.Key.Item2, g.Count()));
        TextPreviews.Clear();
        foreach (var g in plan.ToApply.Where(o => o.Kind is OperationKind.Text or OperationKind.PageName).GroupBy(o => (o.Before, o.After)).OrderByDescending(g => g.Count()).Take(50))
            TextPreviews.Add(new TextPreview(g.Key.Before, g.Key.After, g.Count()));
        LogoPreviews.Clear();
        foreach (var r in ImageRows.Where(r => r.Replace && r.NewImage != null)) LogoPreviews.Add(r);
        RaisePlan();
    }

    private void OnOperationToggled()
    {
        _disabledOps.Clear();
        foreach (var o in Operations.Where(o => !o.Enabled)) _disabledOps.Add(o.Op.Id);
        RaisePlan();
    }

    private void RaisePlan()
    {
        foreach (var n in new[] { nameof(ApplyCount), nameof(PlanProtected), nameof(PlanExcluded), nameof(AffectedPageCount), nameof(AffectedVisualCount), nameof(HasCritical), nameof(ContrastFails), nameof(ContrastIndeterminate), nameof(WarningCount), nameof(AffectedPagesLabel) })
            OnPropertyChanged(n);
        GenerateCommand.NotifyCanExecuteChanged();
        PreviewInDesktopCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void ApplyContrastFixes()
    {
        var selected = ContrastRows.Where(r => r.ApplyFix && r.CanFix).ToList();
        _contrastFixes.Clear();
        _contrastOccurrenceFixes.Clear();
        foreach (var r in selected)
        {
            // Series de un visual: solo esas apariciones
            if (r.Issue.FixOccurrenceKeys.Count > 0)
            {
                foreach (var k in r.Issue.FixOccurrenceKeys) _contrastOccurrenceFixes[k] = r.Issue.Suggested!.Value.Hex;
                continue;
            }
            var src = r.Issue.OriginalForeground!.Value.Hex;
            if (_contrastFixes.Any(f => f.Source.Equals(src, StringComparison.OrdinalIgnoreCase))) continue;
            _contrastFixes.Add(new ColorMapping { Source = src, Target = r.Issue.Suggested!.Value.Hex, Note = "Corrección de contraste autorizada" });
        }
        RebuildPlan();
        var count = selected.Count;
        App.Shell().Notify(count == 0 ? "No se ha seleccionado ninguna corrección de contraste." : $"Se aplicarán {count} corrección(es) de contraste autorizadas.", ToastKind.Info);
    }

    [RelayCommand]
    private void EnableAllOperations(string? value)
    {
        var v = value != "false";
        foreach (var o in Operations.Where(o => o.CanToggle)) o.Enabled = v;
    }

    // ---------- Configuración ----------
    private void ResetConfiguration()
    {
        ColorRows.Clear();
        ImageRows.Clear();
        TextRules.Clear();
        TextMatches.Clear();
        _deselectedTexts.Clear();
        Tree.Clear();
        Categories.Clear();
        Parts.Clear();
        _disabledOps.Clear();
        _contrastFixes.Clear();
        _contrastOccurrenceFixes.Clear();
        _excludedVisualTypes.Clear();
        Operations.Clear();
        PlanWarnings.Clear();
        ContrastRows.Clear();
        Plan = null;
        ThemeOverlayJson = SelectedProfile?.ThemeJson;
        ExtractedColors.Clear();
        LogoPath = null;
        LogoThumbnail = null;
        _logoData = null;
        PaletteSeries.Clear();
        Method = ColorMethod.Direct;
    }

    public BrandingConfiguration BuildConfiguration(bool forProfile = false)
    {
        var cfg = new BrandingConfiguration
        {
            Method = Method,
            ApplyColorsToTheme = ApplyToTheme,
            ApplyColorsToVisuals = ApplyToVisuals,
            ProtectSemanticColors = ProtectSemantic,
            ProtectConditionalFormatting = ProtectConditional,
            PromoteMainSeries = PromoteMainSeries,
            SlicerTextColor = SlicerTextColorFor(),
            IncludePageNamesInText = IncludePageNames,
            ThemeOverlayJson = ThemeOverlayJson,
            Scope = BuildScope(),
        };
        foreach (var r in ColorRows)
        {
            if (r.HasTarget) cfg.ColorMappings.Add(new ColorMapping { Source = r.Hex, Target = r.Target!, Enabled = r.Enabled });
            // Colores bloqueados (capa translúcida, visuales bloqueados) que el usuario ha desbloqueado
            if (r.IsLocked && !r.IsProtected) cfg.UnlockedColors.Add(r.Hex);
            if (r.ProtectionOverridden)
            {
                if (r.IsProtected) { if (!r.IsLocked) cfg.ProtectedColors.Add(r.Hex); }
                else if (r.IsSensitive || r.NeedsSemanticUnprotect) { cfg.UnprotectedColors.Add(r.Hex); cfg.ConfirmedCorporateColors.Add(r.Hex); }
            }
            else if (r.IsProtected && !ProtectSemantic) cfg.ProtectedColors.Add(r.Hex);
            // Principal y secundario del informe: colores de marca aunque el clasificador viera nombres de estado en sus series
            else if (!r.IsProtected && r.NeedsSemanticUnprotect) { cfg.UnprotectedColors.Add(r.Hex); cfg.ConfirmedCorporateColors.Add(r.Hex); }
        }
        foreach (var t in TextRules.Where(t => t.Find.Length > 0)) cfg.TextRules.Add(t.ToRule());
        foreach (var k in _deselectedTexts) cfg.DeselectedTextMatches.Add(k);
        foreach (var img in ImageRows.Where(i => i.Replace && i.NewImage != null))
            cfg.Images.Add(new ImageReplacement { ResourceName = img.Asset.Name, NewImage = img.NewImage, NewImageFileName = img.NewImageName, ProfileLogoId = img.ProfileLogoId, Placement = img.Placement });
        if (!forProfile)
        {
            cfg.ContrastFixes.AddRange(_contrastFixes);
            foreach (var (k, hex) in _contrastOccurrenceFixes) cfg.OccurrenceColorTargets[k] = hex;
            // Marcar la corrección autoriza cambiar esas series aunque tengan nombre de estado (la protección semántica
            // es automática; los bloqueos y el formato condicional se siguen respetando)
            foreach (var r in ContrastRows.Where(r => r.ApplyFix && r.CanFix && r.Issue.FixOccurrenceKeys.Count > 0 && r.Issue.OriginalForeground != null))
            {
                cfg.UnprotectedColors.Add(r.Issue.OriginalForeground!.Value.Hex);
                cfg.ConfirmedCorporateColors.Add(r.Issue.OriginalForeground!.Value.Hex);
            }
            foreach (var d in _disabledOps) cfg.DisabledOperations.Add(d);
        }
        return cfg;
    }

    /// <summary>Carga una configuración (de un perfil o de una operación anterior) en el estado del asistente.</summary>
    private void ApplyConfiguration(BrandingConfiguration cfg)
    {
        ApplyToTheme = cfg.ApplyColorsToTheme;
        ApplyToVisuals = cfg.ApplyColorsToVisuals;
        ProtectSemantic = cfg.ProtectSemanticColors;
        ProtectConditional = cfg.ProtectConditionalFormatting;
        PromoteMainSeries = cfg.PromoteMainSeries;
        BlackSlicerText = cfg.SlicerTextColor != null;
        Method = cfg.Method;
        IncludePageNames = cfg.IncludePageNamesInText;
        ThemeOverlayJson = cfg.ThemeOverlayJson;
        var map = cfg.ColorMappings.Where(m => ColorValue.TryParse(m.Source, out _)).GroupBy(m => ColorValue.Parse(m.Source).Hex, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);
        foreach (var r in ColorRows)
        {
            if (map.TryGetValue(r.Hex, out var m)) { r.Target = ColorValue.TryParse(m.Target, out var t) ? t.Hex : null; r.Enabled = m.Enabled; }
            else r.Target = null;
            if (cfg.ProtectedColors.Contains(r.Hex)) r.SetProtection(true, true);
            else if (cfg.UnprotectedColors.Contains(r.Hex) || cfg.ConfirmedCorporateColors.Contains(r.Hex) || r.IsLocked && cfg.UnlockedColors.Contains(r.Hex)) r.SetProtection(false, true);
            else r.ResetProtection(ProtectSemantic);
        }
        TextRules.Clear();
        foreach (var t in cfg.TextRules)
            TextRules.Add(new TextRuleRow(OnTextRulesChanged) { Find = t.Find, Replace = t.Replace, MatchCase = t.MatchCase, WholeWord = t.WholeWord, ExactMatch = t.ExactMatch, Enabled = t.Enabled });
        _deselectedTexts.Clear();
        foreach (var k in cfg.DeselectedTextMatches) _deselectedTexts.Add(k);
        foreach (var row in ImageRows) row.ClearNewImage();
        foreach (var img in cfg.Images.Where(i => i.NewImage != null))
            if (ImageRows.FirstOrDefault(r => r.Asset.Name == img.ResourceName) is { } row)
            {
                row.SetNewImage(img.NewImage!, img.NewImageFileName ?? "Logotipo", img.ProfileLogoId);
                row.Fit = img.Placement.Fit;
                row.Margin = img.Placement.MarginPercent;
                row.Replace = img.Enabled;
            }
        ApplyScopeToTree(cfg.Scope);
        _contrastFixes.Clear();
        _contrastFixes.AddRange(cfg.ContrastFixes);
        _disabledOps.Clear();
        foreach (var d in cfg.DisabledOperations) _disabledOps.Add(d);
        ColorsView.Refresh();
        OnColorsChanged();
        OnImagesChanged();
        RefreshTextMatches();
    }

    // ---------- Generación ----------
    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _phaseLabel = "";
    [ObservableProperty] private string _operationLabel = "";
    [ObservableProperty] private string _elapsed = "0:00";
    [ObservableProperty] private JobResult? _result;
    [ObservableProperty] private InterventionRequest? _intervention;
    [ObservableProperty] private bool _isCancelling;
    public ObservableCollection<ProcessLogLine> ProcessLog { get; } = [];
    public ObservableCollection<string> ProcessWarnings { get; } = [];
    private CancellationTokenSource? _jobCts;
    private TaskCompletionSource<bool>? _interventionTcs;
    private readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(1) };
    private Stopwatch? _sw;
    private Infrastructure.HistoryEntry? _historyEntry;

    private bool CanGenerate() => Mode == WizardMode.Editing && Analysis != null && Plan != null && !IsPlanning && !HasCritical;

    [RelayCommand(CanExecute = nameof(CanGenerate))]
    private async Task Generate()
    {
        if (Analysis is null || SourcePath is null) return;
        if (_planDirty) RebuildPlan();
        if (ApplyCount == 0 && !Dialogs.Confirm("No hay modificaciones", "El plan no contiene ninguna modificación que aplicar. ¿Desea generar igualmente una copia del informe?", "Generar copia")) return;
        var target = Path.Combine(OutputFolder, OutputFileName);
        if (File.Exists(target) && App.Settings.OverwritePolicy == OverwritePolicy.Overwrite &&
            !Dialogs.Confirm("El archivo ya existe", $"Ya existe «{OutputFileName}» en la carpeta de destino y la configuración indica sobrescribir. ¿Desea reemplazarlo?", "Reemplazar", destructive: true)) return;
        if (ValidationLevel != ValidationLevel.Structural && !App.DesktopInfo.IsInstalled)
        {
            if (!Dialogs.Confirm("Power BI Desktop no está disponible", "No se ha detectado Power BI Desktop. El informe se generará con validación estructural y quedará pendiente de validación manual. ¿Continuar?", "Continuar")) return;
        }
        try { Directory.CreateDirectory(OutputFolder); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("Carpeta de destino no válida", ex.Message); return; }

        var cfg = BuildConfiguration();
        var job = new BrandingJob
        {
            SourcePath = SourcePath,
            OutputPath = target,
            ClientName = ClientName.Trim(),
            ProfileId = SelectedProfile?.Id,
            ProfileName = SelectedProfile?.ClientName ?? "Configuración manual",
            Configuration = cfg,
            ValidationLevel = App.DesktopInfo.IsInstalled ? ValidationLevel : ValidationLevel.Structural,
            OverwritePolicy = App.Settings.OverwritePolicy,
            KeepTempOnError = App.Settings.KeepTempOnError,
            DesktopTimeout = TimeSpan.FromMinutes(Math.Max(2, App.Settings.DesktopTimeoutMinutes)),
        };
        await RunJobAsync(job, isPreview: false);
    }

    private async Task<JobResult?> RunJobAsync(BrandingJob job, bool isPreview)
    {
        Mode = WizardMode.Processing;
        Result = null;
        _historyEntry = null;
        ProcessLog.Clear();
        ProcessWarnings.Clear();
        Progress = 0;
        PhaseLabel = "Preparando";
        OperationLabel = isPreview ? "Generando una copia temporal para revisarla en Power BI Desktop" : "Iniciando el procesamiento";
        IsCancelling = false;
        _jobCts = new CancellationTokenSource();
        _sw = Stopwatch.StartNew();
        _clock.Tick -= OnClock;
        _clock.Tick += OnClock;
        _clock.Start();
        var pipeline = App.CreatePipeline();
        pipeline.OnIntervention = RequestInterventionAsync;
        var progress = new Progress<JobProgress>(p =>
        {
            Progress = p.Percent;
            PhaseLabel = JobLabels.Phase(p.Phase);
            OperationLabel = p.Message;
            ProcessLog.Add(new ProcessLogLine(DateTime.Now, p.Message, false));
        });
        void OnDesktopLog(string m) => Application.Current.Dispatcher.BeginInvoke(() => ProcessLog.Add(new ProcessLogLine(DateTime.Now, "Power BI Desktop · " + m, false)));
        var previousLog = App.Desktop.Log;
        App.Desktop.Log = m => { previousLog?.Invoke(m); OnDesktopLog(m); };
        JobResult? result = null;
        try
        {
            result = await Task.Run(() => pipeline.RunAsync(job, progress, _jobCts.Token));
        }
        catch (Exception ex)
        {
            App.Log.Error("Generación", "Error no controlado en el procesamiento", ex);
            Dialogs.Error("Error durante el procesamiento", ex.Message + "\n\nEl informe original no se ha modificado.");
        }
        finally
        {
            App.Desktop.Log = previousLog;
            _clock.Stop();
            Elapsed = FormatElapsed(_sw.Elapsed);
        }
        if (result is null) { Mode = WizardMode.Editing; return null; }
        foreach (var w in result.Warnings) ProcessWarnings.Add(w);
        if (isPreview)
        {
            Mode = WizardMode.Editing;
            return result;
        }
        try { _historyEntry = App.History.Record(result); App.NotifyDataChanged(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException) { App.Log.Warn("Historial", "No se pudo registrar la operación: " + ex.Message); }
        Result = result;
        Mode = WizardMode.Result;
        OnPropertyChanged(nameof(ResultChecks));
        OnPropertyChanged(nameof(ResultTitle));
        OnPropertyChanged(nameof(ResultMessage));
        App.Log.Info("Generación", $"{result.StatusLabel} · {result.ModificationCount} modificaciones · {result.Duration.TotalSeconds:0} s");
        if (result.OutputPath != null && App.Settings.OpenFolderWhenDone) Dialogs.OpenInExplorer(result.OutputPath);
        return result;
    }

    private void OnClock(object? s, EventArgs e) { if (_sw != null) Elapsed = FormatElapsed(_sw.Elapsed); }
    private static string FormatElapsed(TimeSpan t) => t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"m\:ss");

    private Task<bool> RequestInterventionAsync(InterventionRequest req)
    {
        var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Current.Dispatcher.Invoke(() =>
        {
            _interventionTcs = tcs;
            Intervention = req;
            ProcessLog.Add(new ProcessLogLine(DateTime.Now, "Intervención necesaria: " + req.Title, true));
            Application.Current.MainWindow?.Activate();
        });
        return tcs.Task;
    }

    [RelayCommand]
    private void ResolveIntervention(string? value)
    {
        var ok = value != "false";
        Intervention = null;
        _interventionTcs?.TrySetResult(ok);
        _interventionTcs = null;
        if (!ok) ProcessLog.Add(new ProcessLogLine(DateTime.Now, "El usuario ha cancelado la intervención.", true));
    }

    [RelayCommand]
    private void CancelProcessing()
    {
        if (_jobCts is null || IsCancelling) return;
        if (!Dialogs.Confirm("Cancelar el procesamiento", "Se detendrá el procesamiento de forma segura. No se entregará ningún archivo parcial y el informe original no se modifica.", "Cancelar procesamiento", destructive: true)) return;
        IsCancelling = true;
        OperationLabel = "Cancelando de forma segura…";
        _interventionTcs?.TrySetResult(false);
        Intervention = null;
        _jobCts.Cancel();
    }

    /// <summary>Genera una copia temporal (validación estructural) y la abre en Power BI Desktop para revisar el resultado real.</summary>
    private bool CanPreviewInDesktop() => CanGenerate() && App.DesktopInfo.IsInstalled;

    [RelayCommand(CanExecute = nameof(CanPreviewInDesktop))]
    private async Task PreviewInDesktop()
    {
        if (Analysis is null || SourcePath is null) return;
        var dir = Path.Combine(App.TempRoot, "preview_" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        var job = new BrandingJob
        {
            SourcePath = SourcePath,
            OutputPath = Path.Combine(dir, "VISTA_PREVIA_" + OutputFileName),
            ClientName = ClientName,
            ProfileName = SelectedProfile?.ClientName ?? "",
            Configuration = BuildConfiguration(),
            ValidationLevel = ValidationLevel.Structural,
            OverwritePolicy = OverwritePolicy.Overwrite,
        };
        var r = await RunJobAsync(job, isPreview: true);
        if (r?.OutputPath is { } path && File.Exists(path))
        {
            App.Desktop.OpenForUser(path);
            App.Shell().Notify("Se ha abierto una copia temporal en Power BI Desktop. Es solo para revisión: no la guarde como resultado definitivo.", ToastKind.Info);
        }
        else if (r != null) Dialogs.Error("No se pudo generar la vista previa", string.Join("\n", r.Errors.DefaultIfEmpty(r.StatusLabel)));
    }

    // ---------- Resultado ----------
    public IEnumerable<ValidationCheck> ResultChecks => Result?.Checks ?? [];
    public string ResultTitle => Result?.Status switch
    {
        JobStatus.Validated => "Informe generado y validado",
        JobStatus.CompletedWithWarnings => "Informe generado con advertencias",
        JobStatus.PendingManualValidation => "Informe generado, pendiente de validación manual",
        JobStatus.Cancelled => "Procesamiento cancelado",
        JobStatus.Failed => "No se ha podido generar el informe",
        _ => Result?.StatusLabel ?? "",
    };
    public string ResultMessage => Result?.Status switch
    {
        JobStatus.Validated => "Power BI Desktop ha abierto y guardado el informe sin errores. El modelo semántico y los datos importados son idénticos al original.",
        JobStatus.CompletedWithWarnings => "El informe se ha generado y validado. Revise las advertencias antes de entregarlo.",
        JobStatus.PendingManualValidation => "Las comprobaciones locales son correctas, pero el informe no se ha podido validar en Power BI Desktop. Ábralo y revíselo antes de entregarlo.",
        JobStatus.Cancelled => "No se ha entregado ningún archivo. El informe original no se ha modificado.",
        JobStatus.Failed => (Result!.Errors.FirstOrDefault() ?? "Se ha producido un error.") + " No se ha entregado ningún archivo como válido y el informe original no se ha modificado.",
        _ => "",
    };

    [RelayCommand]
    private void OpenOutput()
    {
        if (Result?.OutputPath is { } p && File.Exists(p)) App.Desktop.OpenForUser(p);
    }

    [RelayCommand]
    private void OpenOutputFolder()
    {
        if (Result?.OutputPath is { } p) Dialogs.OpenInExplorer(p);
        else Dialogs.OpenInExplorer(OutputFolder);
    }

    [RelayCommand]
    private void OpenHtmlReport()
    {
        if (_historyEntry?.HtmlReport is { } h && File.Exists(h)) { Dialogs.OpenWithShell(h); return; }
        if (Result is null) return;
        var tmp = Path.Combine(App.Paths.Reports, "ultimo_informe.html");
        ModificationReportWriter.Write(Result, tmp, ReportFormatKind.Html);
        Dialogs.OpenWithShell(tmp);
    }

    [RelayCommand]
    private void ExportReport(string? format)
    {
        if (Result is null) return;
        var kind = format switch { "json" => ReportFormatKind.Json, "csv" => ReportFormatKind.Csv, "txt" => ReportFormatKind.Txt, _ => ReportFormatKind.Html };
        var ext = ModificationReportWriter.Extension(kind);
        var filter = kind switch
        {
            ReportFormatKind.Json => "JSON (*.json)|*.json",
            ReportFormatKind.Csv => "CSV (*.csv)|*.csv",
            ReportFormatKind.Txt => "Texto (*.txt)|*.txt",
            _ => "HTML (*.html)|*.html",
        };
        var name = Path.GetFileNameWithoutExtension(Result.OutputPath ?? OutputFileName) + "_modificaciones" + ext;
        var path = Dialogs.SaveFile(filter, name, "Exportar informe de modificaciones", OutputFolder);
        if (path is null) return;
        try
        {
            ModificationReportWriter.Write(Result, path, kind);
            App.Shell().Notify("Informe de modificaciones exportado.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo exportar", ex.Message); }
    }

    [RelayCommand]
    private void BackToReview()
    {
        Mode = WizardMode.Editing;
        Step = WizardStep.Review;
        RebuildPlan();
    }

    [RelayCommand]
    private void NewForAnotherClient()
    {
        // Mantiene el informe y su análisis; limpia el cliente para generar otra variante
        Mode = WizardMode.Editing;
        Result = null;
        _applyingProfile = true;
        SelectedProfile = null;
        _applyingProfile = false;
        ClientName = "";
        foreach (var r in ColorRows) r.Target = null;
        foreach (var r in ImageRows) r.ClearNewImage();
        TextRules.Clear();
        RefreshTextMatches();
        _disabledOps.Clear();
        _contrastFixes.Clear();
        ThemeOverlayJson = null;
        Step = WizardStep.Client;
    }
}
