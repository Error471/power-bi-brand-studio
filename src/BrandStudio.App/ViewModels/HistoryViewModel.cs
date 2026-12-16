using System.Collections.ObjectModel;
using System.Windows.Threading;
using BrandStudio.App.Services;
using BrandStudio.Core.Processing;
using BrandStudio.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AppHost = BrandStudio.App.App;

namespace BrandStudio.App.ViewModels;

public sealed partial class HistoryViewModel : PageViewModel
{
    public AppServices App { get; }
    public override string Title => "Historial";
    public override string Subtitle => "Operaciones realizadas, resultados de validación e informes de modificaciones.";

    public ObservableCollection<HistoryEntry> Entries { get; } = [];
    public IReadOnlyList<LabeledOption<JobStatus?>> StatusFilters => SettingsOptions.StatusFilters;

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private LabeledOption<JobStatus?> _statusFilter = SettingsOptions.StatusFilters[0];
    [ObservableProperty, NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(OpenOutputCommand), nameof(OpenFolderCommand), nameof(OpenReportCommand), nameof(RepeatCommand), nameof(DeleteCommand))]
    private HistoryEntry? _selected;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private string? _loadError;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private int _totalCount;

    private readonly DispatcherTimer _debounce;
    private bool _dirty = true;

    public HistoryViewModel(AppServices app)
    {
        App = app;
        _debounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _debounce.Tick += (_, _) => { _debounce.Stop(); _ = RefreshAsync(); };
        app.DataChanged += () => _dirty = true;
    }

    public bool HasSelection => Selected != null;
    public bool IsFiltered => !string.IsNullOrWhiteSpace(Search) || StatusFilter.Value != null;
    public bool IsEmpty => !IsLoading && Entries.Count == 0 && LoadError is null;

    public override void OnNavigatedTo(object? parameter)
    {
        if (_dirty || Entries.Count == 0) _ = RefreshAsync();
    }

    partial void OnSearchChanged(string value) { _debounce.Stop(); _debounce.Start(); OnPropertyChanged(nameof(IsFiltered)); }
    partial void OnStatusFilterChanged(LabeledOption<JobStatus?> value) { _ = RefreshAsync(); OnPropertyChanged(nameof(IsFiltered)); }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        _dirty = false;
        IsLoading = true;
        LoadError = null;
        try
        {
            var search = Search;
            var status = StatusFilter.Value;
            var (list, total) = await Task.Run(() => (App.History.Query(search, status), App.History.Query().Count));
            var keep = Selected?.Id;
            Entries.Clear();
            foreach (var e in list) Entries.Add(e);
            TotalCount = total;
            Selected = Entries.FirstOrDefault(e => e.Id == keep);
            Summary = list.Count == total ? $"{total} operación(es)" : $"{list.Count} de {total} operación(es)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            LoadError = "No se pudo leer el historial: " + ex.Message;
            App.Log.Error("Historial", "Error al consultar el historial", ex);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
            ClearCommand.NotifyCanExecuteChanged();
            ExportCommand.NotifyCanExecuteChanged();
        }
    }

    [RelayCommand]
    private void ClearFilters()
    {
        Search = "";
        StatusFilter = StatusFilters[0];
    }

    private bool CanOpenOutput(HistoryEntry? e) => (e ?? Selected)?.OutputExists == true;

    [RelayCommand(CanExecute = nameof(CanOpenOutput))]
    private void OpenOutput(HistoryEntry? e)
    {
        e ??= Selected;
        if (e?.OutputPath is null || !File.Exists(e.OutputPath))
        {
            AppHost.Shell.Notify("El informe generado ya no existe en su ubicación original.", ToastKind.Warning);
            return;
        }
        if (App.DesktopInfo.IsInstalled) App.Desktop.OpenForUser(e.OutputPath);
        else Dialogs.OpenWithShell(e.OutputPath);
    }

    private bool HasEntry(HistoryEntry? e) => (e ?? Selected) != null;

    [RelayCommand(CanExecute = nameof(HasEntry))]
    private void OpenFolder(HistoryEntry? e)
    {
        e ??= Selected;
        if (e is null) return;
        if (e.OutputExists) Dialogs.OpenInExplorer(e.OutputPath!);
        else
        {
            var dir = e.OutputPath is null ? null : Path.GetDirectoryName(e.OutputPath);
            if (dir != null && Directory.Exists(dir)) Dialogs.OpenInExplorer(dir);
            else AppHost.Shell.Notify("La carpeta de destino ya no existe.", ToastKind.Warning);
        }
    }

    [RelayCommand(CanExecute = nameof(HasEntry))]
    private void OpenReport(HistoryEntry? e)
    {
        e ??= Selected;
        if (e?.HtmlReport is { } h && File.Exists(h)) Dialogs.OpenWithShell(h);
        else AppHost.Shell.Notify("El informe de modificaciones de esta operación no está disponible.", ToastKind.Warning);
    }

    [RelayCommand(CanExecute = nameof(HasEntry))]
    private void Repeat(HistoryEntry? e)
    {
        e ??= Selected;
        if (e is null) return;
        HistoryStore.JsonDocumentWrapper? cfg;
        try { cfg = HistoryStore.LoadConfiguration(e); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            Dialogs.Error("No se puede repetir la operación", "La configuración guardada no es legible: " + ex.Message);
            return;
        }
        if (cfg is null)
        {
            Dialogs.Error("No se puede repetir la operación", "No se conserva la configuración de esta operación (puede que se haya eliminado la carpeta de informes).");
            return;
        }
        if (!File.Exists(cfg.SourcePath))
        {
            Dialogs.Error("Informe original no encontrado", $"No se encuentra el informe original:\n{cfg.SourcePath}\n\nRestáurelo en su ubicación o cree una nueva operación.");
            return;
        }
        AppHost.Shell.NavigateTo(PageKey.NewReport, cfg);
    }

    [RelayCommand(CanExecute = nameof(HasEntry))]
    private async Task Delete(HistoryEntry? e)
    {
        e ??= Selected;
        if (e is null) return;
        if (!Dialogs.Confirm("Eliminar del historial",
                $"Se eliminará el registro de «{e.SourceName}» para {(string.IsNullOrEmpty(e.Client) ? "el cliente" : e.Client)} y su informe de modificaciones.\n\nEl archivo PBIX generado NO se elimina.",
                "Eliminar registro", destructive: true)) return;
        try
        {
            await Task.Run(() => App.History.Delete(e.Id));
            Entries.Remove(e);
            TotalCount = Math.Max(0, TotalCount - 1);
            Summary = $"{Entries.Count} operación(es)";
            OnPropertyChanged(nameof(IsEmpty));
            AppHost.Shell.Notify("Registro eliminado. El PBIX generado se conserva.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Dialogs.Error("No se pudo eliminar el registro", ex.Message);
        }
    }

    private bool CanClear() => TotalCount > 0;

    [RelayCommand(CanExecute = nameof(CanClear))]
    private async Task Clear()
    {
        if (!Dialogs.Confirm("Limpiar el historial",
                $"Se eliminarán los {TotalCount} registros del historial y sus informes de modificaciones. Esta acción no se puede deshacer.\n\nLos archivos PBIX generados NO se eliminan.",
                "Limpiar historial", destructive: true)) return;
        try
        {
            await Task.Run(() => App.History.Clear());
            await RefreshAsync();
            AppHost.Shell.Notify("Historial limpiado.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            Dialogs.Error("No se pudo limpiar el historial", ex.Message);
        }
    }

    private bool CanExport() => Entries.Count > 0;

    [RelayCommand(CanExecute = nameof(CanExport))]
    private void Export()
    {
        var path = Dialogs.SaveFile("CSV (*.csv)|*.csv", $"Historial_{DateTime.Now:yyyy-MM-dd}.csv", "Exportar historial");
        if (path is null) return;
        try
        {
            HistoryStore.ExportCsv(Entries, path);
            AppHost.Shell.Notify(IsFiltered ? "Historial filtrado exportado." : "Historial exportado.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo exportar", ex.Message); }
    }
}
