using System.Globalization;
using System.Text;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Themes;

namespace BrandStudio.Core.ColorEngine;

/// <summary>
/// Propone una clasificación semántica a partir del contexto (propiedad, visual, selector, título) y no solo del tono.
/// Un rojo puede ser corporativo o representar un incumplimiento: sin contexto semántico se marca como ambiguo
/// únicamente si aparece en un visual de tipo indicador.
/// </summary>
public static class SemanticClassifier
{
    private static readonly string[] SemanticKeywords =
    [
        "sla", "cumpl", "incumpl", "fuera de plazo", "dentro de plazo", "en plazo", "vencid", "retras", "atrasad",
        "alerta", "aviso", "advert", "warning", "riesgo", "risk", "critic", "crític", "error", "fallo", "fail", "falla",
        "exito", "éxito", "success", "correct", "incorrect", "ok", "ko", "bien", "mal", "positiv", "negativ",
        "semaforo", "semáforo", "estado", "status", "disponib", "availab", "incidenc", "incident", "aprobad", "rechazad",
        "on time", "late", "overdue", "breach", "compliance", "target", "objetivo", "meta", "umbral", "threshold",
        "verde", "rojo", "ambar", "ámbar", "amarillo", "tendencia", "trend", "abandon", "perdid", "kpi", "goal",
        // Encuestas (NPS): detractores, pasivos y promotores suelen llevar colores de estado
        "detractor", "promotor", "pasivo", "nps", "insatisf",
    ];

    private static readonly HashSet<string> SemanticObjects = new(StringComparer.OrdinalIgnoreCase)
    {
        "indicator", "status", "goals", "goal", "trendline", "target", "kpiColor", "conditionalFormatting", "sentiment",
        "positiveColor", "negativeColor", "increase", "decrease", "total", "trend",
    };

    private static readonly HashSet<string> SemanticProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "goodColor", "badColor", "neutralColor", "positiveColor", "negativeColor", "increaseColor", "decreaseColor", "totalColor",
        "targetColor", "trendColor", "statusColor", "minColor", "maxColor", "midColor",
    };

    public static (SemanticClass cls, string reason) Classify(ColorOccurrence occ, string? visualTitle)
    {
        if (occ.InConditionalFormatting)
            return (SemanticClass.Conditional, "Forma parte de una regla de formato condicional.");
        if (occ.Kind == ColorOccurrenceKind.ThemeDefinition && occ.ThemeKey != null)
        {
            var key = occ.ThemeKey.Split('.', '[')[0];
            if (ThemeDocument.SemanticKeys.Contains(key))
                return (SemanticClass.Semantic, $"Color de estado del tema ('{key}').");
        }
        if (SemanticProperties.Contains(occ.PropertyName))
            return (SemanticClass.Semantic, $"La propiedad '{occ.PropertyName}' tiene significado de estado.");
        if (SemanticObjects.Contains(occ.ObjectName))
            return (SemanticClass.Semantic, $"El objeto de formato '{occ.ObjectName}' representa un estado o indicador.");

        var selector = Normalize(occ.SelectorSummary);
        var kw = FindKeyword(selector);
        if (kw != null)
            return (SemanticClass.Semantic, $"La serie o categoría coloreada («{occ.SelectorSummary}») sugiere un estado ('{kw}').");

        var category = occ.Location.Category;
        var title = Normalize(visualTitle);
        var titleKw = FindKeyword(title);
        var color = occ.Color;
        if (color is { } c)
        {
            if (ColorMath.IsNeutral(c)) return (SemanticClass.Neutral, "Color neutro (blanco, negro o gris).");
            var isIndicatorVisual = category is VisualCategory.Kpi or VisualCategory.Gauge;
            var isStatusHue = IsStatusHue(c);
            if (isIndicatorVisual && isStatusHue)
                return (SemanticClass.Ambiguous, "Color de tipo semáforo en un visual indicador: confirme si es corporativo o de estado.");
            if (titleKw != null && isStatusHue && occ.Part == FormatPart.DataColors)
                return (SemanticClass.Ambiguous, $"El título del visual menciona '{titleKw}' y el color tiene un tono de estado: confirme.");
        }
        return (SemanticClass.Corporate, "Color de formato sin indicios de significado de estado.");
    }

    /// <summary>Rojos, verdes y ámbares saturados típicos de semáforos.</summary>
    public static bool IsStatusHue(ColorValue c)
    {
        var lch = ColorMath.ToOkLch(c);
        if (lch.C < 0.08) return false;
        var h = lch.H;
        return h < 40 || h > 345 || (h > 120 && h < 165) || (h > 60 && h < 95);
    }

    private static string? FindKeyword(string text)
    {
        if (string.IsNullOrEmpty(text)) return null;
        foreach (var k in SemanticKeywords)
        {
            var nk = Normalize(k);
            var idx = text.IndexOf(nk, StringComparison.Ordinal);
            if (idx < 0) continue;
            // Palabras cortas (ok, ko, mal...) deben coincidir como palabra completa
            if (nk.Length <= 3)
            {
                var before = idx == 0 || !char.IsLetterOrDigit(text[idx - 1]);
                var after = idx + nk.Length >= text.Length || !char.IsLetterOrDigit(text[idx + nk.Length]);
                if (!(before && after)) continue;
            }
            return k;
        }
        return null;
    }

    public static string Normalize(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var formD = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(formD.Length);
        foreach (var ch in formD)
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
        return sb.ToString();
    }
}
