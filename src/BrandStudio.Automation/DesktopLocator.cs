using System.Diagnostics;
using System.Text.RegularExpressions;
using BrandStudio.Core.Processing;
using Microsoft.Win32;

namespace BrandStudio.Automation;

/// <summary>
/// Detección de Power BI Desktop: versión de Microsoft Store (alias de ejecución y registro de paquetes de la cuenta),
/// instalación tradicional (Program Files / registro de desinstalación) o ruta indicada manualmente.
/// Solo lectura: no modifica el registro ni requiere permisos de administrador.
/// </summary>
public static partial class DesktopLocator
{
    public static DesktopInstallation Detect(string? manualPath = null)
    {
        if (!string.IsNullOrWhiteSpace(manualPath) && File.Exists(manualPath))
            return new DesktopInstallation(DesktopEdition.Manual, manualPath, FileVersion(manualPath), "Ruta configurada manualmente");

        var store = DetectStore();
        if (store != null) return store;
        var traditional = DetectTraditional();
        if (traditional != null) return traditional;
        return new DesktopInstallation(DesktopEdition.NotFound, null, null, "No se ha encontrado Power BI Desktop en este equipo.");
    }

    private static DesktopInstallation? DetectStore()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var alias = Path.Combine(local, "Microsoft", "WindowsApps", "PBIDesktopStore.exe");
        if (!File.Exists(alias)) return null;
        string? version = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
            var names = key?.GetSubKeyNames().Where(n => n.StartsWith("Microsoft.MicrosoftPowerBIDesktop_", StringComparison.OrdinalIgnoreCase)) ?? [];
            version = names.Select(n => StoreVersion().Match(n)).Where(m => m.Success).Select(m => Version.TryParse(m.Groups[1].Value, out var v) ? v : null)
                .OfType<Version>().OrderByDescending(v => v).FirstOrDefault()?.ToString();
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        return new DesktopInstallation(DesktopEdition.Store, alias, version, "Microsoft Store (alias de ejecución PBIDesktopStore.exe)");
    }

    private static DesktopInstallation? DetectTraditional()
    {
        var candidates = new List<string>();
        foreach (var pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetEnvironmentVariable("ProgramW6432") })
            if (!string.IsNullOrEmpty(pf)) candidates.Add(Path.Combine(pf, "Microsoft Power BI Desktop", "bin", "PBIDesktop.exe"));
        try
        {
            foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
            {
                using var un = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (un is null) continue;
                foreach (var sub in un.GetSubKeyNames())
                {
                    using var k = un.OpenSubKey(sub);
                    if (k?.GetValue("DisplayName") is string dn && dn.Contains("Power BI Desktop", StringComparison.OrdinalIgnoreCase)
                        && k.GetValue("InstallLocation") is string loc && loc.Length > 0)
                        candidates.Add(Path.Combine(loc, "bin", "PBIDesktop.exe"));
                }
            }
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
        var exe = candidates.Distinct(StringComparer.OrdinalIgnoreCase).FirstOrDefault(File.Exists);
        return exe is null ? null : new DesktopInstallation(DesktopEdition.Traditional, exe, FileVersion(exe), "Instalación tradicional (MSI/EXE)");
    }

    private static string? FileVersion(string path)
    {
        try { var v = FileVersionInfo.GetVersionInfo(path); return v.ProductVersion ?? v.FileVersion; }
        catch (FileNotFoundException) { return null; }
    }

    [GeneratedRegex(@"^Microsoft\.MicrosoftPowerBIDesktop_(\d+\.\d+\.\d+\.\d+)_", RegexOptions.IgnoreCase)]
    private static partial Regex StoreVersion();
}
