using System.Text.Json.Nodes;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Json;
using BrandStudio.Core.PowerBI.Pbix;
using BrandStudio.Core.Processing;

namespace BrandStudio.Core.Validation;

public enum CheckStatus { Passed, Warning, Failed, Skipped }

public sealed record ValidationCheck(string Area, string Name, CheckStatus Status, string Detail)
{
    public string StatusLabel => Status switch
    {
        CheckStatus.Passed => "Correcto",
        CheckStatus.Warning => "Advertencia",
        CheckStatus.Failed => "Error",
        _ => "No ejecutado",
    };
}

/// <summary>Diferencia detectada entre la definición original y la modificada.</summary>
public sealed record JsonDifference(string FileKey, string Path, string Kind, string? Before, string? After, bool Authorized);

public sealed class ModificationReport
{
    public List<JsonDifference> Differences { get; } = [];
    public List<string> UnauthorizedFiles { get; } = [];
    public IEnumerable<JsonDifference> Unauthorized => Differences.Where(d => !d.Authorized);
    public bool HasUnauthorized => UnauthorizedFiles.Count > 0 || Differences.Any(d => !d.Authorized);
}

/// <summary>
/// Verifica que únicamente se modificaron las rutas autorizadas por el plan comparando
/// semánticamente (JSON a JSON, incluidas las cadenas JSON incrustadas) la definición original y la modificada.
/// </summary>
public static class ModificationValidator
{
    private const int MaxDifferences = 20000;

    public static ModificationReport Compare(ReportFileSet files, IReadOnlyCollection<AuthorizedChange> authorized, CancellationToken ct = default)
    {
        var report = new ModificationReport();
        bool IsAuth(string key, string path) => authorized.Any(a => a.Covers(key, path));

        foreach (var (path, content) in files.GetEffectiveChanges())
        {
            ct.ThrowIfCancellationRequested();
            var isNew = files.AddedPaths.Contains(path);
            if (isNew || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && path != "Layout")
            {
                // Archivos binarios o nuevos: deben estar autorizados como archivo completo
                if (!IsAuth(path, "")) report.UnauthorizedFiles.Add(path);
                else report.Differences.Add(new JsonDifference(path, "", isNew ? "Archivo añadido" : "Archivo sustituido", null, null, true));
                continue;
            }
            if (IsAuth(path, ""))
            {
                report.Differences.Add(new JsonDifference(path, "", "Archivo modificado", null, null, true));
                continue;
            }
            JsonNode? before, after;
            try
            {
                before = JsonText.Parse(JsonText.Decode(files.ReadOriginal(path)).text, path);
                after = JsonText.Parse(JsonText.Decode(content).text, path);
            }
            catch (BrandStudioException)
            {
                report.UnauthorizedFiles.Add(path);
                continue;
            }
            Diff(path, before, after, report, IsAuth, ct);
        }
        foreach (var removed in files.RemovedPaths)
            if (!IsAuth(removed, "")) report.UnauthorizedFiles.Add(removed);
        return report;
    }

