using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;

namespace BrandStudio.Tests.Support;

/// <summary>
/// Unificación cromática del informe de ejemplo (samples/Informe_Ejemplo_Unificado.pbix), aparición por aparición:
/// <list type="bullet">
/// <item>Datos (barras, columnas, sectores, áreas, líneas; también heredados del tema): solo el principal y el secundario,
/// alternando dentro de cada visual para que dos series contiguas nunca compartan color.</item>
/// <item>Valores y etiquetas (etiquetas de datos, ejes, leyendas, títulos, tablas, tarjetas, cuadros de texto): casi negro
/// exclusivo (<see cref="TextoValores"/>), que solo se usa para ese texto.</item>
/// <item>Resto de elementos con color (encabezados, botones, contornos, fondos de formas…): el más cercano de los dos.</item>
/// <item>Neutros (fondo blanco, cuadrículas grises) y formato condicional: sin cambios.</item>
/// </list>
/// </summary>
public static class SampleUnification
{
    public const string Principal = "#FE5B00", Secundario = "#FFBD99";

    /// <summary>
    /// Texto de los valores: casi negro, imperceptible frente a #000000 pero exclusivo, para que un cliente pueda cambiar
    /// el color de números y etiquetas sin afectar a ningún otro elemento.
    /// </summary>
    public const string TextoValores = "#0A0A0A";

    private static readonly ColorValue P = ColorValue.Parse(Principal), S = ColorValue.Parse(Secundario), K = ColorValue.Parse(TextoValores);

    /// <summary>Claves del tema que definen colores de texto.</summary>
    private static readonly HashSet<string> ThemeTextKeys = new(StringComparer.OrdinalIgnoreCase)
        { "foreground", "foregroundNeutralSecondary", "foregroundNeutralTertiary" };

    /// <summary>Valores y etiquetas (criterio del motor) más las claves de texto del tema.</summary>
    public static bool IsText(ColorOccurrence o) =>
        o.Kind == ColorOccurrenceKind.ThemeDefinition
            ? o.ThemeKey != null && (ThemeTextKeys.Contains(o.ThemeKey) || o.ThemeKey.StartsWith("textClasses.", StringComparison.Ordinal)
                                     || o.ThemeKey.StartsWith("visualStyles.", StringComparison.Ordinal) && (o.ThemeKey.Contains("abel", StringComparison.OrdinalIgnoreCase) || o.ThemeKey.Contains("fontColor", StringComparison.OrdinalIgnoreCase)))
            : ColorInventoryEntry.IsValueText(o);

    public static bool IsDataFill(ColorOccurrence o) => ColorInventoryEntry.IsDataFill(o);

    /// <summary>Croma OKLab por debajo del cual un color se considera neutro (blancos, grises, negros).</summary>
    public const double ChromaThreshold = 0.02;

    /// <summary>Fondos y rellenos de elementos (no de datos), sin el menú emergente del encabezado.</summary>
    public static bool IsBackground(ColorOccurrence o)
    {
        var ob = o.ObjectName.ToLowerInvariant();
        var p = o.PropertyName.ToLowerInvariant();
        if (ob == "visualheadertooltip") return false;
        return p.Contains("backcolor") || p.Contains("background") || ob == "background" || p == "fillcolor" || (ob == "fill" && p == "color");
    }

    /// <summary>Configuración con un color asignado a cada aparición del informe analizado.</summary>
    public static BrandingConfiguration Configuration(ReportAnalysis a)
    {
        var cfg = new BrandingConfiguration
        {
            Method = ColorMethod.Direct, ApplyColorsToTheme = true, ApplyColorsToVisuals = true,
            // Decisión explícita: también se sustituyen colores clasificados como semánticos o ambiguos;
            // el formato condicional (semáforo de prioridades) se conserva.
            ProtectSemanticColors = false, ProtectConditionalFormatting = true,
            // Plantilla: la capa translúcida se pinta con su color definitivo (en la aplicación queda bloqueada)
            ProtectLockedElements = false,
        };
        foreach (var (key, target) in Targets(a)) cfg.OccurrenceColorTargets[key] = target.Hex;
        foreach (var (key, target) in ThemeTargets(a)) cfg.OccurrenceThemeTargets[key] = target;
        // «Evolución por competencia»: conserva sus colores y queda marcado con los colores bloqueados
        if (a.Document.Pages.SelectMany(p => p.Visuals.Select(v => (p, v))).FirstOrDefault(x => x.v.Id == VisualBloqueado) is { v: not null } locked)
        {
            var visualKey = locked.p.Id + "/" + locked.v.Id;
            cfg.Scope.ProtectedVisuals.Add(visualKey);
            cfg.LockVisualColors.Add(visualKey);
        }
        cfg.ThemeOverlayJson = BlackTextThemeOverlay(a.CustomTheme?.Name ?? "Tema unificado");
        cfg.DataLabelColor = TextoValores; // etiquetas con color automático (p. ej. blancas dentro de las barras)
        cfg.BorderColor = Bordes;          // bordes visibles sin color propio (usaban el primer plano del tema, como el texto)
        cfg.SlicerTextColor = TextoValores; // «Todas» y los elementos de los segmentadores
        return cfg;
    }

