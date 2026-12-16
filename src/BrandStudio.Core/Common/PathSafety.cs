namespace BrandStudio.Core.Common;

/// <summary>Protección frente a rutas maliciosas (ZIP Slip, rutas absolutas, dispositivos reservados).</summary>
public static class PathSafety
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>Indica si una ruta relativa (de ZIP o de paquete) es segura para combinarse con un directorio base.</summary>
    public static bool IsSafeRelativePath(string relative)
    {
        if (string.IsNullOrWhiteSpace(relative)) return false;
        if (relative.IndexOf('\0') >= 0) return false;
        var normalized = relative.Replace('\\', '/');
        if (normalized.StartsWith('/') || normalized.Contains(':')) return false;
        foreach (var segment in normalized.Split('/'))
        {
            if (segment is ".." ) return false;
            var stem = segment.Split('.')[0];
            if (ReservedNames.Contains(stem)) return false;
        }
        return true;
    }

    /// <summary>Combina una ruta relativa con un directorio base garantizando que el resultado queda dentro del base.</summary>
    public static string CombineSafe(string baseDirectory, string relative)
    {
        if (!IsSafeRelativePath(relative))
            throw new BrandStudioException(ErrorCode.UnsafeContent, $"Ruta no permitida dentro del paquete: {relative}");
        var baseFull = Path.GetFullPath(baseDirectory);
        if (!baseFull.EndsWith(Path.DirectorySeparatorChar)) baseFull += Path.DirectorySeparatorChar;
        var full = Path.GetFullPath(Path.Combine(baseFull, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!full.StartsWith(baseFull, StringComparison.OrdinalIgnoreCase))
            throw new BrandStudioException(ErrorCode.UnsafeContent, $"Ruta fuera del directorio permitido: {relative}");
        return full;
    }

    /// <summary>Sustituye caracteres no válidos en nombres de archivo.</summary>
    /// <summary>Indica si <paramref name="path"/> es <paramref name="root"/> o está dentro de ella (comparando por segmentos completos).</summary>
    public static bool IsUnder(string path, string root)
    {
        var p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var r = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return p.Equals(r, StringComparison.OrdinalIgnoreCase) || p.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public static string SanitizeFileName(string name, char replacement = '_')
    {
        if (string.IsNullOrWhiteSpace(name)) return "Informe";
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) ? replacement : c).ToArray();
        var result = new string(chars).Trim('.', ' ');
        if (result.Length == 0) result = "Informe";
        if (ReservedNames.Contains(result.Split('.')[0])) result = "_" + result;
        return result.Length > 150 ? result[..150] : result;
    }

    /// <summary>Devuelve una ruta que no existe añadiendo un sufijo numérico si es necesario.</summary>
    public static string MakeUnique(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path)) return path;
        var dir = Path.GetDirectoryName(path) ?? ".";
        var stem = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 2; i < 10000; i++)
        {
            var candidate = Path.Combine(dir, $"{stem} ({i}){ext}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate)) return candidate;
        }
        throw new BrandStudioException(ErrorCode.OutputExists, "No se pudo generar un nombre de archivo único.");
    }
}
