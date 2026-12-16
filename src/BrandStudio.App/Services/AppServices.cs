using BrandStudio.Automation;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Profiles;
using BrandStudio.Infrastructure;

namespace BrandStudio.App.Services;

/// <summary>Servicios de aplicación compartidos (rutas, configuración, registro, historial, perfiles, temas y Power BI Desktop).</summary>
public sealed class AppServices
{
    public AppPaths Paths { get; }
    public SettingsStore SettingsStore { get; }
    public AppSettings Settings { get; private set; }
    public AppLog Log { get; }
    public HistoryStore History { get; }
    public ProfileStore Profiles { get; }
    public ThemeStore Themes { get; }
    public PowerBIDesktopService Desktop { get; }
    private DesktopInstallation? _desktopInfo;

    public event Action? SettingsChanged;
    public event Action? DataChanged;

    public AppServices(AppPaths paths)
    {
        Paths = paths;
        SettingsStore = new SettingsStore(paths);
        Settings = SettingsStore.Load();
        Log = new AppLog(paths) { Level = Settings.LogLevel };
        History = new HistoryStore(paths);
        Profiles = new ProfileStore(paths.Profiles);
        Themes = new ThemeStore(paths);
        Desktop = new PowerBIDesktopService(() => Settings.PowerBIDesktopPath) { Log = m => Log.Info("Desktop", m) };
    }

    public string TempRoot => string.IsNullOrWhiteSpace(Settings.TempFolder) ? Paths.Temp : Settings.TempFolder!;

    public DesktopInstallation DesktopInfo => _desktopInfo ??= Desktop.Detect();

    public DesktopInstallation RefreshDesktop() => _desktopInfo = Desktop.Detect();

    public void SaveSettings()
    {
        SettingsStore.Save(Settings);
        Log.Level = Settings.LogLevel;
        _desktopInfo = null;
        SettingsChanged?.Invoke();
    }

    public void ReplaceSettings(AppSettings s)
    {
        Settings = s;
        SaveSettings();
    }

    public void NotifyDataChanged() => DataChanged?.Invoke();

    public BrandingPipeline CreatePipeline() => new(TempRoot, Desktop);
}
