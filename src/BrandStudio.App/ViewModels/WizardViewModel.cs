using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows.Threading;
using BrandStudio.App.Services;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Pbip;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Profiles;
using BrandStudio.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrandStudio.App.ViewModels;

public enum WizardStep { Import = 0, Analysis = 1, Client = 2, Colors = 3, LogosTexts = 4, Selection = 5, Review = 6 }

public enum WizardMode { Editing, Processing, Result }

public sealed record StepItem(int Index, string Title, string Glyph);

/// <summary>
/// Asistente de nuevo informe (siete pasos). El estado de cada paso se conserva al volver atrás;
/// la configuración final (BrandingConfiguration) se construye a partir de él al revisar y al generar.
/// </summary>
public sealed partial class WizardViewModel : PageViewModel
{
    public AppServices App { get; }
    public override string Title => "Nuevo informe";
    public override string Subtitle => "Asistente de personalización en siete pasos.";

    public IReadOnlyList<StepItem> Steps { get; } =
    [
        new(0, "Importación", ""),
        new(1, "Análisis", ""),
        new(2, "Cliente y perfil", ""),
        new(3, "Colores", ""),
        new(4, "Logotipos y textos", ""),
        new(5, "Páginas y visuales", ""),
        new(6, "Revisión y generación", ""),
    ];

    [ObservableProperty] private WizardStep _step = WizardStep.Import;
    [ObservableProperty] private WizardMode _mode = WizardMode.Editing;
    [ObservableProperty] private int _maxReachedStep;

    // ---------- Importación ----------
    [ObservableProperty] private string? _sourcePath;
    [ObservableProperty] private string _sourceName = "";
    [ObservableProperty] private string _sourceInfo = "";
    [ObservableProperty] private string? _sourceError;
    [ObservableProperty] private long _sourceSize;
    [ObservableProperty] private string _sourceKindLabel = "";
    public ObservableCollection<string> RecentReports { get; } = [];

    // ---------- Análisis ----------
    [ObservableProperty] private bool _isAnalyzing;
    [ObservableProperty] private string _analysisStatus = "";
    [ObservableProperty] private ReportAnalysis? _analysis;
    [ObservableProperty] private string? _analysisError;
    public ObservableCollection<string> AnalysisWarnings { get; } = [];
    public ObservableCollection<PageSummary> PageSummaries { get; } = [];
    private string? _analysisDir;
    private CancellationTokenSource? _analysisCts;

    public WizardViewModel(AppServices app)
    {
        App = app;
        ColorsView = System.Windows.Data.CollectionViewSource.GetDefaultView(ColorRows);
        ColorsView.Filter = FilterColor;
        ProfilesInit();
    }

    public bool CanGoBack => Mode == WizardMode.Editing && Step > WizardStep.Import;
    public bool CanGoNext => Mode == WizardMode.Editing && Step < WizardStep.Review && StepIsComplete(Step);
    public bool IsLastStep => Step == WizardStep.Review;
    public int StepNumber => (int)Step + 1;
    public string StepTitle => Steps[(int)Step].Title;

    private bool StepIsComplete(WizardStep s) => s switch
    {
        WizardStep.Import => SourcePath != null && SourceError is null,
        WizardStep.Analysis => Analysis != null && !IsAnalyzing,
        WizardStep.Client => !string.IsNullOrWhiteSpace(ClientName) && !string.IsNullOrWhiteSpace(OutputFileName),
        _ => Analysis != null,
    };

    partial void OnStepChanged(WizardStep value)
    {
        if ((int)value > MaxReachedStep) MaxReachedStep = (int)value;
        RefreshNav();
        if (value == WizardStep.Analysis && Analysis is null && !IsAnalyzing && SourcePath != null) _ = AnalyzeAsync();
        if (value == WizardStep.LogosTexts) RefreshTextMatches();
        if (value == WizardStep.Review) RebuildPlan();
    }

    partial void OnModeChanged(WizardMode value) => RefreshNav();

    private void RefreshNav()
    {
        OnPropertyChanged(nameof(CanGoBack));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(StepNumber));
        OnPropertyChanged(nameof(StepTitle));
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        GoToStepCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void Next()
    {
        if (Step == WizardStep.Client) ApplyNamingIfAuto();
        Step = Step + 1;
    }

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back() => Step = Step - 1;

    private bool CanGoToStep(int index) => Mode == WizardMode.Editing && index <= MaxReachedStep && (index <= 1 || Analysis != null) && (index <= 2 || StepIsComplete(WizardStep.Client));

    [RelayCommand(CanExecute = nameof(CanGoToStep))]
    private void GoToStep(int index) => Step = (WizardStep)index;

