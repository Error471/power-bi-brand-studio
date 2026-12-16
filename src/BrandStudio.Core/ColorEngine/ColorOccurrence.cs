using System.Text.Json.Nodes;
using BrandStudio.Core.Domain;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Json;

namespace BrandStudio.Core.ColorEngine;

public enum ColorOccurrenceKind
{
    /// <summary>Literal de expresión Power BI: {"Literal":{"Value":"'#RRGGBB'"}}.</summary>
    ExplicitLiteral,
    /// <summary>Cadena HEX directa (p. ej. estilos de texto de cuadros de texto).</summary>
    PlainHex,
    /// <summary>Referencia a un color del tema (ThemeDataColor), heredado.</summary>
    ThemeReference,
    /// <summary>Color definido en el JSON del tema personalizado.</summary>
    ThemeDefinition,
}

public enum SemanticClass
{
    Corporate,
    Neutral,
    Semantic,
    Conditional,
    Ambiguous,
}

/// <summary>Aparición individual de un color en el informe, con su contexto estructural.</summary>
public sealed class ColorOccurrence
{
    public required string Id { get; init; }
    public required ColorOccurrenceKind Kind { get; init; }
    public required ElementLocation Location { get; init; }
    public required JsonUnit Unit { get; init; }
    /// <summary>Ruta JSON del nodo de valor dentro de la unidad.</summary>
    public required string JsonPath { get; init; }
    public string ObjectName { get; init; } = "";
    public string PropertyName { get; init; } = "";
    public FormatPart Part { get; init; }
    public bool HasSelector { get; init; }
    public string? SelectorSummary { get; init; }
    public bool InConditionalFormatting { get; init; }
    /// <summary>Color efectivo (para referencias de tema: resuelto con el tema actual, si es posible).</summary>
    public ColorValue? Color { get; init; }
    public string RawValue { get; init; } = "";
    public int? ThemeColorId { get; init; }
    public double? ThemePercent { get; init; }
    public SemanticClass Semantic { get; set; }
    public string SemanticReason { get; set; } = "";
    public string? ThemeKey { get; init; }

    /// <summary>Objeto y propiedad que contienen el valor (para aplicar el cambio).</summary>
    internal JsonNode? Container { get; init; }
    internal string? ContainerKey { get; init; }
    internal int ContainerIndex { get; init; } = -1;

    public string PropertyLabel => string.IsNullOrEmpty(ObjectName) ? PropertyName : $"{ObjectName}.{PropertyName}";

    /// <summary>
    /// false si el formato corresponde a una serie cuyo campo ya no está en el visual (se conserva en el archivo pero no se
    /// ve). Estas apariciones no cuentan para las funciones del color ni para su uso por visual.
    /// </summary>
    public bool IsLiveSeries { get; init; } = true;

    /// <summary>Clave estable de la aparición dentro del informe (archivo y ruta JSON), para asignarle un color concreto.</summary>
    public string StableKey => $"{Unit.FilePath}|{JsonPath}";

    /// <summary>Ruta JSON que cambia al sustituir una referencia al tema por un color fijo (la expresión que la contiene).</summary>
    internal string? ReplacePath { get; init; }

    /// <summary>true si la aparición es una referencia al tema que puede sustituirse por un color fijo.</summary>
    public bool CanReplaceThemeReference => Kind == ColorOccurrenceKind.ThemeReference && Container is JsonObject && ReplacePath != null;

    /// <summary>
    /// Campo de la serie que colorea el formato: «Tabla.Columna» para un valor de categoría o leyenda, o
    /// <see cref="MeasureSeriesField"/> para una medida. null si el formato no es de una serie concreta.
    /// </summary>
    public string? SeriesField { get; init; }
    /// <summary>Valor de la serie (valor de la categoría o leyenda, o la referencia de la medida).</summary>
    public string? SeriesValue { get; init; }
    /// <summary>Posición de la medida en los campos del visual (orden de la leyenda); -1 si no es una medida.</summary>
    public int SeriesOrder { get; init; } = -1;
    public const string MeasureSeriesField = "#medidas";

