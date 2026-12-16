using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using BrandStudio.App.Services;
using BrandStudio.Core.Processing;
using BrandStudio.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AppHost = BrandStudio.App.App;

namespace BrandStudio.App.ViewModels;

public sealed record DiagnosticItem(string Label, string Value);

public sealed partial class StorageItem(string name, string path, string description) : ObservableObject
{
    public string Name { get; } = name;
    public string Path { get; } = path;
    public string Description { get; } = description;
    [ObservableProperty] private string _size = "Calculando…";
    [ObservableProperty] private int _files;
}

public sealed record LogLine(DateTimeOffset Time, LogLevel Level, string Category, string Message, string? Detail)
{
    public string TimeLabel => Time.ToLocalTime().ToString("dd/MM HH:mm:ss");
    public string LevelLabel => Level switch
    {
        LogLevel.Error => "Error",
        LogLevel.Warning => "Advertencia",
        LogLevel.Debug => "Depuración",
        _ => "Información",
    };
    /// <summary>Clave de estado para el conversor de colores (ok/warn/err/info/neutral).</summary>
    public string Kind => Level switch { LogLevel.Error => "err", LogLevel.Warning => "warn", LogLevel.Debug => "neutral", _ => "info" };
    public string Text => string.IsNullOrEmpty(Detail) ? Message : $"{Message} — {Detail}";
}

public sealed partial class DiagnosticsViewModel : PageViewModel
{
    public AppServices App { get; }
    public override string Title => "Diagnóstico";
    public override string Subtitle => "Estado del entorno, Power BI Desktop, almacenamiento local y registro de eventos.";

    public ObservableCollection<DiagnosticItem> Environment { get; } = [];
    public ObservableCollection<StorageItem> Storage { get; } = [];
    public ObservableCollection<LogLine> Log { get; } = [];
    public IReadOnlyList<LabeledOption<LogLevel?>> LogFilters { get; } =
    [
        new(null, "Todos los niveles"),
        new(LogLevel.Error, "Errores"),
        new(LogLevel.Warning, "Advertencias y errores"),
        new(LogLevel.Information, "Información, advertencias y errores"),
    ];

    [ObservableProperty] private DesktopInstallation? _desktop;
    [ObservableProperty] private bool _isDetecting;
    [ObservableProperty] private string _totalSize = "";
    [ObservableProperty] private LabeledOption<LogLevel?> _logFilter;
    [ObservableProperty] private string _logSearch = "";
    [ObservableProperty] private string _logInfo = "";

    private readonly List<LogLine> _allLog = [];
    private bool _subscribed;

    public DiagnosticsViewModel(AppServices app)
    {
        App = app;
        _logFilter = LogFilters[0];
    }

    public bool DesktopInstalled => Desktop?.IsInstalled == true;
    public string DesktopTitle => Desktop is null ? "Detectando…" : Desktop.IsInstalled ? $"Power BI Desktop {Desktop.Version ?? ""}".Trim() : "Power BI Desktop no detectado";
    public string DesktopEdition => Desktop?.EditionLabel ?? "—";
    public string DesktopPath => Desktop?.ExecutablePath ?? "—";
    public string DesktopDetail => Desktop?.Detail ?? "";
    public string AutomationNote => DesktopInstalled
        ? "La automatización abre y guarda informes en una instancia propia de Power BI Desktop, sin interferir con las ventanas abiertas por el usuario. Si aparece una solicitud de credenciales o una etiqueta de confidencialidad, el proceso se pausa y se indica qué hacer."
        : "Sin Power BI Desktop la aplicación analiza y genera informes con validación estructural; el resultado queda «pendiente de validación manual». Instálelo desde Microsoft Store o desde el sitio oficial de Microsoft, o indique su ubicación en Configuración.";

