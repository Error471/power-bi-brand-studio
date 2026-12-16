namespace BrandStudio.Infrastructure;

/// <summary>
/// Ubicaciones de datos. Modo portable: carpeta «PowerBIBrandStudio.Data» junto al ejecutable si existe y admite escritura.
/// Modo local: %LOCALAPPDATA%\PowerBIBrandStudio\. No se usa el registro de Windows.
/// </summary>
public sealed class AppPaths
{
    public const string PortableFolderName = "PowerBIBrandStudio.Data";

    public string Root { get; }
    public bool IsPortable { get; }
    public string Profiles => Sub("Profiles");
    public string Themes => Sub("Themes");
    public string Logs => Sub("Logs");
    public string Temp => Sub("Temp");
    public string Reports => Sub("Reports");
    public string Cache => Sub("Cache");
    public string Config => Sub("Config");
    public string History => Sub("History");

    private AppPaths(string root, bool portable)
    {
        Root = root;
        IsPortable = portable;
    }

    private string Sub(string name)
    {
        var p = Path.Combine(Root, name);
        Directory.CreateDirectory(p);
        return p;
    }

    public static AppPaths Resolve(string? overrideRoot = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideRoot)) return Create(overrideRoot, false);
        var exeDir = AppContext.BaseDirectory;
        var portable = Path.Combine(exeDir, PortableFolderName);
        if (Directory.Exists(portable) && IsWritable(portable)) return Create(portable, true);
        var local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PowerBIBrandStudio");
        return Create(local, false);
    }

    /// <summary>Activa el modo portable creando la carpeta de datos junto al ejecutable.</summary>
    public static string? EnablePortable()
    {
        var portable = Path.Combine(AppContext.BaseDirectory, PortableFolderName);
        try
        {
            Directory.CreateDirectory(portable);
            return IsWritable(portable) ? portable : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static AppPaths Create(string root, bool portable)
    {
        Directory.CreateDirectory(root);
        var p = new AppPaths(root, portable);
        foreach (var d in new[] { p.Profiles, p.Themes, p.Logs, p.Temp, p.Reports, p.Cache, p.Config, p.History }) _ = d;
        return p;
    }

    private static bool IsWritable(string dir)
    {
        try
        {
            var probe = Path.Combine(dir, ".write_test_" + Guid.NewGuid().ToString("N")[..6]);
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>Elimina trabajos temporales abandonados (p. ej. tras un cierre inesperado) con más antigüedad que la indicada.</summary>
    public int CleanStaleTemp(TimeSpan olderThan)
    {
        var removed = 0;
        foreach (var d in Directory.EnumerateDirectories(Temp))
        {
            try
            {
                if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(d) < olderThan) continue;
                Directory.Delete(d, true);
                removed++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
        return removed;
    }
}
