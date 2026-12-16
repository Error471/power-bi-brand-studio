using BrandStudio.Core.Domain;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Json;
using BrandStudio.Core.Processing;

namespace BrandStudio.Core.ColorEngine;

public enum ContrastResult { Pass, Fail, Indeterminate }

public enum ContrastKind { Text, LargeText, Graphic, SeriesSimilarity, Logo }

public sealed class ContrastIssue
{
    public required ElementLocation Location { get; init; }
    public required ContrastKind Kind { get; init; }
    public required string Element { get; init; }
    public ColorValue? Foreground { get; init; }
    public ColorValue? Background { get; init; }
    public double? Ratio { get; init; }
    public double Required { get; init; }
    public ContrastResult Result { get; init; }
    public string Recommendation { get; init; } = "";
    public ColorValue? Suggested { get; init; }
    /// <summary>Color original (antes de la sustitución) del primer plano, para generar una corrección autorizada.</summary>
    public ColorValue? OriginalForeground { get; init; }
    /// <summary>
    /// Apariciones concretas (claves estables) a las que se aplica la corrección propuesta. Si hay alguna, la corrección se
    /// limita a ellas (p. ej. una serie de un visual) en lugar de sustituir el color en todo el informe.
    /// </summary>
    public IReadOnlyList<string> FixOccurrenceKeys { get; init; } = [];
    public string ResultLabel => Result switch { ContrastResult.Pass => "Cumple", ContrastResult.Fail => "No cumple", _ => "Indeterminado" };
    public string KindLabel => Kind switch
    {
        ContrastKind.Text => "Texto normal (4,5:1)",
        ContrastKind.LargeText => "Texto grande (3:1)",
        ContrastKind.Graphic => "Componente gráfico (3:1)",
        ContrastKind.SeriesSimilarity => "Diferenciación de series",
        ContrastKind.Logo => "Visibilidad de logotipo",
        _ => Kind.ToString(),
    };
}

/// <summary>
/// Analizador de contraste basado en WCAG 2.2 (1.4.3 y 1.4.11). Evalúa los colores efectivos que pueden
/// determinarse estáticamente tras aplicar el plan; cuando dependen de expresiones dinámicas o fondos desconocidos
/// el resultado es «Indeterminado».
/// </summary>
public static class ContrastAnalyzer
{
    private static readonly ColorValue White = new(255, 255, 255, 255);

    private static readonly (string obj, string prop, string label)[] TextProps =
    [
        ("title", "fontColor", "Título"),
        ("subTitle", "fontColor", "Subtítulo"),
        ("labels", "color", "Etiquetas de datos"),
        ("categoryLabels", "color", "Etiqueta de categoría"),
        ("categoryAxis", "labelColor", "Etiquetas del eje X"),
        ("valueAxis", "labelColor", "Etiquetas del eje Y"),
        ("legend", "labelColor", "Leyenda"),
        ("columnHeaders", "fontColor", "Encabezados de columna"),
        ("values", "fontColor", "Valores"),
        ("text", "fontColor", "Texto de botón"),
        ("header", "fontColor", "Encabezado del segmentador"),
        ("items", "fontColor", "Elementos del segmentador"),
        ("calloutValue", "color", "Valor destacado"),
    ];