    partial void OnDesktopChanged(DesktopInstallation? value)
    {
        OnPropertyChanged(nameof(DesktopInstalled));
        OnPropertyChanged(nameof(DesktopTitle));
        OnPropertyChanged(nameof(DesktopEdition));
        OnPropertyChanged(nameof(DesktopPath));
        OnPropertyChanged(nameof(DesktopDetail));
        OnPropertyChanged(nameof(AutomationNote));
    }

    partial void OnLogFilterChanged(LabeledOption<LogLevel?> value) => ApplyLogFilter();
    partial void OnLogSearchChanged(string value) => ApplyLogFilter();

    public override void OnNavigatedTo(object? parameter)
    {
        LoadEnvironment();
        _ = RescanAsync();
        _ = ComputeStorageAsync();
        _ = LoadLogAsync();
        if (!_subscribed)
        {
            App.Log.Written += OnLogWritten;
            _subscribed = true;
        }
    }

    // ───────────────────────── Entorno ─────────────────────────

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    private const int SmCMonitors = 80;

    private void LoadEnvironment()
    {
        Environment.Clear();
        var asm = typeof(DiagnosticsViewModel).Assembly;
        var version = asm.GetName().Version?.ToString(3) ?? "1.0.0";
        Environment.Add(new("Aplicación", $"Power BI Brand Studio {version}"));
        Environment.Add(new("Sistema operativo", $"{RuntimeInformation.OSDescription.Trim()} ({RuntimeInformation.OSArchitecture})"));
        Environment.Add(new(".NET", RuntimeInformation.FrameworkDescription + (string.IsNullOrEmpty(System.Environment.ProcessPath) ? "" : " · autocontenido")));
        Environment.Add(new("Proceso", $"{RuntimeInformation.ProcessArchitecture} · {(System.Environment.Is64BitProcess ? "64 bits" : "32 bits")} · {System.Environment.ProcessorCount} núcleos lógicos"));
        var window = Application.Current?.MainWindow;
        var dpi = window != null ? VisualTreeHelper.GetDpi(window) : new DpiScale(1, 1);
        Environment.Add(new("Escalado de pantalla", $"{dpi.DpiScaleX * 100:0} % ({dpi.PixelsPerInchX:0} ppp)"));
        var monitors = GetSystemMetrics(SmCMonitors);
        Environment.Add(new("Monitores", $"{monitors} · área virtual {SystemParameters.VirtualScreenWidth * dpi.DpiScaleX:0} × {SystemParameters.VirtualScreenHeight * dpi.DpiScaleY:0} px"));
        Environment.Add(new("Pantalla principal", $"{SystemParameters.PrimaryScreenWidth * dpi.DpiScaleX:0} × {SystemParameters.PrimaryScreenHeight * dpi.DpiScaleY:0} px"));
        Environment.Add(new("Idioma", $"{System.Globalization.CultureInfo.CurrentUICulture.DisplayName} · interfaz {App.Settings.Language}"));
        using var p = Process.GetCurrentProcess();
        Environment.Add(new("Memoria en uso", $"{p.WorkingSet64 / 1048576.0:0} MB"));
        Environment.Add(new("Conexiones de red", "Ninguna. La aplicación no realiza conexiones externas ni envía telemetría."));
    }

    // ───────────────────────── Power BI Desktop ─────────────────────────

    [RelayCommand]
    private async Task RescanAsync()
    {
        IsDetecting = true;
        try
        {
            Desktop = await Task.Run(App.RefreshDesktop);
            AppHost.Shell.RefreshDesktopStatus();
        }
        finally { IsDetecting = false; }
    }

    [RelayCommand]
    private void OpenDesktopFolder()
    {
        if (Desktop?.ExecutablePath is { } p && File.Exists(p)) Dialogs.OpenInExplorer(p);
    }

    [RelayCommand]
    private void GoToSettings() => AppHost.Shell.NavigateTo(PageKey.Settings, null);

    // ───────────────────────── Almacenamiento ─────────────────────────