    /// <summary>
    /// Tema que pone en negro los textos sin color propio en el visual (etiquetas de datos con color automático,
    /// ejes, leyendas, títulos y tarjetas): clases de texto y estilos predeterminados para todos los visuales.
    /// Se combina con el tema del informe conservando el resto de sus propiedades.
    /// </summary>
    public static string BlackTextThemeOverlay(string themeName)
    {
        static System.Text.Json.Nodes.JsonArray Solid(params string[] props)
        {
            var o = new System.Text.Json.Nodes.JsonObject();
            foreach (var p in props) o[p] = new System.Text.Json.Nodes.JsonObject { ["solid"] = new System.Text.Json.Nodes.JsonObject { ["color"] = TextoValores } };
            return [o];
        }
        var textClasses = new System.Text.Json.Nodes.JsonObject();
        foreach (var cls in new[] { "label", "callout", "title", "header", "largeTitle", "semiboldLabel", "largeLabel", "smallLabel", "lightLabel", "boldLabel", "largeLightLabel", "smallLightLabel" })
            textClasses[cls] = new System.Text.Json.Nodes.JsonObject { ["color"] = TextoValores };
        var root = new System.Text.Json.Nodes.JsonObject
        {
            ["name"] = themeName,
            ["textClasses"] = textClasses,
            ["visualStyles"] = new System.Text.Json.Nodes.JsonObject
            {
                // Segmentadores: el valor del desplegable («Todas») y los elementos de la lista, en el negro de los valores
                ["slicer"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["*"] = new System.Text.Json.Nodes.JsonObject { ["items"] = Solid("fontColor") },
                },
                ["*"] = new System.Text.Json.Nodes.JsonObject
                {
                    ["*"] = new System.Text.Json.Nodes.JsonObject
                    {
                        ["labels"] = Solid("color", "detailColor"), // valor y detalle (p. ej. «porcentaje del total»)
                        ["categoryLabels"] = Solid("color"),
                        ["legend"] = Solid("labelColor"),
                        ["categoryAxis"] = Solid("labelColor"),
                        ["valueAxis"] = Solid("labelColor"),
                    },
                },
            },
        };
        return root.ToJsonString();
    }

    /// <summary>
    /// Bordes de los visuales y contornos de tablas y segmentadores: casi negro exclusivo, distinto del texto de los valores,
    /// para que cambiar uno no cambie el otro.
    /// </summary>
    public const string Bordes = "#141414";

    /// <summary>Fondo translúcido que aparece al abrir una tabla de detalle (capa que cubre la página): bloqueado en la aplicación.</summary>
    public const string FondoDetalle = "#7C877C";

    /// <summary>Visual «Evolución por competencia» (página AUDITORIAS): conserva sus colores y queda bloqueado en el informe.</summary>
    public const string VisualBloqueado = "3de8d6d3c1a1c7a3c812";

    /// <summary>
    /// Gama de series (tercera serie y siguientes de un visual, en orden de volumen): colores de la familia del principal y el
    /// secundario (<see cref="PaletteTools.SeriesRange"/>). Ocupan los colores de datos 3.º a 12.º del tema
    /// (dataColors[2…11]) y las series se refieren a ellos, de modo que la aplicación los regenera al cambiar el principal
    /// y el secundario.
    /// </summary>
    public static IReadOnlyList<ColorValue> GamaSeries { get; } = PaletteTools.SeriesRange(ColorValue.Parse(Principal), ColorValue.Parse(Secundario), 10);

    /// <summary>Colores de datos del tema: principal, secundario y la gama de series.</summary>
    public const int ThemeDataColorCount = 12;

