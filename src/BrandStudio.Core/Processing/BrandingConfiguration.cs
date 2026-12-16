using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.TextEngine;

namespace BrandStudio.Core.Processing;

public enum ColorMethod { Direct, CorporatePalette, FromLogo }

public sealed class ColorMapping
{
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string? Note { get; set; }
}

public sealed class VisualKey
{
    public string PageId { get; set; } = "";
    public string VisualId { get; set; } = "";
    public override string ToString() => $"{PageId}/{VisualId}";
}

/// <summary>Selección de páginas, visuales, categorías y propiedades afectadas, y excepciones.</summary>
public sealed class ScopeSelection
{
    public bool IncludeHiddenPages { get; set; } = true;
    public HashSet<string> ExcludedPages { get; set; } = [];
    public HashSet<string> ExcludedVisuals { get; set; } = []; // "pageId/visualId"
    public HashSet<VisualCategory> ExcludedCategories { get; set; } = [];
    public HashSet<FormatPart> ExcludedParts { get; set; } = [];
    public HashSet<string> ExcludedVisualTypes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Propiedades excluidas: "objeto.propiedad" (p. ej. "dataPoint.fill").</summary>
    public HashSet<string> ExcludedProperties { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Visuales completos protegidos (no se modifican en ningún aspecto).</summary>
    public HashSet<string> ProtectedVisuals { get; set; } = [];
    public bool IncludeReportLevelFormatting { get; set; } = true;

    public bool IsPageIncluded(PageInfo page) =>
        !ExcludedPages.Contains(page.Id) && (IncludeHiddenPages || !page.IsHidden);

    public bool IsVisualIncluded(PageInfo page, VisualInfo v) =>
        IsPageIncluded(page) && !ExcludedVisuals.Contains($"{page.Id}/{v.Id}") && !ProtectedVisuals.Contains($"{page.Id}/{v.Id}")
        && !ExcludedVisualTypes.Contains(v.VisualType) && !ExcludedCategories.Contains(VisualTypeCatalog.GetCategory(v.VisualType, v.IsCustomVisual));
}

public sealed class ImageReplacement
{
    /// <summary>Nombre del recurso del informe que se sustituye.</summary>
    public string ResourceName { get; set; } = "";
    /// <summary>Contenido de la imagen nueva (no se serializa en los perfiles: se guarda como recurso del perfil).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? NewImage { get; set; }
    public string? NewImageFileName { get; set; }
    /// <summary>Identificador del logotipo en el perfil (para reutilizar la sustitución).</summary>
    public string? ProfileLogoId { get; set; }
    public LogoPlacementOptions Placement { get; set; } = new();
    /// <summary>Referencias (rutas JSON de ResourcePackageItem) que NO deben actualizarse.</summary>
    public HashSet<string> ExcludedReferences { get; set; } = [];
    public bool Enabled { get; set; } = true;
}

/// <summary>Configuración completa de personalización de un informe (serializable en perfiles).</summary>
public sealed class BrandingConfiguration
{
    public ColorMethod Method { get; set; } = ColorMethod.Direct;
    public List<ColorMapping> ColorMappings { get; set; } = [];
    public bool ApplyColorsToTheme { get; set; } = true;
    public bool ApplyColorsToVisuals { get; set; } = true;
    public bool ProtectSemanticColors { get; set; } = true;
    public bool ProtectConditionalFormatting { get; set; } = true;
    /// <summary>Si es falso, los colores ambiguos se tratan como protegidos hasta que se confirmen.</summary>
    public HashSet<string> ConfirmedCorporateColors { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Colores protegidos explícitamente (HEX).</summary>
    public HashSet<string> ProtectedColors { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Colores que el usuario desprotege explícitamente aunque se clasifiquen como semánticos.</summary>
    public HashSet<string> UnprotectedColors { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Al cambiar el tema, convertir referencias de tema de visuales excluidos y reglas condicionales en colores explícitos equivalentes.</summary>
    public bool FreezeThemeReferencesInProtectedElements { get; set; } = true;
    public ScopeSelection Scope { get; set; } = new();
    public List<ImageReplacement> Images { get; set; } = [];
    public List<TextRule> TextRules { get; set; } = [];
    public bool IncludePageNamesInText { get; set; }
    /// <summary>Coincidencias de texto deseleccionadas (ruta JSON de la aparición).</summary>
    public HashSet<string> DeselectedTextMatches { get; set; } = [];
    /// <summary>Tema JSON a combinar con el tema personalizado del informe (opcional).</summary>
    public string? ThemeOverlayJson { get; set; }
    /// <summary>Correcciones de contraste autorizadas por el usuario (color origen → color corregido).</summary>
    public List<ColorMapping> ContrastFixes { get; set; } = [];
    /// <summary>Operaciones del plan desactivadas manualmente por el usuario (identificadores estables de operación).</summary>
    public HashSet<string> DisabledOperations { get; set; } = [];
    /// <summary>
    /// Color asignado a apariciones concretas (clave <see cref="BrandStudio.Core.ColorEngine.ColorOccurrence.StableKey"/>), con prioridad
    /// sobre las correspondencias por código. Permite, por ejemplo, pintar cada serie de cada visual por separado o sustituir una
    /// referencia al tema por un color fijo. Las protecciones y exclusiones se aplican igual.
    /// </summary>
    public Dictionary<string, string> OccurrenceColorTargets { get; set; } = new(StringComparer.Ordinal);
    /// <summary>Color que se fija en las etiquetas de datos que usan el color automático de Power BI (null: no se tocan).</summary>
    public string? DataLabelColor { get; set; }
    /// <summary>
    /// Color que se fija en los bordes visibles de los visuales que no tienen color propio (y que por tanto usan el color de
    /// primer plano del tema). null: no se tocan.
    /// </summary>
    public string? BorderColor { get; set; }
    /// <summary>
    /// Color que se fija en el texto de los segmentadores sin color propio (el valor del desplegable, p. ej. «Todas», y los
    /// elementos de la lista). null: no se tocan.
    /// </summary>
    public string? SlicerTextColor { get; set; }
    /// <summary>
    /// Color del tema asignado a apariciones concretas (clave estable → índice de color del tema y aclarado/oscurecido), como
    /// el selector de colores de Power BI: el valor sigue al tema. Sirve para pintar series con tonos del principal.
    /// </summary>
    public Dictionary<string, ThemeColorTarget> OccurrenceThemeTargets { get; set; } = new(StringComparer.Ordinal);
    /// <summary>
    /// Conserva los colores bloqueados: la capa translúcida de las tablas de detalle y los visuales marcados con los colores
    /// bloqueados en el informe. Desactivar solo para preparar plantillas.
    /// </summary>
    public bool ProtectLockedElements { get; set; } = true;
    /// <summary>
    /// Si un visual no usa el color principal en sus datos, sus series pintadas con el secundario son las principales del
    /// visual y reciben el principal del cliente (en lugar del secundario). Solo con correspondencias por código y cuando el
    /// principal y el secundario tienen destino.
    /// </summary>
    public bool PromoteMainSeries { get; set; } = true;
    /// <summary>Colores bloqueados que el usuario desbloquea explícitamente (HEX).</summary>
    public HashSet<string> UnlockedColors { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>Visuales («pageId/visualId») que se marcan en el informe generado con los colores bloqueados.</summary>
    public HashSet<string> LockVisualColors { get; set; } = [];

    public BrandingConfiguration Clone()
    {
        var json = System.Text.Json.JsonSerializer.Serialize(this, ProfileJson.Options);
        var c = System.Text.Json.JsonSerializer.Deserialize<BrandingConfiguration>(json, ProfileJson.Options)!;
        for (var i = 0; i < Images.Count && i < c.Images.Count; i++) c.Images[i].NewImage = Images[i].NewImage;
        return c;
    }
}

/// <summary>Color del tema: índice (0 fondo, 1 primer plano, 2… colores de datos) y aclarado (+) u oscurecido (−) entre −1 y 1.</summary>
public sealed record ThemeColorTarget(int ColorId, double Percent)
{
    public override string ToString() => $"Tema[{ColorId}]{(Percent != 0 ? $" {Percent * 100:+0;-0} %" : "")}";
}

public static class ProfileJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
        MaxDepth = 64,
    };
}