    [RelayCommand]
    private async Task ComputeStorageAsync()
    {
        var paths = App.Paths;
        var temp = App.TempRoot;
        Storage.Clear();
        Storage.Add(new("Perfiles", paths.Profiles, "Perfiles corporativos y logotipos"));
        Storage.Add(new("Temas", paths.Themes, "Biblioteca de temas JSON"));
        Storage.Add(new("Informes", paths.Reports, "Informes de cambios (HTML y JSON)"));
        Storage.Add(new("Historial", paths.History, "Base de datos SQLite del historial"));
        Storage.Add(new("Configuración", paths.Config, "Preferencias de la aplicación"));
        Storage.Add(new("Registro", paths.Logs, "Registro de eventos (30 días)"));
        Storage.Add(new("Caché", paths.Cache, "Caché de análisis"));
        Storage.Add(new("Temporales", temp, "Copias de trabajo aisladas"));
        TotalSize = "Calculando…";
        long total = 0;
        foreach (var item in Storage.ToList())
        {
            var (bytes, files) = await Task.Run(() => Measure(item.Path));
            item.Size = FormatSize(bytes);
            item.Files = files;
            total += bytes;
        }
        TotalSize = FormatSize(total);
    }

    private static (long Bytes, int Files) Measure(string dir)
    {
        long bytes = 0;
        var files = 0;
        try
        {
            if (!Directory.Exists(dir)) return (0, 0);
            foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true }))
            {
                bytes += f.Length;
                files++;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return (bytes, files);
    }

    private static string FormatSize(long b) => b switch
    {
        < 1024 => $"{b} B",
        < 1024 * 1024 => $"{b / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{b / 1048576.0:0.#} MB",
        _ => $"{b / 1073741824.0:0.##} GB",
    };

    [RelayCommand]
    private void OpenFolder(string? path)
    {
        if (!string.IsNullOrEmpty(path)) Dialogs.OpenInExplorer(path);
    }

    [RelayCommand]
    private void OpenDataRoot() => Dialogs.OpenInExplorer(App.Paths.Root);

    [RelayCommand]
    private async Task CleanTemp()
    {
        if (!Dialogs.Confirm("Limpiar archivos temporales",
                "Se eliminarán las copias de trabajo inactivas (sin cambios en los últimos 10 minutos). Los trabajos en curso, los informes originales y los generados no se ven afectados.",
                "Limpiar")) return;
        var root = App.TempRoot;
        var removed = await Task.Run(() =>
        {
            var n = 0;
            if (!Directory.Exists(root)) return 0;
            foreach (var d in Directory.EnumerateDirectories(root))
            {
                try
                {
                    var last = new DirectoryInfo(d).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                        .Select(i => i.LastWriteTimeUtc).DefaultIfEmpty(Directory.GetLastWriteTimeUtc(d)).Max();
                    if (DateTime.UtcNow - last < TimeSpan.FromMinutes(10)) continue;
                    Directory.Delete(d, true);
                    n++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return n;
        });
        App.Log.Info("Diagnóstico", $"Limpieza manual de temporales: {removed} carpeta(s)");
        AppHost.Shell.Notify(removed == 0 ? "No había archivos temporales inactivos." : $"Se eliminaron {removed} copia(s) de trabajo temporales.", ToastKind.Success);
        await ComputeStorageAsync();
    }

    // ───────────────────────── Registro ─────────────────────────

    [RelayCommand]
    private async Task LoadLogAsync()
    {
        var dir = App.Log.Directory;
        var lines = await Task.Run(() =>
        {
            var result = new List<LogLine>();
            try
            {
                var files = Directory.EnumerateFiles(dir, "brandstudio-*.jsonl").OrderByDescending(f => f).Take(3).Reverse();
                foreach (var f in files)
                {
                    string[] raw;
                    using (var fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var sr = new StreamReader(fs)) raw = sr.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    foreach (var l in raw)
                    {
                        try
                        {
                            var e = JsonSerializer.Deserialize<AppLog.LogEntry>(l, SettingsStore.Options);
                            if (e != null) result.Add(new LogLine(e.Time, e.Level, e.Category, e.Message, e.Detail));
                        }
                        catch (JsonException) { /* línea dañada: se ignora */ }
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return result.TakeLast(1000).ToList();
        });
        _allLog.Clear();
        _allLog.AddRange(lines);
        ApplyLogFilter();
    }

    private void OnLogWritten(AppLog.LogEntry e)
    {
        var line = new LogLine(e.Time, e.Level, e.Category, e.Message, e.Detail);
        Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            _allLog.Add(line);
            if (_allLog.Count > 1500) _allLog.RemoveRange(0, 500);
            if (Matches(line)) Log.Insert(0, line);
        });
    }

    private bool Matches(LogLine l) =>
        (LogFilter.Value is not { } max || l.Level <= max) &&
        (string.IsNullOrWhiteSpace(LogSearch) || l.Text.Contains(LogSearch, StringComparison.CurrentCultureIgnoreCase) || l.Category.Contains(LogSearch, StringComparison.CurrentCultureIgnoreCase));

    private void ApplyLogFilter()
    {
        Log.Clear();
        foreach (var l in Enumerable.Reverse(_allLog).Where(Matches).Take(500)) Log.Add(l);
        var errors = _allLog.Count(l => l.Level == LogLevel.Error);
        var warnings = _allLog.Count(l => l.Level == LogLevel.Warning);
        LogInfo = $"{_allLog.Count} evento(s) recientes · {errors} error(es) · {warnings} advertencia(s)";
    }

    [RelayCommand]
    private void OpenLogFolder() => Dialogs.OpenInExplorer(App.Log.Directory);

    // ───────────────────────── Resumen ─────────────────────────

    [RelayCommand]
    private void CopySummary()
    {
        var sb = new StringBuilder();
        sb.AppendLine("Power BI Brand Studio — resumen de diagnóstico");
        sb.AppendLine($"Fecha: {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine();
        foreach (var e in Environment) sb.AppendLine($"{e.Label}: {e.Value}");
        sb.AppendLine();
        sb.AppendLine($"Power BI Desktop: {DesktopTitle} · {DesktopEdition}");
        sb.AppendLine($"Modo de almacenamiento: {(App.Paths.IsPortable ? "portable" : "local")}");
        foreach (var s in Storage) sb.AppendLine($"{s.Name}: {s.Size} ({s.Files} archivos)");
        sb.AppendLine($"Total: {TotalSize}");
        sb.AppendLine();
        sb.AppendLine($"Nivel de validación: {App.Settings.ValidationLevel} · Protección semántica: {App.Settings.ProtectSemanticColors} · Formato condicional: {App.Settings.ProtectConditionalFormatting}");
        var errors = _allLog.Where(l => l.Level == LogLevel.Error).TakeLast(10).ToList();
        if (errors.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("Últimos errores:");
            foreach (var e in errors) sb.AppendLine($"  {e.TimeLabel} [{e.Category}] {e.Text}");
        }
        // Sin datos sensibles: se ocultan las rutas del perfil de usuario
        var text = Anonymize(sb.ToString());
        try
        {
            Clipboard.SetText(text);
            AppHost.Shell.Notify("Resumen de diagnóstico copiado al portapapeles (sin rutas personales ni datos de informes).", ToastKind.Success);
        }
        catch (COMException) { Dialogs.Error("No se pudo copiar", "El portapapeles está en uso por otra aplicación. Inténtelo de nuevo."); }
    }

    public static string Anonymize(string text)
    {
        var profile = System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile)) text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        var user = System.Environment.UserName;
        if (user.Length > 2) text = text.Replace(user, "<usuario>", StringComparison.OrdinalIgnoreCase);
        return text;
    }
}
