using System.IO.Compression;
using System.Text.Json;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Themes;

namespace BrandStudio.Core.Profiles;

/// <summary>
/// Almacén de perfiles en disco: Profiles/&lt;id&gt;/profile.json y Profiles/&lt;id&gt;/logos/*.
/// Exporta e importa paquetes .pbbrand (ZIP con profile.json y logos/), validados antes de usarse.
/// </summary>
public sealed class ProfileStore
{
    public const string PackageExtension = ".pbbrand";
    private const long MaxPackageBytes = 100L * 1024 * 1024;
    private const int MaxEntries = 200;
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".svg", ".bmp", ".webp"];
    private readonly string _root;

    public ProfileStore(string root)
    {
        _root = root;
        Directory.CreateDirectory(root);
    }

    public string Root => _root;

    public List<BrandProfile> LoadAll()
    {
        var list = new List<BrandProfile>();
        foreach (var dir in Directory.EnumerateDirectories(_root))
        {
            var file = Path.Combine(dir, "profile.json");
            if (!File.Exists(file)) continue;
            try { list.Add(LoadFrom(dir)); }
            catch (BrandStudioException) { /* perfil dañado: se ignora en el listado */ }
        }
        return list.OrderBy(p => p.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public BrandProfile? Find(string id) => Directory.Exists(DirOf(id)) ? LoadFrom(DirOf(id)) : null;

    private string DirOf(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || id.Contains(".."))
            throw new BrandStudioException(ErrorCode.InvalidProfile, "Identificador de perfil no válido.");
        return Path.Combine(_root, id);
    }

    private static BrandProfile LoadFrom(string dir)
    {
        var json = File.ReadAllText(Path.Combine(dir, "profile.json"));
        var profile = Parse(json);
        foreach (var logo in profile.Logos)
        {
            var path = Path.Combine(dir, "logos", logo.FileName);
            if (PathSafety.IsSafeRelativePath(logo.FileName) && File.Exists(path)) logo.Data = File.ReadAllBytes(path);
        }
        return profile;
    }

    public static BrandProfile Parse(string json)
    {
        BrandProfile? p;
        try { p = JsonSerializer.Deserialize<BrandProfile>(json, ProfileJson.Options); }
        catch (JsonException ex) { throw new BrandStudioException(ErrorCode.InvalidProfile, "El perfil no es un JSON válido: " + ex.Message, ex); }
        if (p is null) throw new BrandStudioException(ErrorCode.InvalidProfile, "El perfil está vacío.");
        Validate(p);
        return p;
    }

    /// <summary>Valida el contenido del perfil (versión, nombres de archivo, colores, tema).</summary>
    public static void Validate(BrandProfile p)
    {
        if (p.SchemaVersion < 1 || p.SchemaVersion > BrandProfile.CurrentSchemaVersion)
            throw new BrandStudioException(ErrorCode.InvalidProfile, $"Versión de perfil no admitida ({p.SchemaVersion}). Actualice la aplicación.");
        if (string.IsNullOrWhiteSpace(p.ClientName)) throw new BrandStudioException(ErrorCode.InvalidProfile, "El perfil no tiene nombre de cliente.");
        if (string.IsNullOrWhiteSpace(p.Id) || p.Id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || p.Id.Contains("..") || p.Id.Length > 64)
            throw new BrandStudioException(ErrorCode.InvalidProfile, "Identificador de perfil no válido.");
        foreach (var l in p.Logos)
        {
            if (!PathSafety.IsSafeRelativePath(l.FileName) || l.FileName.Contains('/') || l.FileName.Contains('\\'))
                throw new BrandStudioException(ErrorCode.InvalidProfile, $"Nombre de logotipo no válido: {l.FileName}");
            if (!ImageExtensions.Contains(Path.GetExtension(l.FileName).ToLowerInvariant()))
                throw new BrandStudioException(ErrorCode.InvalidProfile, $"Formato de logotipo no admitido: {l.FileName}");
        }
        foreach (var m in p.ColorMappings)
            if (!ColorValue.TryParse(m.Source, out _) || !ColorValue.TryParse(m.Target, out _))
                throw new BrandStudioException(ErrorCode.InvalidProfile, $"Correspondencia de color no válida: {m.Source} → {m.Target}");
        foreach (var c in p.ProtectedColors)
            if (!ColorValue.TryParse(c, out _)) throw new BrandStudioException(ErrorCode.InvalidProfile, $"Color protegido no válido: {c}");
        if (!string.IsNullOrWhiteSpace(p.ThemeJson))
        {
            var theme = ThemeDocument.Parse(p.ThemeJson);
            if (ThemeValidator.Validate(theme).Any(i => i.IsError))
                throw new BrandStudioException(ErrorCode.InvalidProfile, "El tema incluido en el perfil no es válido.");
        }
        foreach (var r in p.TextRules)
            if (r.Find.Length > 500 || r.Replace.Length > 2000) throw new BrandStudioException(ErrorCode.InvalidProfile, "Regla de texto demasiado larga.");
    }

    public void Save(BrandProfile profile)
    {
        Validate(profile);
        profile.ModifiedAt = DateTimeOffset.Now;
        var dir = DirOf(profile.Id);
        var tmp = dir + ".saving";
        BrandingPipeline.TryDelete(tmp);
        Directory.CreateDirectory(Path.Combine(tmp, "logos"));
        foreach (var logo in profile.Logos.Where(l => l.Data != null))
            File.WriteAllBytes(Path.Combine(tmp, "logos", logo.FileName), logo.Data!);
        File.WriteAllText(Path.Combine(tmp, "profile.json"), JsonSerializer.Serialize(profile, ProfileJson.Options));
        // Sustitución atómica de la carpeta del perfil
        var old = dir + ".old";
        BrandingPipeline.TryDelete(old);
        if (Directory.Exists(dir)) Directory.Move(dir, old);
        Directory.Move(tmp, dir);
        BrandingPipeline.TryDelete(old);
    }

    public void Delete(string id) => BrandingPipeline.TryDelete(DirOf(id));

    /// <summary>Añade un logotipo al perfil validando la imagen (formato, tamaño y, para SVG, contenido seguro).</summary>
    public static ProfileLogo AddLogo(BrandProfile profile, string sourceFile, string usage = "Principal")
    {
        var data = File.ReadAllBytes(sourceFile);
        ImageInspector.Inspect(data);
        var ext = Path.GetExtension(sourceFile).ToLowerInvariant();
        if (!ImageExtensions.Contains(ext)) throw new BrandStudioException(ErrorCode.InvalidImage, "Formato de imagen no admitido.");
        var baseName = PathSafety.SanitizeFileName(Path.GetFileNameWithoutExtension(sourceFile));
        var fileName = baseName + ext;
        var n = 2;
        while (profile.Logos.Any(l => string.Equals(l.FileName, fileName, StringComparison.OrdinalIgnoreCase))) fileName = $"{baseName}_{n++}{ext}";
        var logo = new ProfileLogo { Name = Path.GetFileNameWithoutExtension(sourceFile), FileName = fileName, Data = data, Usage = usage };
        profile.Logos.Add(logo);
        profile.PrimaryLogoId ??= logo.Id;
        return logo;
    }

    /// <summary>Exporta el perfil a un paquete .pbbrand autocontenido (incluye las imágenes, sin rutas absolutas).</summary>
    public static void Export(BrandProfile profile, string destination)
    {
        Validate(profile);
        var tmp = destination + ".tmp";
        if (File.Exists(tmp)) File.Delete(tmp);
        using (var fs = new FileStream(tmp, FileMode.CreateNew))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("profile.json", CompressionLevel.Optimal);
            using (var w = new StreamWriter(entry.Open(), new System.Text.UTF8Encoding(false)))
                w.Write(JsonSerializer.Serialize(profile, ProfileJson.Options));
            foreach (var logo in profile.Logos.Where(l => l.Data != null))
            {
                var e = zip.CreateEntry("logos/" + logo.FileName, CompressionLevel.Optimal);
                using var s = e.Open();
                s.Write(logo.Data!);
            }
        }
        File.Move(tmp, destination, true);
    }

    /// <summary>Lee y valida un paquete .pbbrand. No escribe nada en el almacén.</summary>
    public static BrandProfile ReadPackage(string path)
    {
        var fi = new FileInfo(path);
        if (!fi.Exists) throw new BrandStudioException(ErrorCode.FileNotFound, "No se encuentra el paquete de perfil.");
        if (fi.Length > MaxPackageBytes) throw new BrandStudioException(ErrorCode.InvalidProfile, "El paquete de perfil es demasiado grande.");
        try
        {
            using var zip = ZipFile.OpenRead(path);
            if (zip.Entries.Count > MaxEntries) throw new BrandStudioException(ErrorCode.InvalidProfile, "El paquete contiene demasiados archivos.");
            long total = 0;
            foreach (var e in zip.Entries)
            {
                total += e.Length;
                if (total > MaxPackageBytes * 2) throw new BrandStudioException(ErrorCode.UnsafeContent, "El paquete se expande a un tamaño excesivo.");
                if (!PathSafety.IsSafeRelativePath(e.FullName) && !e.FullName.EndsWith('/'))
                    throw new BrandStudioException(ErrorCode.UnsafeContent, $"Ruta no permitida en el paquete: {e.FullName}");
            }
            var pj = zip.GetEntry("profile.json") ?? throw new BrandStudioException(ErrorCode.InvalidProfile, "El paquete no contiene profile.json.");
            if (pj.Length > 5 * 1024 * 1024) throw new BrandStudioException(ErrorCode.InvalidProfile, "profile.json demasiado grande.");
            string json;
            using (var r = new StreamReader(pj.Open())) json = r.ReadToEnd();
            var profile = Parse(json);
            foreach (var logo in profile.Logos)
            {
                var e = zip.GetEntry("logos/" + logo.FileName) ?? throw new BrandStudioException(ErrorCode.InvalidProfile, $"Falta el logotipo {logo.FileName} en el paquete.");
                if (e.Length > 50L * 1024 * 1024) throw new BrandStudioException(ErrorCode.InvalidImage, $"Logotipo demasiado grande: {logo.FileName}");
                using var s = e.Open();
                using var ms = new MemoryStream();
                s.CopyTo(ms);
                logo.Data = ms.ToArray();
                ImageInspector.Inspect(logo.Data); // valida formato y, en SVG, contenido seguro
            }
            return profile;
        }
        catch (InvalidDataException ex)
        {
            throw new BrandStudioException(ErrorCode.InvalidProfile, "El archivo no es un paquete .pbbrand válido.", ex);
        }
    }

    /// <summary>Importa un paquete al almacén. Si ya existe un perfil con el mismo identificador se crea una copia.</summary>
    public BrandProfile Import(string packagePath)
    {
        var p = ReadPackage(packagePath);
        if (Directory.Exists(DirOf(p.Id))) p.Id = Guid.NewGuid().ToString("N");
        Save(p);
        return p;
    }
}