    /// <summary>Orden de las series por volumen (visual → campo y valores de mayor a menor), medido en Power BI Desktop.</summary>
    public static IReadOnlyDictionary<string, (string Field, List<string> Order)> SeriesRanking { get; } = LoadRanking();

    private static Dictionary<string, (string, List<string>)> LoadRanking()
    {
        var path = Path.Combine(TestPaths.RepoRoot, "tests", "BrandStudio.Tests", "Support", "SampleSeriesRanking.json");
        var result = new Dictionary<string, (string, List<string>)>(StringComparer.Ordinal);
        if (!File.Exists(path)) return result;
        var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        foreach (var (k, v) in root)
            if (v is System.Text.Json.Nodes.JsonObject o && o["order"] is System.Text.Json.Nodes.JsonArray arr)
                result[k] = ((string)o["field"]!, arr.Select(x => (string)x!).ToList());
        return result;
    }

    /// <summary>Color del tema de la serie n.º <paramref name="rank"/> (0 y 1 son el principal y el secundario): dataColors[rank].</summary>
    public static ThemeColorTarget Tono(int rank) => new(2 + (rank < ThemeDataColorCount ? rank : 2 + (rank - 2) % (ThemeDataColorCount - 2)), 0);

    /// <summary>
    /// Series de datos de cada visual y campo en orden: medidas por su posición en el visual; valores de una columna por
    /// volumen (de mayor a menor) y, sin medición, por parecido al principal.
    /// </summary>
    public static List<List<ColorOccurrence>> OrderedSeries(IEnumerable<ColorOccurrence> fieldFills, string visualId)
    {
        var fills = fieldFills.ToList();
        var field = fills[0].SeriesField ?? "";
        var series = fills.GroupBy(o => o.SeriesValue ?? "").Select(g => g.ToList()).ToList();
        if (field == ColorOccurrence.MeasureSeriesField)
        {
            // Cada medida ocupa su posición en el visual: las que no tienen color propio usan el color predeterminado
            // (principal), así que una medida con color propio en segunda posición recibe el secundario
            var placed = new List<List<ColorOccurrence>>();
            foreach (var s in series.Where(s => s[0].SeriesOrder >= 0).OrderBy(s => s[0].SeriesOrder))
            {
                while (placed.Count < s[0].SeriesOrder) placed.Add([]);
                placed.Add(s);
            }
            placed.AddRange(series.Where(s => s[0].SeriesOrder < 0).OrderBy(s => s[0].SeriesValue, StringComparer.Ordinal));
            return placed;
        }
        if (SeriesRanking.TryGetValue(visualId, out var rk) && rk.Field == field)
            return series.OrderBy(s => rk.Order.IndexOf(s[0].SeriesValue ?? "") is var i && i >= 0 ? i : int.MaxValue)
                .ThenBy(s => s.Min(o => ColorMath.DeltaEOk(o.Color!.Value, P))).ToList();
        return series.OrderBy(s => s.Min(o => ColorMath.DeltaEOk(o.Color!.Value, P))).ThenBy(s => s[0].SeriesValue, StringComparer.Ordinal).ToList();
    }

    /// <summary>Color del tema (gama de series) de cada aparición que pinta la tercera serie o siguientes de un visual.</summary>
    public static Dictionary<string, ThemeColorTarget> ThemeTargets(ReportAnalysis a)
    {
        var t = new Dictionary<string, ThemeColorTarget>(StringComparer.Ordinal);
        foreach (var (field, series) in DataSeries(a))
            for (var i = 2; i < series.Count; i++)
                foreach (var o in series[i].Where(o => o.CanUseThemeColor)) t[o.StableKey] = Tono(i);
        return t;
    }

    /// <summary>Series de datos (visibles, fuera del formato condicional y de visuales bloqueados) agrupadas por visual y campo, en orden.</summary>
    public static IEnumerable<(string Key, List<List<ColorOccurrence>> Series)> DataSeries(ReportAnalysis a)
    {
        var fills = a.Colors.Where(o => o.Color is not null && !o.InConditionalFormatting && IsDataFill(o) && o.Location.VisualId != null && o.Location.VisualId != VisualBloqueado);
        foreach (var visual in fills.GroupBy(o => o.Location.PageId + "/" + o.Location.VisualId))
            foreach (var field in visual.GroupBy(o => o.SeriesField ?? ""))
            {
                // El formato sin serie concreta (color predeterminado de las series) se pinta con el principal y no ocupa puesto
                if (field.Key.Length == 0) { yield return (visual.Key + "|", [field.ToList()]); continue; }
                yield return (visual.Key + "|" + field.Key, OrderedSeries(field, field.First().Location.VisualId!));
            }
    }

