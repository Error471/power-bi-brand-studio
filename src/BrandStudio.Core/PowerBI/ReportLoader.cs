using System.Text;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI.Pbip;
using BrandStudio.Core.PowerBI.Pbir;
using BrandStudio.Core.PowerBI.Pbix;

namespace BrandStudio.Core.PowerBI;

/// <summary>Informe cargado (copia de trabajo) junto con su contenedor físico.</summary>
public sealed class LoadedReport
{
    public required SourceKind Kind { get; init; }
    /// <summary>Ruta del archivo de trabajo (.pbix o .pbip dentro de la copia aislada).</summary>
    public required string WorkingPath { get; init; }
    public required ReportDocument Document { get; init; }
    public ZipPackage? Package { get; init; }
    public PackageInfo? PackageInfo { get; init; }
    public PbipProject? Project { get; init; }
}

public static class ReportLoader
{
    public static bool IsSupportedInput(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext is ".pbix" or ".pbip";
    }

    /// <summary>Carga y analiza estructuralmente un .pbix o .pbip (no modifica nada en disco).</summary>
    public static LoadedReport Load(string path)
    {
        if (!File.Exists(path)) throw new BrandStudioException(ErrorCode.FileNotFound, "No se encuentra el archivo indicado.");
        var ext = Path.GetExtension(path).ToLowerInvariant();
        var name = Path.GetFileNameWithoutExtension(path);
        return ext switch
        {
            ".pbix" => LoadPbix(path, name),
            ".pbip" => LoadPbip(path, name),
            _ => throw new BrandStudioException(ErrorCode.UnsupportedFormat, "Formato no admitido. Seleccione un archivo .pbix o .pbip."),
        };
    }

    private static LoadedReport LoadPbix(string path, string name)
    {
        try
        {
            using (File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)) { }
        }
        catch (IOException ex)
        {
            throw new BrandStudioException(ErrorCode.FileLocked, "El archivo está bloqueado por otro proceso. Ciérrelo e inténtelo de nuevo.", ex);
        }
        if (ZipPackage.LooksLikeCompoundFile(path))
            throw new BrandStudioException(ErrorCode.EncryptedOrProtected,
                "El informe está cifrado por una etiqueta de confidencialidad con protección. No se puede procesar sin eliminar la protección en Power BI Desktop, y la aplicación no la elude.");
        if (!ZipPackage.LooksLikeZip(path))
            throw new BrandStudioException(ErrorCode.CorruptFile, "El archivo no es un paquete PBIX válido.");
        var pkg = ZipPackage.Open(path);
        var info = PbixInspector.Inspect(pkg);
        var files = new ReportFileSet();
        foreach (var e in pkg.Entries)
        {
            if (!e.Name.StartsWith(PbixParts.ReportPrefix, StringComparison.Ordinal) || e.Name.EndsWith('/')) continue;
            var rel = e.Name[PbixParts.ReportPrefix.Length..];
            var entryName = e.Name;
            files.Register(rel, () => pkg.ReadAllBytes(entryName));
        }
        ReportDocument doc = info.Format switch
        {
            ReportFormat.Pbir => PbirAdapter.Read(files, name, SourceKind.Pbix),
            ReportFormat.PbirLegacy => LegacyLayoutAdapter.Read(files, name, SourceKind.Pbix),
            _ => throw new BrandStudioException(ErrorCode.UnsupportedFormat, "El PBIX no contiene una definición de informe reconocible (ni PBIR ni Layout)."),
        };
        return new LoadedReport { Kind = SourceKind.Pbix, WorkingPath = path, Document = doc, Package = pkg, PackageInfo = info };
    }

    private static LoadedReport LoadPbip(string path, string name)
    {
        var project = PbipProject.Open(path);
        var files = project.CreateFileSet();
        ReportDocument doc;
        if (PbirAdapter.CanRead(files)) doc = PbirAdapter.Read(files, name, SourceKind.Pbip);
        else if (files.Exists("report.json"))
        {
            // PBIP con formato heredado: report.json contiene la estructura equivalente a Layout (UTF-8)
            var legacy = new ReportFileSet();
            foreach (var p in files.Paths)
            {
                var src = p;
                legacy.Register(p == "report.json" ? LegacyLayoutAdapter.LayoutPath : p, () => files.Read(src));
            }
            doc = LegacyLayoutAdapter.Read(legacy, name, SourceKind.Pbip);
            return new LoadedReport { Kind = SourceKind.Pbip, WorkingPath = path, Document = doc, Project = project, PackageInfo = PbipInfo(project, ReportFormat.PbirLegacy) };
        }
        else throw new BrandStudioException(ErrorCode.UnsupportedFormat, "La carpeta del informe no contiene una definición reconocible.");
        return new LoadedReport { Kind = SourceKind.Pbip, WorkingPath = path, Document = doc, Project = project, PackageInfo = PbipInfo(project, ReportFormat.Pbir) };
    }

    private static PackageInfo PbipInfo(PbipProject p, ReportFormat format) => new()
    {
        FileSize = p.EnumerateProjectFiles().Sum(f => new FileInfo(f).Length),
        HasDataModel = p.SemanticModelFolder != null,
        DataModelSize = p.HasDataCache ? new FileInfo(Path.Combine(p.SemanticModelFolder!, ".pbi", "cache.abf")).Length : 0,
        IsThinReport = p.SemanticModelFolder == null,
        ConnectionSummary = p.SemanticModelFolder == null ? "Informe conectado a un modelo remoto"
            : p.HasDataCache ? $"Modelo local ({p.ModelDefinitionKind}) con caché de datos" : $"Modelo local ({p.ModelDefinitionKind}) sin caché de datos (requerirá actualización)",
        Format = format,
    };
}