    public override void OnNavigatedTo(object? parameter)
    {
        RecentReports.Clear();
        foreach (var r in App.Settings.RecentReports.Where(File.Exists).Take(6)) RecentReports.Add(r);
        RefreshProfiles();
        switch (parameter)
        {
            case string path when Mode != WizardMode.Processing:
                Reset();
                SelectSource(path);
                break;
            case BrandProfile profile when Mode != WizardMode.Processing:
                PendingProfile = profile;
                if (Analysis != null) { SelectedProfile = Profiles.FirstOrDefault(p => p.Id == profile.Id) ?? profile; }
                App.Shell().Notify($"Perfil «{profile.ClientName}» preparado: seleccione el informe que desea personalizar.", ToastKind.Info);
                break;
            case HistoryStore.JsonDocumentWrapper repeat when Mode != WizardMode.Processing:
                Reset();
                PendingRepeat = repeat;
                if (File.Exists(repeat.SourcePath)) SelectSource(repeat.SourcePath);
                else App.Shell().Notify("El informe original de esa operación ya no existe en su ubicación.", ToastKind.Warning);
                break;
        }
    }

    public override bool CanLeave()
    {
        if (Mode != WizardMode.Processing) return true;
        App.Shell().Notify("Hay un informe en proceso. Cancélelo o espere a que termine antes de salir.", ToastKind.Warning);
        return false;
    }

    // ---------- Importación ----------
    [RelayCommand]
    private void Browse()
    {
        var file = Dialogs.OpenFile(Dialogs.ReportFilter, "Seleccionar informe de Power BI");
        if (file != null) { Reset(); SelectSource(file); }
    }

    [RelayCommand]
    private void BrowseFolder()
    {
        var folder = Dialogs.OpenFolder("Seleccionar carpeta con proyectos PBIP");
        if (folder is null) return;
        var projects = PbipProject.FindProjects(folder);
        if (projects.Count == 0) { App.Shell().Notify("No se encontraron proyectos .pbip en la carpeta seleccionada.", ToastKind.Warning); return; }
        if (projects.Count > 1) App.Shell().Notify($"La carpeta contiene {projects.Count} proyectos: se ha abierto «{Path.GetFileName(projects[0])}».", ToastKind.Info);
        Reset();
        SelectSource(projects[0]);
    }

    [RelayCommand]
    private void OpenRecent(string path) { Reset(); SelectSource(path); }