    public static List<ContrastIssue> Analyze(ReportAnalysis analysis, ChangePlan? plan, BrandingConfiguration? cfg)
    {
        var after = BuildAfterResolver(analysis, plan, cfg);
        var issues = new List<ContrastIssue>();
        var byVisual = analysis.Colors.Where(c => c.Location.VisualId != null)
            .GroupBy(c => c.Location.PageId + "/" + c.Location.VisualId).ToDictionary(g => g.Key, g => g.ToList());
        var byPage = analysis.Colors.Where(c => c.Location.VisualId == null && c.Location.PageId != null)
            .GroupBy(c => c.Location.PageId!).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var page in analysis.Document.Pages)
        {
            var pageBg = ResolveBackground(byPage.GetValueOrDefault(page.Id), after, "background", White, out var pageBgKnown);
            foreach (var v in page.Visuals.Where(v => !v.IsGroup && !v.IsHidden))
            {
                if (!byVisual.TryGetValue(page.Id + "/" + v.Id, out var occ)) continue;
                var loc = ElementLocation.ForVisual(page, v);
                var visualBg = ResolveBackground(occ, after, "background", pageBg, out var vbKnown);
                var bgKnown = vbKnown && pageBgKnown;
                foreach (var (obj, prop, label) in TextProps)
                {
                    var fgOcc = occ.FirstOrDefault(o => !o.HasSelector && o.ObjectName == obj && o.PropertyName == prop);
                    if (fgOcc is null) continue;
                    var bg = visualBg;
                    var known = bgKnown;
                    if (obj == "title")
                    {
                        var tbg = occ.FirstOrDefault(o => !o.HasSelector && o.ObjectName == "title" && o.PropertyName == "background");
                        if (tbg != null) { var c = after(tbg); if (c is { } cc) bg = ColorMath.Composite(cc, visualBg); else known = false; }
                    }
                    // Fondo propio del elemento (encabezados, celdas, etiquetas, segmentador)
                    if (LocalBackgrounds.TryGetValue(obj, out var localProps))
                    {
                        var local = occ.FirstOrDefault(o => !o.HasSelector && o.ObjectName == obj && localProps.Contains(o.PropertyName));
                        if (local != null)
                        {
                            var c = after(local);
                            if (c is { } cc && !local.InConditionalFormatting) bg = ColorMath.Composite(cc, visualBg); else known = false;
                        }
                        else if (BackgroundFromStyle(obj, v))
                        {
                            // Sin fondo explícito, el fondo real lo determina el estilo del tema (tablas) o la posición de la etiqueta (sobre la barra)
                            known = false;
                        }
                    }
                    if (obj == "text" && VisualTypeCatalog.GetCategory(v.VisualType, v.IsCustomVisual) == VisualCategory.Button)
                    {
                        var fill = occ.FirstOrDefault(o => !o.HasSelector && o.ObjectName == "fill" && o.PropertyName == "fillColor");
                        if (fill != null) { var c = after(fill); if (c is { } cc) bg = ColorMath.Composite(cc, visualBg); else known = false; }
                    }
                    issues.Add(Evaluate(loc, label, fgOcc, after, bg, known, IsLarge(v, obj) ? ContrastKind.LargeText : ContrastKind.Text));
                }
                // Cuadros de texto: estilos de ejecución (hex directo)
                foreach (var run in occ.Where(o => o.Kind == ColorOccurrenceKind.PlainHex).Take(20))
                    issues.Add(Evaluate(loc, "Cuadro de texto", run, after, visualBg, bgKnown, ContrastKind.Text));

                // Colores de series demasiado parecidos dentro del mismo visual (solo series visibles; los visuales con los
                // colores bloqueados conservan los suyos a propósito)
                var seriesOcc = occ.Where(o => o.ObjectName == "dataPoint" && o.PropertyName == "fill" && !o.InConditionalFormatting && o.IsLiveSeries && !o.IsInLockedVisual)
                    .Select(o => (Occ: o, Color: after(o))).Where(x => x.Color != null).ToList();
                var series = seriesOcc.Select(x => x.Color!.Value).Distinct().ToList();
                for (var i = 0; i < series.Count; i++)
                    for (var j = i + 1; j < series.Count; j++)
                    {
                        var de = ColorMath.DeltaE2000(series[i], series[j]);
                        if (de >= 10) continue;
                        // Propuesta: la segunda serie con el mismo tono y otra luminosidad, distinta de todas las del visual
                        var others = series.Where((_, k) => k != j).ToList();
                        var suggestion = DistinctVariant(series[j], others, 12);
                        var targets = seriesOcc.Where(x => x.Color == series[j]).ToList();
                        issues.Add(new ContrastIssue
                        {
                            Location = loc, Kind = ContrastKind.SeriesSimilarity, Element = "Colores de series",
                            Foreground = series[i], Background = series[j], Ratio = Math.Round(de, 1), Required = 10,
                            Result = ContrastResult.Fail, Suggested = suggestion, OriginalForeground = targets.FirstOrDefault().Occ?.Color,
                            FixOccurrenceKeys = suggestion is null ? [] : targets.Select(x => x.Occ.StableKey).Distinct().ToList(),
                            Recommendation = suggestion is { } s
                                ? $"Las series son difícilmente distinguibles (ΔE2000 = {de:0.0}). Se propone {s.Hex} para la segunda serie de este visual, con el mismo tono."
                                : $"Las series son difícilmente distinguibles (ΔE2000 = {de:0.0}). Utilice colores con mayor diferencia de luminosidad o tono.",
                        });
                    }
            }
        }