    private static void Diff(string fileKey, JsonNode? a, JsonNode? b, ModificationReport report, Func<string, string, bool> isAuth, CancellationToken ct)
    {
        if (report.Differences.Count > MaxDifferences) return;
        if (a is null && b is null) return;
        var path = (b ?? a)!.GetPath();
        if (a is null || b is null || a.GetValueKind() != b.GetValueKind())
        {
            // Una cadena JSON incrustada que cambia de tipo no es esperable
            Add(fileKey, path, a is null ? "Añadido" : b is null ? "Eliminado" : "Tipo modificado", a, b, report, isAuth);
            return;
        }
        switch (a)
        {
            case JsonObject oa:
                var ob = (JsonObject)b;
                foreach (var (k, va) in oa)
                {
                    if (!ob.TryGetPropertyValue(k, out var vb))
                        Add(fileKey, va?.GetPath() ?? ChildPath(oa, k), "Eliminado", va, null, report, isAuth);
                    else Diff(fileKey, va, vb, report, isAuth, ct);
                }
                foreach (var (k, vb) in ob)
                    if (!oa.ContainsKey(k)) Add(fileKey, vb?.GetPath() ?? ChildPath(ob, k), "Añadido", null, vb, report, isAuth);
                break;
            case JsonArray aa:
                var ab = (JsonArray)b;
                if (aa.Count != ab.Count)
                {
                    // Los cambios de longitud de una colección se evalúan sobre la colección completa
                    Add(fileKey, path, "Colección modificada", a, b, report, isAuth);
                    return;
                }
                for (var i = 0; i < aa.Count; i++) Diff(fileKey, aa[i], ab[i], report, isAuth, ct);
                break;
            default:
                var ja = a.ToJsonString();
                var jb = b.ToJsonString();
                if (ja == jb) return;
                // Cadena con JSON incrustado (formato heredado): comparar su contenido
                if (a.GetValueKind() == System.Text.Json.JsonValueKind.String && TryParseEmbedded(a.GetValue<string>(), out var ea) && TryParseEmbedded(b.GetValue<string>(), out var eb))
                {
                    Diff($"{fileKey}#{path}", ea, eb, report, isAuth, ct);
                    return;
                }
                Add(fileKey, path, "Valor modificado", a, b, report, isAuth);
                break;
        }
    }

    private static string ChildPath(JsonObject parent, string key) => parent.GetPath() + "." + key;

    private static bool TryParseEmbedded(string s, out JsonNode? node)
    {
        node = null;
        var t = s.TrimStart();
        if (t.Length < 2 || (t[0] != '{' && t[0] != '[')) return false;
        try { node = JsonNode.Parse(s); return node != null; }
        catch (System.Text.Json.JsonException) { return false; }
    }

    private static void Add(string fileKey, string path, string kind, JsonNode? a, JsonNode? b, ModificationReport report, Func<string, string, bool> isAuth)
    {
        static string? Short(JsonNode? n)
        {
            if (n is null) return null;
            var s = n.ToJsonString();
            return s.Length > 160 ? s[..157] + "…" : s;
        }
        report.Differences.Add(new JsonDifference(fileKey, path, kind, Short(a), Short(b), isAuth(fileKey, path)));
    }

    /// <summary>Validación estructural del conjunto de archivos del informe modificado.</summary>
    public static List<ValidationCheck> ValidateStructure(ReportDocument doc, IEnumerable<string> allFiles)
    {
        var checks = new List<ValidationCheck>();
        var names = allFiles.ToHashSet(StringComparer.Ordinal);
        // JSON válidos
        var invalid = new List<string>();
        foreach (var (path, content) in doc.Files.GetEffectiveChanges())
        {
            if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && path != "Layout") continue;
            try { JsonText.Parse(JsonText.Decode(content).text, path); }
            catch (BrandStudioException) { invalid.Add(path); }
        }
        checks.Add(new("Estructura", "JSON modificados válidos", invalid.Count == 0 ? CheckStatus.Passed : CheckStatus.Failed,
            invalid.Count == 0 ? "Todos los archivos JSON modificados se analizan correctamente." : "JSON no válido: " + string.Join(", ", invalid)));

