using System.ComponentModel;
using BrandStudio.App.Services;
using BrandStudio.Automation;
using BrandStudio.Core.Processing;
using BrandStudio.Infrastructure;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using AppHost = BrandStudio.App.App;

namespace BrandStudio.App.ViewModels;

public sealed record NamingTokenOption(string Token, string Description);

public sealed partial class SettingsViewModel : PageViewModel
{
    public AppServices App { get; }
    public override string Title => "Configuración";
    public override string Subtitle => "Preferencias de generación, validación, almacenamiento y registro. Se aplican a nuevas operaciones.";

    public IReadOnlyList<LabeledOption<ValidationLevel>> ValidationLevels => SettingsOptions.ValidationLevels;
    public IReadOnlyList<LabeledOption<OverwritePolicy>> OverwritePolicies => SettingsOptions.OverwritePolicies;
    public IReadOnlyList<LabeledOption<LogLevel>> LogLevels => SettingsOptions.LogLevels;
    public IReadOnlyList<LabeledOption<string>> Languages => SettingsOptions.Languages;
    public IReadOnlyList<NamingTokenOption> Tokens { get; } = OutputNaming.Tokens.Select(t => new NamingTokenOption(t.Token, t.Description)).ToList();
    public IReadOnlyList<int> RetentionOptions { get; } = [30, 90, 180, 365, 730, 3650];