    /// <summary>
    /// Fondo de un botón o forma sin datos que cubre toda la página: la capa translúcida que se muestra detrás de las
    /// tablas de detalle. Se bloquea por defecto.
    /// </summary>
    public bool IsOverlayBackground { get; init; }
    /// <summary>El visual tiene los colores bloqueados en el propio informe (anotación <see cref="VisualInfo.ColorLockAnnotation"/>).</summary>
    public bool IsInLockedVisual { get; init; }
    /// <summary>Elemento bloqueado (capa translúcida o visual con colores bloqueados).</summary>
    public bool IsLocked => IsOverlayBackground || IsInLockedVisual;
    /// <summary>Color del tema al que se refiere una referencia antes de aplicar el porcentaje (aclarado u oscurecido).</summary>
    public ColorValue? ThemeBaseColor { get; init; }

    /// <summary>Objeto «expr» que contiene el valor (literal o referencia al tema).</summary>
    private JsonObject? ExprOwner => Kind switch
    {
        ColorOccurrenceKind.ExplicitLiteral when Container is JsonObject lit && lit.Parent is JsonObject owner && ReferenceEquals(owner["Literal"], lit) => owner,
        ColorOccurrenceKind.ThemeReference when Container is JsonObject expr && expr.ContainsKey("ThemeDataColor") => expr,
        _ => null,
    };

    /// <summary>true si el valor puede pasar a ser una referencia a un color del tema (literal o referencia de un visual).</summary>
    public bool CanUseThemeColor => ExprOwner != null;

    /// <summary>Ruta JSON del objeto «expr» (la que cambia al convertir el valor en una referencia al tema).</summary>
    internal string? ExprOwnerPath => ExprOwner?.GetPath();

    /// <summary>
    /// Convierte el valor en una referencia a un color del tema con aclarado/oscurecido (Percent), como hace el selector de
    /// colores de Power BI: el color sigue al tema si este cambia.
    /// </summary>
    internal bool ApplyThemeColor(int colorId, double percent)
    {
        if (ExprOwner is not { } expr) return false;
        expr.Remove("Literal");
        expr.Remove("ThemeDataColor");
        expr["ThemeDataColor"] = new JsonObject { ["ColorId"] = colorId, ["Percent"] = percent };
        Unit.MarkDirty();
        return true;
    }

    /// <summary>Aplica un nuevo color preservando el formato del valor original.</summary>
    internal bool Apply(ColorValue newColor)
    {
        switch (Kind)
        {
            case ColorOccurrenceKind.ExplicitLiteral when Container is JsonObject lit:
            {
                var raw = lit["Value"]?.GetValue<string>() ?? "";
                if (!PbiExpr.TryDecodeStringLiteral(raw, out var oldHex)) return false;
                lit["Value"] = PbiExpr.EncodeStringLiteral(newColor.FormatLike(oldHex));
                Unit.MarkDirty();
                return true;
            }
            case ColorOccurrenceKind.PlainHex or ColorOccurrenceKind.ThemeDefinition:
            {
                if (Container is JsonObject o && ContainerKey != null)
                {
                    var old = o[ContainerKey]?.GetValue<string>() ?? "";
                    o[ContainerKey] = newColor.FormatLike(old);
                }
                else if (Container is JsonArray a && ContainerIndex >= 0)
                {
                    var old = a[ContainerIndex]?.GetValue<string>() ?? "";
                    a[ContainerIndex] = newColor.FormatLike(old);
                }
                else return false;
                Unit.MarkDirty();
                return true;
            }
            case ColorOccurrenceKind.ThemeReference when Container is JsonObject expr && expr.ContainsKey("ThemeDataColor"):
            {
                // { "ThemeDataColor": { … } } → { "Literal": { "Value": "'#RRGGBB'" } }: el visual deja de depender del tema
                expr.Remove("ThemeDataColor");
                expr["Literal"] = new JsonObject { ["Value"] = PbiExpr.EncodeStringLiteral(newColor.Hex) };
                Unit.MarkDirty();
                return true;
            }
            default:
                return false;
        }
    }
}
