using BrandStudio.Core.Common;
using BrandStudio.Core.Themes;

namespace BrandStudio.Infrastructure;

public sealed record StoredTheme(string FilePath, string Name, DateTime Modified, int ColorCount);

/// <summary>Biblioteca local de temas JSON de Power BI (carpeta Themes/).</summary>
public sealed class ThemeStore
{
    private readonly string _dir;
    public ThemeStore(AppPaths paths) => _dir = paths.Themes;

    public List<StoredTheme> List()
    {
        var list = new List<StoredTheme>();
        foreach (var f in Directory.EnumerateFiles(_dir, "*.json"))
        {
            try
            {
                var t = ThemeDocument.Load(f);
                list.Add(new StoredTheme(f, t.Name, File.GetLastWriteTime(f), t.DataColors.Count));
            }
            catch (BrandStudioException) { }
        }
        return list.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public string Save(ThemeDocument theme, string? existingPath = null)
    {
        var path = existingPath != null && Path.GetDirectoryName(Path.GetFullPath(existingPath))!.Equals(Path.GetFullPath(_dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
            ? existingPath
            : PathSafety.MakeUnique(Path.Combine(_dir, PathSafety.SanitizeFileName(string.IsNullOrWhiteSpace(theme.Name) ? "Tema" : theme.Name) + ".json"));
        File.WriteAllText(path, theme.ToJson());
        return path;
    }

    public string Import(string file)
    {
        var t = ThemeDocument.Load(file);
        return Save(t);
    }

    public void Delete(string path)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(path))!.Equals(Path.GetFullPath(_dir).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase) && File.Exists(path))
            File.Delete(path);
    }
}