        // Paleta del tema: colores consecutivos muy parecidos
        if (analysis.CustomTheme != null)
        {
            var dc = analysis.CustomTheme.DataColors
                .Select(c => MapColor(c, cfg)).Take(8).ToList();
            for (var i = 0; i + 1 < dc.Count; i++)
            {
                var de = ColorMath.DeltaE2000(dc[i], dc[i + 1]);
                if (de < 10)
                {
                    var suggestion = DistinctVariant(dc[i + 1], dc.Where((_, k) => k != i + 1).ToList(), 12);
                    issues.Add(new ContrastIssue
                    {
                        Location = new ElementLocation { Scope = ElementScope.Theme }, Kind = ContrastKind.SeriesSimilarity, Element = $"Tema: dataColors[{i}] y [{i + 1}]",
                        Foreground = dc[i], Background = dc[i + 1], Ratio = Math.Round(de, 1), Required = 10, Result = ContrastResult.Fail,
                        Suggested = suggestion, OriginalForeground = analysis.CustomTheme.DataColors[i + 1],
                        Recommendation = "Dos colores consecutivos de la paleta del tema son muy parecidos: las series adyacentes perderán diferenciación."
                                         + (suggestion is { } s ? $" Se propone {s.Hex} para el segundo." : ""),
                    });
                }
            }
        }
        return issues;
    }

    /// <summary>Evalúa la visibilidad de un logotipo sobre un fondo: contraste del color dominante (componente gráfico 3:1).</summary>
    public static ContrastIssue EvaluateLogo(ElementLocation loc, ColorValue dominant, ColorValue background)
    {
        var ratio = ColorMath.ContrastRatio(dominant, background);
        return new ContrastIssue
        {
            Location = loc, Kind = ContrastKind.Logo, Element = "Logotipo", Foreground = dominant, Background = background,
            Ratio = Math.Round(ratio, 2), Required = 3, Result = ratio >= 3 ? ContrastResult.Pass : ContrastResult.Fail,
            Recommendation = ratio >= 3 ? "El logotipo es visible sobre el fondo." : "El color dominante del logotipo tiene poco contraste con el fondo: considere una versión alternativa (negativa) del logotipo.",
        };
    }

    /// <summary>Propiedades de fondo propias de cada objeto de texto.</summary>
    private static readonly Dictionary<string, string[]> LocalBackgrounds = new()
    {
        ["columnHeaders"] = ["backColor"],
        ["values"] = ["backColorPrimary", "backColor"],
        ["labels"] = ["backgroundColor"],
        ["header"] = ["background"],
        ["items"] = ["background"],
    };

    /// <summary>Objetos cuyo fondo efectivo, sin un color explícito, depende del estilo del tema o de la posición sobre la serie.</summary>
    private static bool BackgroundFromStyle(string obj, VisualInfo v)
    {
        var cat = VisualTypeCatalog.GetCategory(v.VisualType, v.IsCustomVisual);
        return obj switch
        {
            "columnHeaders" or "values" => cat is VisualCategory.Table or VisualCategory.Matrix,
            "labels" => cat is not (VisualCategory.Card or VisualCategory.Kpi),
            _ => false,
        };
    }

    private static bool IsLarge(VisualInfo v, string obj)
    {
        // Sin tamaño de fuente fiable, solo los valores destacados de tarjetas se consideran texto grande
        var cat = VisualTypeCatalog.GetCategory(v.VisualType, v.IsCustomVisual);
        return obj is "labels" or "calloutValue" && cat is VisualCategory.Card or VisualCategory.Kpi;
    }

    private static ContrastIssue Evaluate(ElementLocation loc, string element, ColorOccurrence fgOcc, Func<ColorOccurrence, ColorValue?> after, ColorValue bg, bool bgKnown, ContrastKind kind)
    {
        var required = kind == ContrastKind.Text ? 4.5 : 3.0;
        var fg = after(fgOcc);
        if (fg is null || !bgKnown || fgOcc.InConditionalFormatting)
            return new ContrastIssue
            {
                Location = loc, Kind = kind, Element = element, Foreground = fg, Background = bgKnown ? bg : null, Required = required,
                Result = ContrastResult.Indeterminate, OriginalForeground = fgOcc.Color,
                Recommendation = fgOcc.InConditionalFormatting ? "El color depende de formato condicional o de una expresión: revise el resultado en Power BI Desktop."
                    : "No se puede determinar el color efectivo (depende del tema o de un fondo desconocido).",
            };
        var effective = ColorMath.Composite(fg.Value, bg);
        var ratio = ColorMath.ContrastRatio(effective, bg);
        var pass = ratio >= required;
        ColorValue? suggestion = pass ? null : ColorMath.SuggestAccessible(fg.Value, bg, required);
        return new ContrastIssue
        {
            Location = loc, Kind = kind, Element = element, Foreground = fg, Background = bg, Ratio = Math.Round(ratio, 2), Required = required,
            Result = pass ? ContrastResult.Pass : ContrastResult.Fail, Suggested = suggestion, OriginalForeground = fgOcc.Color,
            Recommendation = pass ? "Contraste suficiente." : $"Contraste insuficiente ({ratio:0.00}:1 < {required:0.#}:1). Se propone {suggestion?.Hex}, que conserva el tono.",
        };
    }

    /// <summary>
    /// Variante del color (mismo tono y croma, otra luminosidad OKLCH) que se distingue al menos <paramref name="minDeltaE"/>
    /// (ΔE2000) de todos los demás; se prueban luminosidades cada vez más alejadas, alternando más oscuro y más claro.
    /// </summary>
    internal static ColorValue? DistinctVariant(ColorValue color, IReadOnlyList<ColorValue> others, double minDeltaE)
    {
        var lch = ColorMath.ToOkLch(color);
        for (var step = 1; step <= 12; step++)
            foreach (var dir in new[] { -1, 1 })
            {
                var l = lch.L + dir * step * 0.04;
                if (l < 0.18 || l > 0.95) continue;
                var c = ColorMath.FromOkLch(lch with { L = l });
                if (others.All(o => ColorMath.DeltaE2000(o, c) >= minDeltaE)) return c;
            }
        return null;
    }

    private static ColorValue ResolveBackground(List<ColorOccurrence>? occ, Func<ColorOccurrence, ColorValue?> after, string obj, ColorValue fallback, out bool known)
    {
        known = true;
        if (occ is null) return fallback;
        var bg = occ.FirstOrDefault(o => !o.HasSelector && o.ObjectName == obj && o.PropertyName == "color");
        if (bg is null) return fallback;
        var c = after(bg);
        if (c is null || bg.InConditionalFormatting) { known = false; return fallback; }
        // Transparencia definida en el mismo objeto (0-100)
        var transparency = 0.0;
        if (bg.Location.Scope != ElementScope.Theme)
        {
            var unitObj = PbiExpr.GetObjectProperty(ObjectsRoot(bg), obj, "transparency");
            if (unitObj != null && PbiExpr.GetNumberLiteral(unitObj) is { } t) transparency = Math.Clamp(t, 0, 100);
            var show = PbiExpr.GetObjectProperty(ObjectsRoot(bg), obj, "show");
            if (show != null && PbiExpr.GetBoolLiteral(show) == false) return fallback;
        }
        var alpha = (byte)Math.Round(c.Value.A * (1 - transparency / 100));
        return ColorMath.Composite(c.Value with { A = alpha }, fallback);
    }

    private static System.Text.Json.Nodes.JsonObject? ObjectsRoot(ColorOccurrence o)
    {
        // Busca el contenedor "objects"/"visualContainerObjects" ascendiendo desde el nodo del color
        var node = Processing.PlanBuilder.Navigate(o.Unit.Root, o.JsonPath);
        while (node != null)
        {
            if (node.Parent is System.Text.Json.Nodes.JsonObject p && (node.GetPropertyName() is "objects" or "visualContainerObjects" or "vcObjects"))
                return node as System.Text.Json.Nodes.JsonObject;
            node = node.Parent;
        }
        return null;
    }

    private static ColorValue MapColor(ColorValue c, BrandingConfiguration? cfg)
    {
        if (cfg is null) return c;
        var map = PlanBuilder.BuildColorMap(cfg);
        return map.TryGetValue(c.Hex, out var t) ? t : c;
    }

    /// <summary>Construye la función que devuelve el color resultante de cada aparición tras aplicar el plan.</summary>
    private static Func<ColorOccurrence, ColorValue?> BuildAfterResolver(ReportAnalysis analysis, ChangePlan? plan, BrandingConfiguration? cfg)
    {
        var planned = new Dictionary<string, ColorValue>(StringComparer.Ordinal);
        if (plan != null)
            foreach (var op in plan.ToApply.Where(o => o.Kind is OperationKind.Color or OperationKind.ThemeColor))
                foreach (var a in op.Authorized)
                    if (ColorValue.TryParse(op.After, out var c)) planned[a.FileKey + "|" + a.Path] = c;
        var themeMap = cfg != null && cfg.ApplyColorsToTheme ? PlanBuilder.BuildColorMap(cfg) : new Dictionary<string, ColorValue>();
        return o =>
        {
            if (planned.TryGetValue(AuthorizedChange.KeyOf(o.Unit) + "|" + o.JsonPath, out var c)) return c;
            // Referencias al tema sustituidas por un color fijo: el cambio se autoriza sobre la expresión que las contiene
            if (o.ReplacePath != null && planned.TryGetValue(AuthorizedChange.KeyOf(o.Unit) + "|" + o.ReplacePath, out var r)) return r;
            if (o.Kind == ColorOccurrenceKind.ThemeReference)
            {
                if (o.Color is not { } tc) return null;
                // Referencias con porcentaje (variantes) no se pueden recalcular de forma exacta
                if (o.ThemePercent is { } pct && Math.Abs(pct) > 0.001 && themeMap.Count > 0) return themeMap.ContainsKey(tc.Hex) ? null : tc;
                return themeMap.TryGetValue(tc.Hex, out var m) ? m : tc;
            }
            return o.Color;
        };
    }
}