    [ObservableProperty] private string _outputFolder = "";
    [ObservableProperty] private string _tempFolder = "";
    [ObservableProperty] private string _desktopPath = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(NamingExample))] private string _namingPattern = "";
    [ObservableProperty] private LabeledOption<ValidationLevel> _validationLevel = SettingsOptions.ValidationLevels[2];
    [ObservableProperty] private bool _protectSemanticColors;
    [ObservableProperty] private bool _protectConditionalFormatting;
    [ObservableProperty] private LabeledOption<OverwritePolicy> _overwritePolicy = SettingsOptions.OverwritePolicies[0];
    [ObservableProperty] private bool _keepTempOnError;
    [ObservableProperty] private bool _autoCleanTemp;
    [ObservableProperty] private LabeledOption<LogLevel> _logLevel = SettingsOptions.LogLevels[2];
    [ObservableProperty] private LabeledOption<string> _language = SettingsOptions.Languages[0];
    [ObservableProperty] private int _historyRetentionDays;
    [ObservableProperty] private int _desktopTimeoutMinutes;
    [ObservableProperty] private bool _openFolderWhenDone;

    [ObservableProperty] private bool _isDirty;
    [ObservableProperty] private string _desktopDetection = "";
    [ObservableProperty] private bool _desktopFound;
    [ObservableProperty] private bool _isDetecting;

    private bool _loading;

    public SettingsViewModel(AppServices app)
    {
        App = app;
        LoadFrom(app.Settings);
        PropertyChanged += OnAnyChanged;
    }

    public string DefaultOutputFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Power BI Brand Studio");
    public string DefaultTempFolder => App.Paths.Temp;
    public string DataRoot => App.Paths.Root;
    public bool IsPortable => App.Paths.IsPortable;
    public string StorageModeLabel => IsPortable ? "Modo portable" : "Modo local";
    public string StorageModeDetail => IsPortable
        ? "Los datos se guardan en la carpeta «PowerBIBrandStudio.Data» junto al ejecutable. Para volver al modo local, cierre la aplicación y cambie el nombre de esa carpeta o muévala."
        : "Los datos se guardan en el perfil de usuario de Windows (%LOCALAPPDATA%\\PowerBIBrandStudio). Active el modo portable para llevar la aplicación y sus datos en una unidad USB.";
    public string PortableFolder => Path.Combine(AppContext.BaseDirectory, AppPaths.PortableFolderName);

    public string NamingExample
    {
        get
        {
            try { return OutputNaming.Build(NamingPattern, "Informe_SLA_Original.pbix", "Cliente A", "Perfil corporativo"); }
            catch (ArgumentException) { return "Patrón no válido"; }
        }
    }

    public override void OnNavigatedTo(object? parameter)
    {
        if (!IsDirty) LoadFrom(App.Settings);
        if (string.IsNullOrEmpty(DesktopDetection)) _ = DetectAsync(false);
    }

    public override bool CanLeave()
    {
        if (!IsDirty) return true;
        if (Dialogs.Confirm("Cambios sin guardar", "Hay cambios de configuración sin guardar. ¿Desea guardarlos antes de salir?", "Guardar"))
            return Save();
        LoadFrom(App.Settings);
        return true;
    }

    private void OnAnyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_loading) return;
        if (e.PropertyName is nameof(IsDirty) or nameof(DesktopDetection) or nameof(DesktopFound) or nameof(IsDetecting) or nameof(NamingExample)) return;
        IsDirty = true;
    }

    partial void OnIsDirtyChanged(bool value)
    {
        SaveCommand.NotifyCanExecuteChanged();
        DiscardCommand.NotifyCanExecuteChanged();
    }

    private void LoadFrom(AppSettings s)
    {
        _loading = true;
        OutputFolder = s.OutputFolder ?? "";
        TempFolder = s.TempFolder ?? "";
        DesktopPath = s.PowerBIDesktopPath ?? "";
        NamingPattern = s.NamingPattern;
        ValidationLevel = ValidationLevels.FirstOrDefault(o => o.Value == s.ValidationLevel) ?? ValidationLevels[^1];
        ProtectSemanticColors = s.ProtectSemanticColors;
        ProtectConditionalFormatting = s.ProtectConditionalFormatting;
        OverwritePolicy = OverwritePolicies.FirstOrDefault(o => o.Value == s.OverwritePolicy) ?? OverwritePolicies[0];
        KeepTempOnError = s.KeepTempOnError;
        AutoCleanTemp = s.AutoCleanTemp;
        LogLevel = LogLevels.FirstOrDefault(o => o.Value == s.LogLevel) ?? LogLevels[2];
        Language = Languages.FirstOrDefault(o => s.Language.StartsWith(o.Value[..2], StringComparison.OrdinalIgnoreCase)) ?? Languages[0];
        HistoryRetentionDays = s.HistoryRetentionDays;
        DesktopTimeoutMinutes = s.DesktopTimeoutMinutes;
        OpenFolderWhenDone = s.OpenFolderWhenDone;
        _loading = false;
        IsDirty = false;
    }

    private string? Validate()
    {
        if (!string.IsNullOrWhiteSpace(OutputFolder) && !Path.IsPathFullyQualified(OutputFolder)) return "La carpeta de salida debe ser una ruta completa (por ejemplo, C:\\Informes).";
        if (!string.IsNullOrWhiteSpace(TempFolder) && !Path.IsPathFullyQualified(TempFolder)) return "La carpeta temporal debe ser una ruta completa.";
        if (!string.IsNullOrWhiteSpace(DesktopPath) && (!File.Exists(DesktopPath) || !DesktopPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            return "La ubicación de Power BI Desktop debe apuntar a un ejecutable existente (PBIDesktop.exe).";
        if (string.IsNullOrWhiteSpace(NamingPattern)) return "El patrón de nombres no puede estar vacío.";
        if (NamingPattern.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|']) >= 0) return "El patrón de nombres contiene caracteres no permitidos en nombres de archivo.";
        if (DesktopTimeoutMinutes is < 1 or > 60) return "El tiempo de espera de Power BI Desktop debe estar entre 1 y 60 minutos.";
        if (HistoryRetentionDays is < 1 or > 3650) return "La retención del historial debe estar entre 1 y 3650 días.";
        return null;
    }

    private bool CanSave() => IsDirty;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void SaveSettings() => Save();

    // Alias usado por la barra inferior y por CanLeave
    public IRelayCommand SaveCommand => SaveSettingsCommand;

    private bool Save()
    {
        if (Validate() is { } error)
        {
            Dialogs.Error("Revise la configuración", error);
            return false;
        }
        var s = App.Settings;
        var languageChanged = !string.Equals(s.Language, Language.Value, StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(TempFolder))
        {
            try { Directory.CreateDirectory(TempFolder); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Dialogs.Error("Carpeta temporal no disponible", ex.Message);
                return false;
            }
        }
        s.OutputFolder = NullIfEmpty(OutputFolder);
        s.TempFolder = NullIfEmpty(TempFolder);
        s.PowerBIDesktopPath = NullIfEmpty(DesktopPath);
        s.NamingPattern = NamingPattern.Trim();
        s.ValidationLevel = ValidationLevel.Value;
        s.ProtectSemanticColors = ProtectSemanticColors;
        s.ProtectConditionalFormatting = ProtectConditionalFormatting;
        s.OverwritePolicy = OverwritePolicy.Value;
        s.KeepTempOnError = KeepTempOnError;
        s.AutoCleanTemp = AutoCleanTemp;
        s.LogLevel = LogLevel.Value;
        s.Language = Language.Value;
        s.HistoryRetentionDays = HistoryRetentionDays;
        s.DesktopTimeoutMinutes = DesktopTimeoutMinutes;
        s.OpenFolderWhenDone = OpenFolderWhenDone;
        try { App.SaveSettings(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.Error("No se pudo guardar la configuración", ex.Message);
            return false;
        }
        if (languageChanged) AppHost.ApplyLanguage(s.Language);
        IsDirty = false;
        App.Log.Info("Configuración", "Configuración guardada");
        AppHost.Shell.Notify("Configuración guardada.", ToastKind.Success);
        return true;
    }

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Discard() => LoadFrom(App.Settings);

    [RelayCommand]
    private void BrowseOutput()
    {
        var f = Dialogs.OpenFolder("Carpeta de salida predeterminada", string.IsNullOrWhiteSpace(OutputFolder) ? DefaultOutputFolder : OutputFolder);
        if (f != null) OutputFolder = f;
    }

    [RelayCommand]
    private void BrowseTemp()
    {
        var f = Dialogs.OpenFolder("Carpeta para archivos temporales", string.IsNullOrWhiteSpace(TempFolder) ? DefaultTempFolder : TempFolder);
        if (f != null) TempFolder = f;
    }

    [RelayCommand]
    private void BrowseDesktop()
    {
        var f = Dialogs.OpenFile("Power BI Desktop (PBIDesktop*.exe)|PBIDesktop*.exe|Ejecutables (*.exe)|*.exe", "Seleccionar el ejecutable de Power BI Desktop");
        if (f is null) return;
        DesktopPath = f;
        _ = DetectAsync(true);
    }

    [RelayCommand]
    private Task Autodetect()
    {
        DesktopPath = "";
        return DetectAsync(false);
    }

    private async Task DetectAsync(bool useManual)
    {
        IsDetecting = true;
        try
        {
            var manual = useManual && !string.IsNullOrWhiteSpace(DesktopPath) ? DesktopPath : null;
            var d = await Task.Run(() => DesktopLocator.Detect(manual));
            DesktopFound = d.IsInstalled;
            DesktopDetection = d.IsInstalled
                ? $"{d.EditionLabel} · versión {d.Version ?? "desconocida"}\n{d.ExecutablePath}"
                : "No se ha detectado Power BI Desktop. Puede indicar manualmente la ubicación de PBIDesktop.exe. Sin Power BI Desktop, los informes se validan solo estructuralmente.";
        }
        finally { IsDetecting = false; }
    }

    [RelayCommand]
    private void InsertToken(string token) => NamingPattern = string.IsNullOrEmpty(NamingPattern) ? token : NamingPattern.TrimEnd() + "_" + token;

    [RelayCommand]
    private void OpenDataFolder() => Dialogs.OpenInExplorer(App.Paths.Root);

    [RelayCommand]
    private void EnablePortable()
    {
        if (IsPortable) { Dialogs.OpenInExplorer(App.Paths.Root); return; }
        if (!Dialogs.Confirm("Activar el modo portable",
                $"Se creará la carpeta de datos junto al ejecutable:\n{PortableFolder}\n\nSe copiarán la configuración, los perfiles de clientes y los temas actuales. El historial permanece en el modo local. El cambio se aplicará la próxima vez que inicie la aplicación.",
                "Activar modo portable")) return;
        var folder = AppPaths.EnablePortable();
        if (folder is null)
        {
            Dialogs.Error("No se puede activar el modo portable", "La carpeta del ejecutable no permite escritura (por ejemplo, Archivos de programa o una unidad de solo lectura). Copie el ejecutable a una carpeta con permisos de escritura.");
            return;
        }
        var copied = 0;
        try
        {
            foreach (var (src, name) in new[] { (App.Paths.Config, "Config"), (App.Paths.Profiles, "Profiles"), (App.Paths.Themes, "Themes") })
                copied += CopyDirectory(src, Path.Combine(folder, name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Dialogs.Error("Copia incompleta", "El modo portable está activado, pero no se pudieron copiar todos los datos: " + ex.Message);
        }
        App.Log.Info("Configuración", $"Modo portable activado ({copied} archivos copiados)");
        Dialogs.Info("Modo portable activado", $"Se han copiado {copied} archivo(s). Reinicie la aplicación para utilizar la carpeta portable.");
    }

    private static int CopyDirectory(string source, string target)
    {
        if (!Directory.Exists(source)) return 0;
        var n = 0;
        Directory.CreateDirectory(target);
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(source, file);
            var dest = Path.Combine(target, rel);
            if (File.Exists(dest)) continue; // nunca sobrescribe datos portables existentes
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest);
            n++;
        }
        return n;
    }

    [RelayCommand]
    private void ExportSettings()
    {
        if (IsDirty && !Save()) return;
        var path = Dialogs.SaveFile("Configuración de Brand Studio (*.json)|*.json", "PowerBIBrandStudio_configuracion.json", "Exportar configuración");
        if (path is null) return;
        try
        {
            SettingsStore.Export(App.Settings, path);
            AppHost.Shell.Notify("Configuración exportada.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo exportar", ex.Message); }
    }

    [RelayCommand]
    private void ImportSettings()
    {
        var path = Dialogs.OpenFile("Configuración de Brand Studio (*.json)|*.json", "Importar configuración");
        if (path is null) return;
        AppSettings imported;
        try { imported = SettingsStore.Import(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or NotSupportedException or BrandStudio.Core.Common.BrandStudioException)
        {
            Dialogs.Error("Archivo de configuración no válido", ex.Message);
            return;
        }
        // Los recientes son propios de cada equipo: se conservan los actuales
        imported.RecentReports = App.Settings.RecentReports;
        imported.RecentProfiles = App.Settings.RecentProfiles;
        var languageChanged = !string.Equals(imported.Language, App.Settings.Language, StringComparison.OrdinalIgnoreCase);
        App.ReplaceSettings(imported);
        if (languageChanged) AppHost.ApplyLanguage(imported.Language);
        LoadFrom(imported);
        AppHost.Shell.Notify("Configuración importada y aplicada.", ToastKind.Success);
    }

    [RelayCommand]
    private void RestoreDefaults()
    {
        if (!Dialogs.Confirm("Restaurar valores predeterminados", "Se restablecerán todas las preferencias a sus valores predeterminados. Los perfiles, temas e historial no se modifican.", "Restaurar")) return;
        var fresh = new AppSettings { RecentReports = App.Settings.RecentReports, RecentProfiles = App.Settings.RecentProfiles };
        var languageChanged = !string.Equals(fresh.Language, App.Settings.Language, StringComparison.OrdinalIgnoreCase);
        App.ReplaceSettings(fresh);
        if (languageChanged) AppHost.ApplyLanguage(fresh.Language);
        LoadFrom(fresh);
        _ = DetectAsync(false);
        AppHost.Shell.Notify("Valores predeterminados restaurados.", ToastKind.Success);
    }
}
