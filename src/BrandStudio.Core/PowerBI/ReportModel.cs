using System.Text.Json.Nodes;
using BrandStudio.Core.PowerBI.Json;

namespace BrandStudio.Core.PowerBI;

public enum ReportFormat
{
    Unknown,
    /// <summary>Enhanced Report Format: carpeta definition/ con un JSON por página y visual.</summary>
    Pbir,
    /// <summary>Formato heredado: archivo Layout (UTF-16) con configuración de visuales como cadenas JSON.</summary>
    PbirLegacy,
}

public enum SourceKind { Pbix, Pbip }

public enum PageKind { Normal, Tooltip, Drillthrough }

public sealed class PagePosition
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Z { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
}

public sealed class PageInfo
{
    public required string Id { get; init; }
    public required string DisplayName { get; set; }
    public int Order { get; init; }
    public bool IsHidden { get; init; }
    public PageKind Kind { get; init; }
    public double Width { get; init; }
    public double Height { get; init; }
    /// <summary>Objetos de formato de la página (fondo, papel tapiz...).</summary>
    public JsonObject? Objects { get; init; }
    public required JsonUnit Unit { get; init; }
    /// <summary>Nodo que contiene el nombre visible (para sustituciones opcionales de texto).</summary>
    public required JsonObject DisplayNameOwner { get; init; }
    public List<VisualInfo> Visuals { get; } = [];
    public bool HasMobileLayout { get; set; }
}

public sealed class VisualInfo
{
    public required string Id { get; init; }
    public required string PageId { get; init; }
    public required string VisualType { get; init; }
    public bool IsGroup { get; init; }
    public bool IsHidden { get; init; }
    public bool IsCustomVisual { get; init; }
    public string? ParentGroup { get; init; }
    public string? Title { get; init; }
    public PagePosition Position { get; init; } = new();
    /// <summary>Raíz del contenedor del visual (visual.json en PBIR o config en PBIR-Legacy).</summary>
    public required JsonObject Root { get; init; }
    /// <summary>Objetos de formato del visual (objects).</summary>
    public JsonObject? Objects { get; init; }
    /// <summary>Objetos del contenedor (visualContainerObjects / vcObjects): título, fondo, borde, sombra...</summary>
    public JsonObject? ContainerObjects { get; init; }
    /// <summary>Nodo de posición (position en PBIR, layouts[0].position en Legacy) para ajustes de logotipo.</summary>
    public JsonObject? PositionNode { get; init; }
    public required JsonUnit Unit { get; init; }
    public string DisplayLabel => string.IsNullOrWhiteSpace(Title) ? $"{VisualTypeCatalog.GetDisplayName(VisualType)} · {Id[..Math.Min(8, Id.Length)]}" : Title!;

    /// <summary>
    /// Anotación de PBIR («annotations» del visual, documentada en el esquema visualContainer) con la que Power BI Brand Studio
    /// marca un visual cuyos colores no deben cambiar. Power BI Desktop la conserva al guardar y no afecta a su aspecto.
    /// </summary>
    public const string ColorLockAnnotation = "PowerBIBrandStudio.ColorLock";

    /// <summary>true si el visual está marcado en el informe con los colores bloqueados.</summary>
    public bool IsColorLocked => Root["annotations"] is JsonArray a && a.OfType<JsonObject>().Any(x =>
        x["name"] is JsonValue n && n.TryGetValue<string>(out var name) && name == ColorLockAnnotation
        && !(x["value"] is JsonValue v && v.TryGetValue<string>(out var val) && val.Equals("false", StringComparison.OrdinalIgnoreCase)));

    /// <summary>Solo los visuales PBIR (visual.json) admiten anotaciones propias.</summary>
    public bool SupportsAnnotations => Root["visual"] is JsonObject || Root["visualGroup"] is JsonObject;
}

public sealed class ResourceItem
{
    public required string Name { get; init; }
    /// <summary>Ruta relativa en el conjunto de archivos (StaticResources/RegisteredResources/...).</summary>
    public required string FilePath { get; init; }
    public required string Type { get; init; }
    public required string PackageName { get; init; }
    public bool IsImage => Type.Equals("Image", StringComparison.OrdinalIgnoreCase) || Type == "100";
    public bool IsCustomTheme => Type.Equals("CustomTheme", StringComparison.OrdinalIgnoreCase) || Type == "202";
}

public sealed class ThemeReference
{
    public string? BaseThemeName { get; init; }
    public string? CustomThemeName { get; init; }
    /// <summary>Ruta relativa del recurso del tema personalizado (si existe en el informe).</summary>
    public string? CustomThemePath { get; init; }
    public string? BaseThemePath { get; init; }
}

/// <summary>Documento de informe analizado de forma estructural.</summary>
public sealed class ReportDocument
{
    public required string Name { get; init; }
    public required ReportFormat Format { get; init; }
    public required SourceKind Source { get; init; }
    public string? FormatVersion { get; init; }
    public required ReportFileSet Files { get; init; }
    public required JsonUnit ReportUnit { get; init; }
    public List<PageInfo> Pages { get; } = [];
    public List<ResourceItem> Resources { get; } = [];
    public ThemeReference Theme { get; set; } = new();
    public List<string> PublicCustomVisuals { get; } = [];
    public List<JsonUnit> AllUnits { get; } = [];
    public List<string> Warnings { get; } = [];
    public int BookmarkCount { get; set; }
    /// <summary>Objetos de nivel de informe (p. ej. panel de filtros: outspacePane).</summary>
    public JsonObject? ReportObjects { get; init; }

    /// <summary>Etiqueta usada en los mensajes para identificar el lugar donde vive un visual.</summary>
    public string DescribeVisual(VisualInfo v)
    {
        var page = Pages.FirstOrDefault(p => p.Id == v.PageId);
        return $"{page?.DisplayName ?? v.PageId} › {v.DisplayLabel}";
    }

    public IEnumerable<VisualInfo> AllVisuals => Pages.SelectMany(p => p.Visuals);

    /// <summary>Vuelca al conjunto de archivos todas las unidades JSON modificadas.</summary>
    public void Commit()
    {
        // Primero las unidades incrustadas (de más profunda a menos), luego los archivos.
        foreach (var unit in AllUnits.Where(u => u.Parent != null && u.Dirty))
        {
            unit.Owner![unit.OwnerProperty!] = JsonText.Serialize(unit.Root, false);
            unit.Parent!.MarkDirty();
            unit.ClearDirty();
        }
        foreach (var unit in AllUnits.Where(u => u.Parent == null && u.Dirty))
        {
            var text = JsonText.Serialize(unit.Root, unit.Indented);
            Files.Write(unit.FilePath, JsonText.Encode(text, unit.Utf16, unit.HasBom));
            unit.ClearDirty();
        }
    }

    /// <summary>Indica si se ha modificado algún archivo de definición (no solo recursos).</summary>
    public bool DefinitionChanged =>
        Files.GetEffectiveChanges().Keys.Any(k => !k.StartsWith("StaticResources/", StringComparison.OrdinalIgnoreCase))
        || Files.AddedPaths.Any(k => !k.StartsWith("StaticResources/", StringComparison.OrdinalIgnoreCase));
}