/// <summary>Escritor de PBIX: genera un paquete nuevo a partir del original y de los cambios del informe.</summary>
public static class PbixWriter
{
    /// <summary>
    /// Escribe el paquete resultante. Si cambia la definición del informe, se omite la parte SecurityBindings
    /// (blob DPAPI que Power BI Desktop invalida ante cambios de definición y regenera al guardar) y su entrada en [Content_Types].xml.
    /// La etiqueta de confidencialidad (docProps/custom.xml) se conserva siempre.
    /// </summary>
    public static PbixWriteResult Write(ZipPackage source, ReportDocument doc, string destination, CancellationToken ct = default)
    {
        doc.Commit();
        var changes = doc.Files.GetEffectiveChanges();
        var replacements = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var additions = new List<KeyValuePair<string, byte[]>>();
        foreach (var (rel, content) in changes)
        {
            var entry = PbixParts.ReportPrefix + rel;
            if (source.Contains(entry)) replacements[entry] = content;
            else additions.Add(new(entry, content));
        }
        var removals = doc.Files.RemovedPaths.Select(r => PbixParts.ReportPrefix + r).ToList();
        var droppedBindings = false;
        if (doc.DefinitionChanged && source.Contains(PbixParts.SecurityBindings))
        {
            removals.Add(PbixParts.SecurityBindings);
            droppedBindings = true;
            if (source.Contains(PbixParts.ContentTypes))
            {
                var ct2 = Encoding.UTF8.GetString(source.ReadAllBytes(PbixParts.ContentTypes, 1 << 20));
                var patched = System.Text.RegularExpressions.Regex.Replace(ct2, "<Override PartName=\"/SecurityBindings\"[^>]*/>", "");
                if (patched != ct2) replacements[PbixParts.ContentTypes] = Encoding.UTF8.GetBytes(patched);
            }
        }
        source.Rewrite(destination, replacements, removals, additions, ct);
        return new PbixWriteResult(replacements.Count, additions.Count, removals.Count, droppedBindings);
    }
}

public sealed record PbixWriteResult(int Replaced, int Added, int Removed, bool SecurityBindingsRemoved);
