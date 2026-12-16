using System.Collections.ObjectModel;
using System.IO;
using BrandStudio.App.Services;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Profiles;
using BrandStudio.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrandStudio.App.ViewModels;

/// <summary>Informe reciente mostrado en la pantalla de inicio.</summary>
public sealed record RecentReport(string Path, string Name, string Folder, DateTime Modified, long Size, bool IsProject);

/// <summary>Pantalla de inicio: acceso rápido, recientes, últimas operaciones y estado de Power BI Desktop.</summary>
public sealed partial class HomeViewModel : PageViewModel
{
    public AppServices App { get; }
    public override string Title => "Inicio";
    public override string Subtitle => "Personalice informes Power BI para cada cliente en pocos pasos.";

    public ObservableCollection<RecentReport> RecentReports { get; } = [];
    public ObservableCollection<BrandProfile> RecentProfiles { get; } = [];
    public ObservableCollection<HistoryEntry> RecentOperations { get; } = [];

    [ObservableProperty] private bool _desktopInstalled;
    [ObservableProperty] private string _desktopTitle = "";
    [ObservableProperty] private string _desktopDetail = "";
    [ObservableProperty] private int _profileCount;
    [ObservableProperty] private int _generatedLast30;
    [ObservableProperty] private string _greeting = "";

    public HomeViewModel(AppServices app)
    {
        App = app;
        app.DataChanged += () => System.Windows.Application.Current?.Dispatcher.BeginInvoke(Refresh);
        app.SettingsChanged += () => System.Windows.Application.Current?.Dispatcher.BeginInvoke(RefreshDesktop);
    }

    public override void OnNavigatedTo(object? parameter) => Refresh();

    public void Refresh()
    {
        var h = DateTime.Now.Hour;
        Greeting = h < 6 ? "Buenas noches" : h < 13 ? "Buenos días" : h < 21 ? "Buenas tardes" : "Buenas noches";
        RefreshDesktop();

        RecentReports.Clear();
        foreach (var p in App.Settings.RecentReports)
        {
            try
            {
                if (File.Exists(p))
                {
                    var fi = new FileInfo(p);
                    RecentReports.Add(new RecentReport(p, Path.GetFileNameWithoutExtension(p), fi.DirectoryName ?? "", fi.LastWriteTime, fi.Length,
                        p.EndsWith(".pbip", StringComparison.OrdinalIgnoreCase)));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            if (RecentReports.Count >= 5) break;
        }

        RecentProfiles.Clear();
        try
        {
            var all = App.Profiles.LoadAll();
            ProfileCount = all.Count;
            var order = App.Settings.RecentProfiles;
            foreach (var p in all.OrderBy(p => { var i = order.IndexOf(p.Id); return i < 0 ? int.MaxValue : i; }).ThenByDescending(p => p.ModifiedAt).Take(4))
                RecentProfiles.Add(p);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { ProfileCount = 0; }

        RecentOperations.Clear();
        try
        {
            var ops = App.History.Query(limit: 200);
            foreach (var e in ops.Take(5)) RecentOperations.Add(e);
            GeneratedLast30 = ops.Count(e => e.Date > DateTimeOffset.Now.AddDays(-30) && e.Status != JobStatus.Failed && e.Status != JobStatus.Cancelled);
        }
        catch (Exception ex) when (ex is IOException or Microsoft.Data.Sqlite.SqliteException) { }
    }

    private void RefreshDesktop()
    {
        var d = App.DesktopInfo;
        DesktopInstalled = d.IsInstalled;
        DesktopTitle = d.IsInstalled ? $"Power BI Desktop {d.Version}" : "Power BI Desktop no detectado";
        DesktopDetail = d.IsInstalled
            ? (d.Edition == DesktopEdition.Store ? "Edición Microsoft Store" : "Instalación tradicional") + " · validación completa disponible"
            : "Puede analizar y preparar informes. Para la validación completa, instale Power BI Desktop o indique su ubicación en Configuración.";
    }

    [RelayCommand] private void NewReport() => App.Shell().NavigateTo(PageKey.NewReport, null);
    [RelayCommand] private void Clients() => App.Shell().NavigateTo(PageKey.Clients, null);
    [RelayCommand] private void History() => App.Shell().NavigateTo(PageKey.History, null);
    [RelayCommand] private void Diagnostics() => App.Shell().NavigateTo(PageKey.Diagnostics, null);

    [RelayCommand]
    private void Browse()
    {
        var file = Dialogs.OpenFile(Dialogs.ReportFilter, "Seleccionar informe de Power BI");
        if (file != null) App.Shell().NavigateTo(PageKey.NewReport, file);
    }

    [RelayCommand]
    private void OpenRecent(RecentReport? r)
    {
        if (r is null) return;
        if (!File.Exists(r.Path)) { App.Shell().Notify("El informe ya no existe en su ubicación original.", ToastKind.Warning); Refresh(); return; }
        App.Shell().NavigateTo(PageKey.NewReport, r.Path);
    }

    [RelayCommand]
    private void UseProfile(BrandProfile? p)
    {
        if (p is null) return;
        App.Shell().NavigateTo(PageKey.NewReport, p);
    }

    [RelayCommand]
    private void OpenOutput(HistoryEntry? e)
    {
        if (e?.OutputPath is null || !File.Exists(e.OutputPath)) { App.Shell().Notify("El archivo generado ya no existe.", ToastKind.Warning); return; }
        Dialogs.OpenInExplorer(e.OutputPath);
    }
}
