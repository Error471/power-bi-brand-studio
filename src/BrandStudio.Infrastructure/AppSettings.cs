using System.Text.Json;
using System.Text.Json.Serialization;
using BrandStudio.Core.Processing;

namespace BrandStudio.Infrastructure;

public enum LogLevel { Error, Warning, Information, Debug }

/// <summary>Configuración de la aplicación (JSON versionado en Config/settings.json).</summary>
public sealed class AppSettings
{
    public const int CurrentVersion = 1;
    public int Version { get; set; } = CurrentVersion;
    public string? OutputFolder { get; set; }
    public string? TempFolder { get; set; }
    public string? PowerBIDesktopPath { get; set; }
    public string NamingPattern { get; set; } = OutputNaming.DefaultPattern;
    public ValidationLevel ValidationLevel { get; set; } = ValidationLevel.OpenAndSaveInDesktop;
    public bool ProtectSemanticColors { get; set; } = true;
    public bool ProtectConditionalFormatting { get; set; } = true;
    public OverwritePolicy OverwritePolicy { get; set; } = OverwritePolicy.CreateUnique;
    public bool KeepTempOnError { get; set; }
    public bool AutoCleanTemp { get; set; } = true;
    public LogLevel LogLevel { get; set; } = LogLevel.Information;
    public string Language { get; set; } = "es-ES";
    public int HistoryRetentionDays { get; set; } = 365;
    public bool OpenFolderWhenDone { get; set; }
    /// <summary>Menú lateral contraído (solo iconos).</summary>
    public bool NavCollapsed { get; set; }
    public int DesktopTimeoutMinutes { get; set; } = 5;
    public List<string> RecentReports { get; set; } = [];
    public List<string> RecentProfiles { get; set; } = [];

    public void AddRecentReport(string path)
    {
        RecentReports.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        RecentReports.Insert(0, path);
        if (RecentReports.Count > 12) RecentReports.RemoveRange(12, RecentReports.Count - 12);
    }

    public void AddRecentProfile(string id)
    {
        RecentProfiles.Remove(id);
        RecentProfiles.Insert(0, id);
        if (RecentProfiles.Count > 8) RecentProfiles.RemoveRange(8, RecentProfiles.Count - 8);
    }

    public string EffectiveOutputFolder => !string.IsNullOrWhiteSpace(OutputFolder) ? OutputFolder
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Power BI Brand Studio");
}

public sealed class SettingsStore
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _file;
    public SettingsStore(AppPaths paths) => _file = Path.Combine(paths.Config, "settings.json");

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_file)) return new AppSettings();
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_file), Options) ?? new AppSettings();
            return Migrate(s);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Configuración dañada: se conserva una copia y se restauran los valores predeterminados
            try { File.Copy(_file, _file + ".corrupt", true); } catch (IOException) { }
            return new AppSettings();
        }
    }

    private static AppSettings Migrate(AppSettings s)
    {
        if (s.Version > AppSettings.CurrentVersion) return s;
        s.Version = AppSettings.CurrentVersion;
        return s;
    }

    public void Save(AppSettings s)
    {
        var tmp = _file + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(s, Options));
        File.Move(tmp, _file, true);
    }

    public static void Export(AppSettings s, string path) => File.WriteAllText(path, JsonSerializer.Serialize(s, Options));

    public static AppSettings Import(string path)
    {
        var fi = new FileInfo(path);
        if (fi.Length > 1024 * 1024) throw new InvalidDataException("El archivo de configuración es demasiado grande.");
        var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options) ?? throw new InvalidDataException("Configuración vacía.");
        if (s.Version > AppSettings.CurrentVersion) throw new InvalidDataException("La configuración procede de una versión más reciente de la aplicación.");
        return Migrate(s);
    }
}
