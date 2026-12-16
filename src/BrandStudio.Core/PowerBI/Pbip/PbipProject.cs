using System.Text.Json.Nodes;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI.Json;

namespace BrandStudio.Core.PowerBI.Pbip;

/// <summary>Proyecto Power BI (.pbip) con su carpeta de informe y, opcionalmente, su modelo semántico local.</summary>
public sealed class PbipProject
{
    public required string PbipFile { get; init; }
    public required string RootFolder { get; init; }
    public required string ReportFolder { get; init; }
    public string? SemanticModelFolder { get; init; }
    public string? ByConnection { get; init; }
    public bool HasDataCache => SemanticModelFolder != null && File.Exists(Path.Combine(SemanticModelFolder, ".pbi", "cache.abf"));
    public string ModelDefinitionKind { get; init; } = "";

    public static PbipProject Open(string pbipFile)
    {
        if (!File.Exists(pbipFile)) throw new BrandStudioException(ErrorCode.FileNotFound, "No se encuentra el archivo .pbip.");
        var root = Path.GetDirectoryName(Path.GetFullPath(pbipFile))!;
        var node = JsonText.Parse(File.ReadAllText(pbipFile), Path.GetFileName(pbipFile));
        string? reportRel = null;
        if (node["artifacts"] is JsonArray arts)
            foreach (var a in arts.OfType<JsonObject>())
                reportRel ??= a["report"]?["path"]?.GetValue<string>();
        reportRel ??= Path.GetFileNameWithoutExtension(pbipFile) + ".Report";
        if (!PathSafety.IsSafeRelativePath(reportRel))
            throw new BrandStudioException(ErrorCode.UnsafeContent, "La ruta del informe en el .pbip no es válida.");
        var reportFolder = PathSafety.CombineSafe(root, reportRel);
        if (!Directory.Exists(reportFolder))
            throw new BrandStudioException(ErrorCode.CorruptFile, $"No se encuentra la carpeta del informe ({reportRel}).");

        string? smFolder = null, byConn = null;
        var pbir = Path.Combine(reportFolder, "definition.pbir");
        if (File.Exists(pbir))
        {
            var d = JsonText.Parse(File.ReadAllText(pbir), "definition.pbir");
            var byPath = d["datasetReference"]?["byPath"]?["path"]?.GetValue<string>();
            if (byPath != null)
            {
                var full = Path.GetFullPath(Path.Combine(reportFolder, byPath.Replace('/', Path.DirectorySeparatorChar)));
                // El modelo debe residir dentro de la carpeta del proyecto para poder copiarlo de forma aislada
                if (!PathSafety.IsUnder(full, root))
                    throw new BrandStudioException(ErrorCode.UnsupportedFormat, "El modelo semántico referenciado está fuera de la carpeta del proyecto.");
                smFolder = full;
            }
            byConn = d["datasetReference"]?["byConnection"]?.ToJsonString();
        }
        var kind = "";
        if (smFolder != null)
            kind = Directory.Exists(Path.Combine(smFolder, "definition")) ? "TMDL" : File.Exists(Path.Combine(smFolder, "model.bim")) ? "BIM (TMSL)" : "Desconocido";
        return new PbipProject
        {
            PbipFile = Path.GetFullPath(pbipFile), RootFolder = root, ReportFolder = reportFolder,
            SemanticModelFolder = smFolder, ByConnection = byConn, ModelDefinitionKind = kind,
        };
    }

    /// <summary>Busca archivos .pbip en una carpeta (recursivo, limitado en profundidad).</summary>
    public static List<string> FindProjects(string folder, int maxDepth = 4)
    {
        var result = new List<string>();
        void Walk(string dir, int depth)
        {
            if (depth > maxDepth) return;
            try
            {
                result.AddRange(Directory.EnumerateFiles(dir, "*.pbip"));
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    var n = Path.GetFileName(sub);
                    if (n.StartsWith('.') || n.EndsWith(".Report", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".SemanticModel", StringComparison.OrdinalIgnoreCase)) continue;
                    Walk(sub, depth + 1);
                }
            }
            catch (UnauthorizedAccessException) { }
        }
        Walk(folder, 0);
        return result;
    }

    /// <summary>Archivos que componen el proyecto (para copiar todos los recursos necesarios).</summary>
    public IEnumerable<string> EnumerateProjectFiles()
    {
        yield return PbipFile;
        foreach (var f in Directory.EnumerateFiles(ReportFolder, "*", SearchOption.AllDirectories)) yield return f;
        if (SemanticModelFolder != null && Directory.Exists(SemanticModelFolder))
            foreach (var f in Directory.EnumerateFiles(SemanticModelFolder, "*", SearchOption.AllDirectories)) yield return f;
    }

    /// <summary>Copia el proyecto completo a otra carpeta preservando la estructura relativa.</summary>
    public PbipProject CopyTo(string destinationRoot, CancellationToken ct = default)
    {
        Directory.CreateDirectory(destinationRoot);
        foreach (var file in EnumerateProjectFiles())
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(RootFolder, file);
            var target = PathSafety.CombineSafe(destinationRoot, rel.Replace('\\', '/'));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, overwrite: false);
        }
        return Open(Path.Combine(destinationRoot, Path.GetFileName(PbipFile)));
    }

    /// <summary>Hashes de la definición del modelo y la caché de datos (para verificar que no se alteran).</summary>
    public Dictionary<string, string> HashModel(CancellationToken ct = default)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (SemanticModelFolder == null) return result;
        foreach (var f in Directory.EnumerateFiles(SemanticModelFolder, "*", SearchOption.AllDirectories).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            ct.ThrowIfCancellationRequested();
            var rel = Path.GetRelativePath(SemanticModelFolder, f).Replace('\\', '/');
            // Ajustes locales del editor: Power BI los reescribe libremente y no forman parte del modelo
            if (rel.EndsWith("localSettings.json", StringComparison.OrdinalIgnoreCase) || rel.EndsWith("editorSettings.json", StringComparison.OrdinalIgnoreCase)) continue;
            result[rel] = Hashing.Sha256File(f);
        }
        return result;
    }

    public ReportFileSet CreateFileSet()
    {
        var set = new ReportFileSet();
        foreach (var f in Directory.EnumerateFiles(ReportFolder, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(ReportFolder, f).Replace('\\', '/');
            if (rel.StartsWith(".pbi/", StringComparison.Ordinal)) continue;
            var path = f;
            set.Register(rel, () => File.ReadAllBytes(path));
        }
        return set;
    }

    /// <summary>Escribe en la carpeta del informe los cambios del conjunto de archivos.</summary>
    public void ApplyChanges(ReportFileSet files)
    {
        var legacyReportJson = File.Exists(Path.Combine(ReportFolder, "report.json")) && !File.Exists(Path.Combine(ReportFolder, "Layout"));
        foreach (var (rel0, content) in files.GetEffectiveChanges())
        {
            var rel = legacyReportJson && rel0 == "Layout" ? "report.json" : rel0;
            var target = PathSafety.CombineSafe(ReportFolder, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var tmp = target + ".bstmp";
            File.WriteAllBytes(tmp, content);
            File.Move(tmp, target, overwrite: true);
        }
        foreach (var rel in files.RemovedPaths)
        {
            var target = PathSafety.CombineSafe(ReportFolder, rel);
            if (File.Exists(target)) File.Delete(target);
        }
    }
}
