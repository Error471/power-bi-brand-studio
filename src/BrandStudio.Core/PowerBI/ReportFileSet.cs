using BrandStudio.Core.Common;

namespace BrandStudio.Core.PowerBI;

/// <summary>
/// Conjunto de archivos que componen la definición de un informe, con rutas relativas a la carpeta del informe
/// usando '/' (p. ej. "definition/report.json", "StaticResources/RegisteredResources/logo.png", "Layout").
/// Es común a los PBIX (partes bajo "Report/") y a los PBIP (carpeta "*.Report"). Carga perezosa y registro de cambios.
/// </summary>
public sealed class ReportFileSet
{
    private readonly Dictionary<string, Func<byte[]>> _loaders = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _original = new(StringComparer.Ordinal);
    private readonly Dictionary<string, byte[]> _modified = new(StringComparer.Ordinal);
    private readonly List<string> _added = [];
    private readonly HashSet<string> _removed = new(StringComparer.Ordinal);

    public IEnumerable<string> Paths => _loaders.Keys.Concat(_added).Where(p => !_removed.Contains(p));
    public IReadOnlyCollection<string> ModifiedPaths => _modified.Keys.Where(k => !_added.Contains(k)).ToList();
    public IReadOnlyList<string> AddedPaths => _added;
    public IReadOnlyCollection<string> RemovedPaths => _removed;
    public bool HasChanges => _modified.Count > 0 || _removed.Count > 0;

    public void Register(string path, Func<byte[]> loader) => _loaders[path] = loader;

    public bool Exists(string path) => !_removed.Contains(path) && (_loaders.ContainsKey(path) || _added.Contains(path));

    public byte[] Read(string path)
    {
        if (_modified.TryGetValue(path, out var m)) return m;
        return ReadOriginal(path);
    }

    public byte[] ReadOriginal(string path)
    {
        if (_original.TryGetValue(path, out var o)) return o;
        if (!_loaders.TryGetValue(path, out var loader))
            throw new BrandStudioException(ErrorCode.CorruptFile, $"No existe el archivo {path} en la definición del informe.");
        var data = loader();
        _original[path] = data;
        return data;
    }

    public void Write(string path, byte[] content)
    {
        if (!PathSafety.IsSafeRelativePath(path)) throw new BrandStudioException(ErrorCode.UnsafeContent, $"Ruta no válida: {path}");
        if (!_loaders.ContainsKey(path) && !_added.Contains(path)) _added.Add(path);
        _modified[path] = content;
        _removed.Remove(path);
    }

    public void Remove(string path) => _removed.Add(path);

    public bool IsModified(string path) => _modified.ContainsKey(path);

    /// <summary>Indica si el archivo modificado difiere realmente del original.</summary>
    public bool IsEffectivelyModified(string path) =>
        _modified.TryGetValue(path, out var m) && (_added.Contains(path) || !m.AsSpan().SequenceEqual(ReadOriginal(path)));

    public IReadOnlyDictionary<string, byte[]> GetEffectiveChanges()
    {
        var result = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (k, v) in _modified)
            if (IsEffectivelyModified(k)) result[k] = v;
        return result;
    }

    /// <summary>Descarta todas las modificaciones (vuelve al estado original).</summary>
    public void Reset()
    {
        _modified.Clear();
        _added.Clear();
        _removed.Clear();
    }
}
