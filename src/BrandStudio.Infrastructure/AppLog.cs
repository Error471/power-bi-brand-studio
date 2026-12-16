using System.Text.Json;

namespace BrandStudio.Infrastructure;

/// <summary>
/// Registro estructurado local (JSON Lines, un archivo por día en Logs/). No registra contenido de informes,
/// datos de negocio ni credenciales: solo eventos, fases, nombres de archivo y mensajes de error.
/// </summary>
public sealed class AppLog
{
    private readonly string _dir;
    private readonly object _lock = new();
    public LogLevel Level { get; set; } = LogLevel.Information;
    public event Action<LogEntry>? Written;

    public AppLog(AppPaths paths) => _dir = paths.Logs;

    public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Category, string Message, string? Detail);

    public void Error(string category, string message, Exception? ex = null) => Write(LogLevel.Error, category, message, ex?.GetType().Name + ": " + ex?.Message);
    public void Warn(string category, string message) => Write(LogLevel.Warning, category, message, null);
    public void Info(string category, string message) => Write(LogLevel.Information, category, message, null);
    public void Debug(string category, string message) => Write(LogLevel.Debug, category, message, null);

    public void Write(LogLevel level, string category, string message, string? detail)
    {
        if (level > Level) return;
        var e = new LogEntry(DateTimeOffset.Now, level, category, Redact(message)!, Redact(detail));
        try
        {
            lock (_lock)
            {
                var file = Path.Combine(_dir, $"brandstudio-{DateTime.Now:yyyyMMdd}.jsonl");
                File.AppendAllText(file, JsonSerializer.Serialize(e, SettingsStore.Options).ReplaceLineEndings("") + Environment.NewLine);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Written?.Invoke(e);
    }

    public string Directory => _dir;

    private static readonly string UserProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Sustituye la carpeta del perfil de Windows (que incluye el nombre del usuario) por %USERPROFILE%.</summary>
    public static string? Redact(string? text) =>
        string.IsNullOrEmpty(text) || UserProfile.Length < 4 ? text : text.Replace(UserProfile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);

    /// <summary>Elimina registros con más de <paramref name="days"/> días.</summary>
    public void Prune(int days = 30)
    {
        foreach (var f in System.IO.Directory.EnumerateFiles(_dir, "brandstudio-*.jsonl"))
            try { if (DateTime.Now - File.GetLastWriteTime(f) > TimeSpan.FromDays(days)) File.Delete(f); }
            catch (IOException) { }
    }
}
