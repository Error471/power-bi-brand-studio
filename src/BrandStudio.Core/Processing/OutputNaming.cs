using System.Globalization;
using System.Text.RegularExpressions;
using BrandStudio.Core.Common;

namespace BrandStudio.Core.Processing;

/// <summary>
/// Generación de nombres de archivo de salida a partir de un patrón con marcadores:
/// {informe}, {cliente}, {fecha}, {hora}, {version}, {perfil}.
/// </summary>
public static partial class OutputNaming
{
    public const string DefaultPattern = "{informe}_{cliente}";

    public static readonly IReadOnlyList<(string Token, string Description)> Tokens =
    [
        ("{informe}", "Nombre del informe original"),
        ("{cliente}", "Nombre del cliente"),
        ("{perfil}", "Nombre del perfil"),
        ("{fecha}", "Fecha (aaaa-mm-dd)"),
        ("{hora}", "Hora (hhmm)"),
        ("{version}", "Versión (v1, v2…)"),
    ];

    public static string Build(string pattern, string sourcePath, string client, string profile = "", DateTime? when = null, int version = 1)
    {
        var now = when ?? DateTime.Now;
        var report = Path.GetFileNameWithoutExtension(sourcePath);
        // Si el informe termina en _Original se elimina ese sufijo para el resultado
        report = OriginalSuffix().Replace(report, "");
        var name = (string.IsNullOrWhiteSpace(pattern) ? DefaultPattern : pattern)
            .Replace("{informe}", report, StringComparison.OrdinalIgnoreCase)
            .Replace("{cliente}", Clean(client), StringComparison.OrdinalIgnoreCase)
            .Replace("{perfil}", Clean(profile), StringComparison.OrdinalIgnoreCase)
            .Replace("{fecha}", now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{hora}", now.ToString("HHmm", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{version}", "v" + version.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
        name = Separators().Replace(name, m => m.Value[..1]).Trim('_', '-', ' ', '.');
        if (name.Length == 0) name = report;
        name = PathSafety.SanitizeFileName(name);
        if (name.Length > 150) name = name[..150];
        return name + ".pbix";
    }

    /// <summary>Normaliza un valor para el nombre de archivo; un valor vacío no aporta nada (no se sustituye por un genérico).</summary>
    private static string Clean(string s)
    {
        s = s.Replace(",", "").Replace(";", "").Trim().TrimEnd('.');
        return s.Length == 0 ? "" : PathSafety.SanitizeFileName(s).Replace(' ', '_');
    }

    [GeneratedRegex("[_-]?original$", RegexOptions.IgnoreCase)]
    private static partial Regex OriginalSuffix();

    [GeneratedRegex("([_\\- ])\\1+|_-|-_")]
    private static partial Regex Separators();
}