    public void SelectSource(string path)
    {
        SourceError = null;
        SourcePath = path;
        SourceName = Path.GetFileName(path);
        try
        {
            var fi = new FileInfo(path);
            if (!fi.Exists) throw new BrandStudioException(ErrorCode.FileNotFound, "El archivo ya no existe.");
            if (!ReportLoader.IsSupportedInput(path)) throw new BrandStudioException(ErrorCode.UnsupportedFormat, "Formato no admitido. Seleccione un archivo .pbix o un proyecto .pbip.");
            var isPbip = path.EndsWith(".pbip", StringComparison.OrdinalIgnoreCase);
            SourceKindLabel = isPbip ? "Proyecto PBIP" : "Archivo PBIX";
            SourceSize = isPbip ? DirectorySize(fi.DirectoryName!) : fi.Length;
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)) { }
            SourceInfo = $"{fi.DirectoryName} · modificado el {fi.LastWriteTime:d} a las {fi.LastWriteTime:t}";
            App.Settings.AddRecentReport(path);
            App.SaveSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BrandStudioException)
        {
            SourceError = ex is UnauthorizedAccessException ? "No tiene permisos de lectura sobre el archivo." : ex.Message;
        }
        RefreshNav();
        if (SourceError is null)
        {
            Step = WizardStep.Analysis;
        }
    }

    private static long DirectorySize(string dir)
    {
        try { return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return 0; }
    }

    [RelayCommand]
    private void StartOver()
    {
        if (Mode == WizardMode.Processing) return;
        Reset();
    }

    private void Reset()
    {
        _analysisCts?.Cancel();
        CleanupAnalysisDir();
        Mode = WizardMode.Editing;
        MaxReachedStep = 0;
        Step = WizardStep.Import;
        SourcePath = null;
        SourceName = "";
        SourceError = null;
        Analysis = null;
        AnalysisError = null;
        AnalysisWarnings.Clear();
        PageSummaries.Clear();
        ResetConfiguration();
        Result = null;
        RefreshNav();
    }

    private void CleanupAnalysisDir()
    {
        if (_analysisDir != null) BrandingPipeline.TryDelete(_analysisDir);
        _analysisDir = null;
    }

    // ---------- Análisis ----------
    [RelayCommand]
    private Task Reanalyze() => AnalyzeAsync();

    [RelayCommand]
    private void CancelAnalysis() => _analysisCts?.Cancel();

    private async Task AnalyzeAsync()
    {
        if (SourcePath is null) return;
        _analysisCts?.Cancel();
        var cts = _analysisCts = new CancellationTokenSource();
        IsAnalyzing = true;
        AnalysisError = null;
        Analysis = null;
        RefreshNav();
        var src = SourcePath;
        var sw = Stopwatch.StartNew();
        try
        {
            AnalysisStatus = "Creando una copia de trabajo aislada…";
            CleanupAnalysisDir();
            var dir = Path.Combine(App.TempRoot, "analysis_" + Guid.NewGuid().ToString("N")[..10]);
            _analysisDir = dir;
            var result = await Task.Run(() =>
            {
                Directory.CreateDirectory(dir);
                string working;
                if (src.EndsWith(".pbip", StringComparison.OrdinalIgnoreCase))
                {
                    var proj = PbipProject.Open(src).CopyTo(Path.Combine(dir, "project"), cts.Token);
                    working = proj.PbipFile;
                }
                else
                {
                    DiskSpace.EnsureAvailable(dir, new FileInfo(src).Length + 64L * 1024 * 1024, "el análisis");
                    working = Path.Combine(dir, Path.GetFileName(src));
                    File.Copy(src, working);
                }
                cts.Token.ThrowIfCancellationRequested();
                System.Windows.Application.Current.Dispatcher.Invoke(() => AnalysisStatus = "Leyendo la estructura del informe…");
                var loaded = ReportLoader.Load(working);
                cts.Token.ThrowIfCancellationRequested();
                System.Windows.Application.Current.Dispatcher.Invoke(() => AnalysisStatus = "Inventariando páginas, visuales, colores, imágenes y textos…");
                return ReportAnalyzer.Analyze(loaded, true, cts.Token);
            }, cts.Token);
            if (cts.IsCancellationRequested || src != SourcePath) return;
            Analysis = result;
            LoadAnalysis(result);
            App.Core().Log.Info("Análisis", $"Analizado {Path.GetExtension(src)}: {result.PageCount} páginas, {result.VisualCount} visuales, {result.Inventory.Count} colores, {result.Images.Count} imágenes en {sw.Elapsed.TotalSeconds:0.0} s");
        }
        catch (OperationCanceledException)
        {
            AnalysisError = "Análisis cancelado.";
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
        {
            AnalysisError = ex is BrandStudioException ? ex.Message : $"No se pudo analizar el informe: {ex.Message}";
            App.Core().Log.Warn("Análisis", AnalysisError);
        }
        finally
        {
            if (ReferenceEquals(_analysisCts, cts)) IsAnalyzing = false;
            RefreshNav();
        }
    }

    private void LoadAnalysis(ReportAnalysis a)
    {
        AnalysisWarnings.Clear();
        foreach (var w in a.Warnings.Concat(a.Document.Warnings).Distinct()) AnalysisWarnings.Add(w);
        PageSummaries.Clear();
        foreach (var p in a.Document.Pages.OrderBy(p => p.Order))
        {
            var visuals = p.Visuals.Count(v => !v.IsGroup);
            var colors = a.Colors.Count(c => c.Location.PageId == p.Id);
            var images = a.Images.Count(i => i.References.Any(r => r.Location.PageId == p.Id));
            PageSummaries.Add(new PageSummary(p.DisplayName, PageKindLabel(p), p.IsHidden, visuals, colors, images));
        }
        BuildColorRows(a);
        BuildImageRows(a);
        BuildTree(a);
        if (ClientName.Length == 0 && OutputFileName.Length == 0) UpdateOutputName();
        ApplyPendingProfileOrRepeat();
        RaiseSummary();
    }

    private static string PageKindLabel(PageInfo p) => p.Kind switch
    {
        PageKind.Tooltip => "Información sobre herramientas",
        PageKind.Drillthrough => "Obtención de detalles",
        _ => "Página",
    };

    public string FormatLabel => Analysis is null ? "" : Analysis.Document.Format switch
    {
        ReportFormat.Pbir => "PBIR (formato mejorado)",
        ReportFormat.PbirLegacy => "PBIR-Legacy (report.json)",
        _ => Analysis.Document.Format.ToString(),
    } + (Analysis.Document.Source == SourceKind.Pbip ? " · proyecto PBIP" : " · PBIX");

    public string ThemeLabel => Analysis is null ? "" :
        Analysis.Document.Theme.CustomThemeName ?? Analysis.Document.Theme.BaseThemeName ?? "Sin tema identificado";

    private void RaiseSummary()
    {
        OnPropertyChanged(nameof(FormatLabel));
        OnPropertyChanged(nameof(ThemeLabel));
    }

    // ---------- Utilidades ----------
    private static readonly DispatcherTimer Debouncer = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private Action? _debounced;
    private void Debounce(Action a)
    {
        _debounced = a;
        Debouncer.Stop();
        Debouncer.Tick -= OnDebounce;
        Debouncer.Tick += OnDebounce;
        Debouncer.Start();
    }
    private void OnDebounce(object? s, EventArgs e) { Debouncer.Stop(); _debounced?.Invoke(); }
}

public sealed record PageSummary(string Name, string Kind, bool Hidden, int Visuals, int Colors, int Images);

internal static class AppAccess
{
    public static ShellViewModel Shell(this AppServices _) => BrandStudio.App.App.Shell;
    public static AppServices Core(this AppServices a) => a;
}