    /// <summary>Color de destino de cada aparición (clave estable → color).</summary>
    public static Dictionary<string, ColorValue> Targets(ReportAnalysis a)
    {
        var t = new Dictionary<string, ColorValue>(StringComparer.Ordinal);
        // El visual bloqueado conserva sus colores
        var candidates = a.Colors.Where(o => o.Color is not null && !o.InConditionalFormatting && o.Location.VisualId != VisualBloqueado).ToList();

        // 1. Datos: la serie con más volumen en principal, la segunda en secundario y el resto en tonos del principal (ThemeTargets)
        foreach (var (_, series) in DataSeries(a))
            for (var i = 0; i < Math.Min(2, series.Count); i++)
                foreach (var o in series[i]) t[o.StableKey] = i == 0 ? P : S;
        // Colores de datos del tema: principal, secundario y la gama de series
        foreach (var o in candidates.Where(o => o.Kind == ColorOccurrenceKind.ThemeDefinition && o.ThemeKey is { } k && k.StartsWith("dataColors[", StringComparison.Ordinal)))
        {
            var idx = int.Parse(o.ThemeKey![11..^1]);
            t[o.StableKey] = idx == 0 ? P : idx == 1 ? S : GamaSeries[(idx - 2) % GamaSeries.Count];
        }
        var themed = ThemeTargets(a);

        foreach (var o in candidates)
        {
            if (t.ContainsKey(o.StableKey) || themed.ContainsKey(o.StableKey)) continue;
            // Capa translúcida de las tablas de detalle: gris verdoso común a todas las páginas
            if (o.IsOverlayBackground) { t[o.StableKey] = ColorValue.Parse(FondoDetalle); continue; }
            var c = o.Color!.Value;
            // 2. Bordes y contornos oscuros o de color (antes heredaban el marrón del primer plano del tema): casi negro propio;
            //    los contornos claros (cuadrículas grises) no cambian
            if (ColorInventoryEntry.IsBorder(o))
            {
                if (!ColorMath.IsNeutral(c, ChromaThreshold) || ColorMath.ToOkLab(c).L < 0.5) t[o.StableKey] = ColorValue.Parse(Bordes);
                continue;
            }
            // 3. Valores y etiquetas en negro
            if (IsText(o)) { t[o.StableKey] = K; continue; }
            // 3. Fondos neutros oscuros (p. ej. encabezados grises): pasan al principal para que el texto negro se lea
            if (ColorMath.IsNeutral(c, ChromaThreshold))
            {
                if (IsBackground(o) && ColorMath.ToOkLab(c).L < 0.5) t[o.StableKey] = P;
                continue; // resto de neutros (fondo blanco, cuadrículas grises): sin cambios
            }
            // 4. Resto de elementos con color (incluidos tonos muy pálidos): el más cercano de los dos
            t[o.StableKey] = ColorMath.DeltaEOk(c, P) <= ColorMath.DeltaEOk(c, S) ? P : S;
        }
        return t;
    }

    /// <summary>
    /// Series de un mismo visual y campo que acabarían con el mismo color (principal, secundario o tono del principal):
    /// cada serie debe distinguirse de las demás de su visual.
    /// </summary>
    public static List<string> FindSeriesCollisions(ReportAnalysis a, IReadOnlyDictionary<string, ColorValue> targets, IReadOnlyDictionary<string, ThemeColorTarget> themeTargets)
    {
        var result = new List<string>();
        foreach (var (key, series) in DataSeries(a))
        {
            if (series.Count < 2) continue;
            var finals = series.Where(s => s.Count > 0).Select(s => s.Select(o => themeTargets.TryGetValue(o.StableKey, out var tt) ? tt.ToString() : targets.GetValueOrDefault(o.StableKey, o.Color!.Value).Hex).Distinct().ToList()).ToList();
            foreach (var f in finals.Where(f => f.Count > 1))
                result.Add($"{key}: una serie quedaría con varios colores ({string.Join(", ", f)})");
            foreach (var dup in finals.Select((f, i) => (f[0], i)).GroupBy(x => x.Item1).Where(g => g.Count() > 1))
                result.Add($"{key}: «{dup.Count()} series» → {dup.Key}");
        }
        return result;
    }
}