        // Identificadores duplicados
        var dupPages = doc.Pages.GroupBy(p => p.Id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        var dupVisuals = doc.Pages.SelectMany(p => p.Visuals.GroupBy(v => v.Id).Where(g => g.Count() > 1).Select(g => $"{p.DisplayName}/{g.Key}")).ToList();
        checks.Add(new("Estructura", "Identificadores únicos", dupPages.Count + dupVisuals.Count == 0 ? CheckStatus.Passed : CheckStatus.Failed,
            dupPages.Count + dupVisuals.Count == 0 ? $"{doc.Pages.Count} páginas y {doc.AllVisuals.Count()} visuales con identificadores únicos." : "Duplicados: " + string.Join(", ", dupPages.Concat(dupVisuals))));

        // Recursos referenciados existentes
        var missing = new List<string>();
        foreach (var unit in doc.AllUnits)
            foreach (var (node, _) in ImageEngine.ImageAnalyzer.FindItems(unit.Root))
            {
                var item = node["ItemName"]?.GetValue<string>();
                var pkgName = node["PackageName"]?.GetValue<string>();
                if (item is null) continue;
                var res = doc.Resources.FirstOrDefault(r => r.Name == item && (pkgName is null || r.PackageName == pkgName));
                var exists = res != null ? doc.Files.Exists(res.FilePath) : doc.Files.Exists($"StaticResources/{pkgName}/{item}");
                if (!exists && !missing.Contains(item)) missing.Add(item);
            }
        checks.Add(new("Estructura", "Recursos referenciados", missing.Count == 0 ? CheckStatus.Passed : CheckStatus.Failed,
            missing.Count == 0 ? "Todas las imágenes referenciadas existen en el paquete de recursos." : "Recursos inexistentes: " + string.Join(", ", missing)));

        // Archivos nuevos registrados
        var unregistered = doc.Files.AddedPaths.Where(p => p.StartsWith("StaticResources/", StringComparison.Ordinal))
            .Where(p => !ResourceRegistered(doc, p)).ToList();
        checks.Add(new("Estructura", "Recursos nuevos registrados", unregistered.Count == 0 ? CheckStatus.Passed : CheckStatus.Failed,
            unregistered.Count == 0 ? $"{doc.Files.AddedPaths.Count} recurso(s) nuevo(s) registrado(s)." : "Sin registrar: " + string.Join(", ", unregistered)));
        _ = names;
        return checks;
    }

    private static bool ResourceRegistered(ReportDocument doc, string path)
    {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var text = doc.ReportUnit.Root.ToJsonString();
        return text.Contains("\"" + name + "\"", StringComparison.Ordinal);
    }

    /// <summary>Compara los hashes de las partes protegidas (modelo, consultas, conexiones) entre dos PBIX.</summary>
    public static ValidationCheck CompareProtectedParts(Dictionary<string, string> original, Dictionary<string, string> result)
    {
        var changed = new List<string>();
        foreach (var (part, hash) in original)
        {
            if (!result.TryGetValue(part, out var h)) changed.Add(part + " (falta)");
            else if (h != hash) changed.Add(part);
        }
        foreach (var part in result.Keys.Except(original.Keys)) changed.Add(part + " (nueva)");
        return changed.Count == 0
            ? new ValidationCheck("Modelo", "Modelo semántico y datos importados", CheckStatus.Passed,
                $"{original.Count} parte(s) protegida(s) idénticas byte a byte (SHA-256): {string.Join(", ", original.Keys)}.")
            : new ValidationCheck("Modelo", "Modelo semántico y datos importados", CheckStatus.Failed, "Partes protegidas con diferencias: " + string.Join(", ", changed));
    }

    /// <summary>Comprueba la estructura básica del PBIX escrito: ZIP legible, CRC de todas las entradas y definición analizable.</summary>
    public static List<ValidationCheck> ValidateOutputPackage(string pbixPath, Dictionary<string, string> originalProtected, CancellationToken ct = default)
    {
        var checks = new List<ValidationCheck>();
        var fi = new FileInfo(pbixPath);
        if (!fi.Exists || fi.Length == 0)
        {
            checks.Add(new("Archivo", "Archivo generado", CheckStatus.Failed, "El archivo no existe o está vacío."));
            return checks;
        }
        checks.Add(new("Archivo", "Archivo generado", CheckStatus.Passed, $"{fi.Length:N0} bytes."));
        var pkg = ZipPackage.Open(pbixPath);
        var bad = pkg.VerifyCrc(ct);
        checks.Add(new("Archivo", "Integridad del paquete (CRC)", bad.Count == 0 ? CheckStatus.Passed : CheckStatus.Failed,
            bad.Count == 0 ? $"{pkg.Entries.Count} entradas verificadas." : "Entradas dañadas: " + string.Join(", ", bad)));
        checks.Add(CompareProtectedParts(originalProtected, PbixInspector.HashProtectedParts(pkg, ct)));
        return checks;
    }
}
