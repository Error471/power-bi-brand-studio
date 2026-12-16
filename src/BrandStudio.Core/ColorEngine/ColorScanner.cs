using System.Text.Json.Nodes;
using BrandStudio.Core.Domain;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Json;
using BrandStudio.Core.Themes;

namespace BrandStudio.Core.ColorEngine;

/// <summary>
/// Analizador estructural de colores. Recorre únicamente los objetos de formato (objects, visualContainerObjects,
/// objetos de página e informe y el tema), nunca consultas, filtros, marcadores ni el modelo.
/// </summary>
public sealed class ColorScanner
{
    private static readonly HashSet<string> ConditionalMarkers = new(StringComparer.Ordinal)
    {
        "FillRule", "Conditional", "linearGradient2", "linearGradient3", "Cases", "Rules",
    };

    private static readonly HashSet<string> FieldDrivenMarkers = new(StringComparer.Ordinal)
    {
        "Measure", "Aggregation", "Column", "HierarchyLevel", "Arithmetic",
    };

    private int _seq;
    private readonly List<ColorOccurrence> _result = [];
    private ThemeDocument? _theme;

    public static List<ColorOccurrence> Scan(ReportDocument doc, ThemeDocument? currentTheme)
    {
        var s = new ColorScanner { _theme = currentTheme };
        if (doc.ReportObjects != null)
            s.WalkObjects(doc.ReportObjects, doc.ReportUnit, new ElementLocation { Scope = ElementScope.Report }, false, null);
        foreach (var page in doc.Pages)
        {
            if (page.Objects != null)
                s.WalkObjects(page.Objects, page.Unit, ElementLocation.ForPage(page), false, null);
            foreach (var v in page.Visuals)
            {
                var loc = ElementLocation.ForVisual(page, v);
                var vc = new VisualContext(LiveSeriesChecker(v), MeasureOrder(v), IsOverlayVisual(page, v), v.IsColorLocked);
                if (v.Objects != null) s.WalkObjects(v.Objects, v.Unit, loc, false, v.Title, vc);
                if (v.ContainerObjects != null) s.WalkObjects(v.ContainerObjects, v.Unit, loc, true, v.Title, vc with { IsLive = null });
            }
        }
        if (currentTheme != null && doc.Theme.CustomThemePath != null)
            s.WalkTheme(currentTheme, doc);
        return s._result;
    }

    /// <summary>Datos del visual que acompañan a cada aparición (series visibles, orden de las medidas, capa y bloqueo).</summary>
    private sealed record VisualContext(Func<JsonObject?, bool>? IsLive, IReadOnlyList<string> Measures, bool Overlay, bool Locked);

    private static readonly HashSet<string> OverlayVisualTypes = new(StringComparer.OrdinalIgnoreCase) { "actionButton", "shape", "basicShape" };

    /// <summary>
    /// Capa que cubre toda la página (botón o forma sin datos de al menos el 90 % del ancho y del alto): el fondo translúcido
    /// que se muestra detrás de una tabla de detalle o ventana emergente.
    /// </summary>
    private static bool IsOverlayVisual(PageInfo page, VisualInfo v) =>
        !v.IsGroup && OverlayVisualTypes.Contains(v.VisualType) && page.Width > 0 && page.Height > 0
        && v.Position.Width >= page.Width * 0.9 && v.Position.Height >= page.Height * 0.9
        && (v.Root["visual"]?["query"] ?? v.Root["singleVisual"]?["prototypeQuery"]) is null;

    /// <summary>Campos que no son series de valores: ejes, leyendas, detalles e información sobre herramientas.</summary>
    private static readonly HashSet<string> GroupingRoles = new(StringComparer.OrdinalIgnoreCase) { "Category", "Series", "Rows", "Columns", "Legend", "Details", "Group", "Values_Category", "Tooltips" };

    /// <summary>Referencias de los valores (medidas y agregaciones) del visual en el orden de sus campos (orden de la leyenda).</summary>
    private static List<string> MeasureOrder(VisualInfo v)
    {
        var list = new List<string>();
        if (v.Root["visual"]?["query"]?["queryState"] is JsonObject qs)
            foreach (var (roleName, role) in qs)
                if (!GroupingRoles.Contains(roleName) && role?["projections"] is JsonArray projs)
                    foreach (var p in projs)
                        if (p?["field"] is JsonObject f && (f.ContainsKey("Measure") || f.ContainsKey("Aggregation") || f.ContainsKey("Arithmetic"))
                            && p["queryRef"] is JsonValue qr && qr.TryGetValue<string>(out var r) && !list.Contains(r)) list.Add(r);
        if (v.Root["singleVisual"]?["projections"] is JsonObject legacy)
            foreach (var (roleName, role) in legacy)
                if (role is JsonArray arr && !GroupingRoles.Contains(roleName))
                    foreach (var p in arr)
                        if (p?["queryRef"] is JsonValue qr && qr.TryGetValue<string>(out var r) && !list.Contains(r)) list.Add(r);
        return list;
    }

    /// <summary>Campo y valor de la serie a la que se aplica un selector (una medida o un valor de una columna).</summary>
    private static (string? Field, string? Value) SeriesOf(JsonObject? selector)
    {
        if (selector is null) return (null, null);
        if (selector["metadata"] is JsonValue mv && mv.TryGetValue<string>(out var meta)) return (ColorOccurrence.MeasureSeriesField, meta);
        if (selector["data"] is JsonArray { Count: 1 } data && data[0]?["scopeId"]?["Comparison"] is JsonObject cmp
            && cmp["Left"]?["Column"] is JsonObject col && col["Property"] is JsonValue pv && pv.TryGetValue<string>(out var prop)
            && cmp["Right"]?["Literal"]?["Value"] is JsonValue lv && lv.TryGetValue<string>(out var raw))
        {
            var entity = col["Expression"]?["SourceRef"]?["Entity"] is JsonValue ev && ev.TryGetValue<string>(out var e) ? e : null;
            var value = PbiExpr.TryDecodeStringLiteral(raw, out var s) ? s : raw.EndsWith('L') && long.TryParse(raw[..^1], out var n) ? n.ToString(System.Globalization.CultureInfo.InvariantCulture) : raw;
            return (entity is null ? prop : $"{entity}.{prop}", value);
        }
        return (null, null);
    }

    /// <summary>Pares (tabla, columna o medida) que usa una expresión.</summary>
    private static void CollectFields(JsonNode? n, HashSet<(string, string)> acc)
    {
        switch (n)
        {
            case JsonObject o:
                if (o["Property"] is JsonValue pv && pv.TryGetValue<string>(out var p) && o["Expression"]?["SourceRef"]?["Entity"] is JsonValue ev && ev.TryGetValue<string>(out var e))
                    acc.Add((e, p));
                foreach (var (_, c) in o) CollectFields(c, acc);
                break;
            case JsonArray a: foreach (var c in a) CollectFields(c, acc); break;
        }
    }

    /// <summary>
    /// Comprueba si un selector de serie corresponde a un campo que el visual muestra: los formatos por serie se conservan
    /// en el archivo aunque el campo se haya quitado del visual, y esas series «muertas» no se ven. Sin consulta: todo vivo.
    /// </summary>
    private static Func<JsonObject?, bool>? LiveSeriesChecker(VisualInfo v)
    {
        var query = v.Root["visual"]?["query"] ?? v.Root["singleVisual"]?["prototypeQuery"];
        if (query is null) return null;
        var names = new HashSet<string>(StringComparer.Ordinal);
        void Collect(JsonNode? n)
        {
            switch (n)
            {
                case JsonObject o: foreach (var (_, c) in o) Collect(c); break;
                case JsonArray a: foreach (var c in a) Collect(c); break;
                case JsonValue val when val.TryGetValue<string>(out var s): names.Add(s); break;
            }
        }
        Collect(query);
        if (v.Root["singleVisual"]?["projections"] is { } proj) Collect(proj);
        // Campos calificados por tabla: «Estado» de otra tabla no es el campo del visual
        var fields = new HashSet<(string, string)>();
        CollectFields(query, fields);
        return selector =>
        {
            if (selector is null) return true;
            if (selector["metadata"] is JsonValue mv && mv.TryGetValue<string>(out var m)) return names.Contains(m);
            if (selector["data"] is JsonNode data)
            {
                var props = new List<string>();
                void Props(JsonNode? n)
                {
                    switch (n)
                    {
                        case JsonObject o:
                            foreach (var (k, c) in o)
                                if (k == "Property" && c is JsonValue pv && pv.TryGetValue<string>(out var p)) props.Add(p);
                                else Props(c);
                            break;
                        case JsonArray a: foreach (var c in a) Props(c); break;
                    }
                }
                Props(data);
                var selFields = new HashSet<(string, string)>();
                CollectFields(data, selFields);
                if (fields.Count > 0 && selFields.Count > 0) return selFields.All(fields.Contains);
                return props.All(names.Contains);
            }
            return true;
        };
    }

    private void WalkObjects(JsonObject objects, JsonUnit unit, ElementLocation loc, bool containerLevel, string? visualTitle, VisualContext? vc = null)
    {
        foreach (var (objectName, arrNode) in objects)
        {
            if (arrNode is not JsonArray arr) continue;
            foreach (var item in arr.OfType<JsonObject>())
            {
                var selector = item["selector"] as JsonObject;
                var selectorText = SummarizeSelector(selector);
                var live = vc?.IsLive?.Invoke(selector) ?? true;
                var (seriesField, seriesValue) = SeriesOf(selector);
                var seriesOrder = seriesField == ColorOccurrence.MeasureSeriesField && vc != null ? vc.Measures.ToList().IndexOf(seriesValue!) : -1;
                if (item["properties"] is not JsonObject props) continue;
                foreach (var (propName, propNode) in props)
                {
                    if (propNode is null) continue;
                    var part = loc.Scope switch
                    {
                        ElementScope.Report => FormatPart.FilterPane,
                        ElementScope.Page => objectName is "outspace" or "wallpaper" ? FormatPart.CanvasBackground : objectName == "background" ? FormatPart.PageBackground : FormatPart.Other,
                        _ => VisualTypeCatalog.ClassifyObject(objectName, propName, containerLevel),
                    };
                    var overlay = vc?.Overlay == true && IsBackgroundProperty(objectName, propName);
                    var ctx = new Ctx(unit, loc, objectName, propName, part, selector != null, selectorText, visualTitle, live,
                        seriesField, seriesValue, seriesOrder, overlay, vc?.Locked == true);
                    var fieldDriven = ContainsAny(propNode, FieldDrivenMarkers) && !IsLiteralColor(propNode);
                    Walk(propNode, ctx, inConditional: fieldDriven, parentKey: propName);
                }
            }
        }
    }

    private sealed record Ctx(JsonUnit Unit, ElementLocation Loc, string ObjectName, string PropertyName, FormatPart Part, bool HasSelector, string? SelectorText, string? Title, bool Live = true,
        string? SeriesField = null, string? SeriesValue = null, int SeriesOrder = -1, bool Overlay = false, bool Locked = false);

    /// <summary>Relleno o fondo de un botón o forma (no su texto, icono o borde).</summary>
    private static bool IsBackgroundProperty(string objectName, string propName) =>
        (objectName.Equals("fill", StringComparison.OrdinalIgnoreCase) && (propName.Equals("fillColor", StringComparison.OrdinalIgnoreCase) || propName.Equals("color", StringComparison.OrdinalIgnoreCase)))
        || (objectName.Equals("background", StringComparison.OrdinalIgnoreCase) && propName.Equals("color", StringComparison.OrdinalIgnoreCase));

    private void Walk(JsonNode node, Ctx ctx, bool inConditional, string parentKey)
    {
        switch (node)
        {
            case JsonObject o:
            {
                if (o["Literal"] is JsonObject lit && lit["Value"] is JsonValue lv && lv.TryGetValue<string>(out var raw)
                    && PbiExpr.TryDecodeStringLiteral(raw, out var hex) && ColorValue.IsHexColor(hex))
                {
                    Add(ColorOccurrenceKind.ExplicitLiteral, ctx, inConditional, lv.GetPath(), lit, "Value", -1, hex, ColorValue.Parse(hex));
                    return;
                }
                if (o["ThemeDataColor"] is JsonObject tdc)
                {
                    var id = tdc["ColorId"]?.GetValue<int>() ?? -1;
                    var pct = tdc["Percent"] is JsonValue pv && pv.TryGetValue<double>(out var p) ? p : 0;
                    var resolved = _theme?.ResolveThemeDataColor(id);
                    // Los tonos derivados (Percent) se resuelven igual que Power BI: aclarar hacia blanco o oscurecer hacia negro
                    var effective = resolved is { } rc && pct != 0 ? ColorMath.ApplyThemePercent(rc, pct) : resolved;
                    _result.Add(Finish(new ColorOccurrence
                    {
                        Id = $"c{++_seq}", Kind = ColorOccurrenceKind.ThemeReference, Location = ctx.Loc, Unit = ctx.Unit, JsonPath = tdc.GetPath(),
                        ObjectName = ctx.ObjectName, PropertyName = ctx.PropertyName, Part = ctx.Part, HasSelector = ctx.HasSelector,
                        SelectorSummary = ctx.SelectorText, InConditionalFormatting = inConditional, Color = effective,
                        Container = o, ReplacePath = o.GetPath(), IsLiveSeries = ctx.Live, ThemeBaseColor = resolved,
                        SeriesField = ctx.SeriesField, SeriesValue = ctx.SeriesValue, SeriesOrder = ctx.SeriesOrder, IsOverlayBackground = ctx.Overlay, IsInLockedVisual = ctx.Locked,
                        RawValue = $"Tema[{id}]{(pct != 0 ? $" {pct:+0.##;-0.##}" : "")}", ThemeColorId = id, ThemePercent = pct,
                    }, ctx.Title));
                    return;
                }
                foreach (var (k, child) in o)
                {
                    if (child is null) continue;
                    Walk(child, ctx, inConditional || ConditionalMarkers.Contains(k), k);
                }
                return;
            }
            case JsonArray a:
                for (var i = 0; i < a.Count; i++)
                {
                    if (a[i] is JsonValue av && av.TryGetValue<string>(out var s) && ColorValue.IsHexColor(s) && parentKey.Contains("color", StringComparison.OrdinalIgnoreCase))
                        Add(ColorOccurrenceKind.PlainHex, ctx, inConditional, av.GetPath(), a, null, i, s, ColorValue.Parse(s));
                    else if (a[i] is { } child) Walk(child, ctx, inConditional, parentKey);
                }
                return;
            case JsonValue v when v.TryGetValue<string>(out var str) && ColorValue.IsHexColor(str) && parentKey.Contains("color", StringComparison.OrdinalIgnoreCase):
                if (v.Parent is JsonObject po)
                    Add(ColorOccurrenceKind.PlainHex, ctx, inConditional, v.GetPath(), po, parentKey, -1, str, ColorValue.Parse(str));
                return;
        }
    }

    private void Add(ColorOccurrenceKind kind, Ctx ctx, bool cond, string path, JsonNode container, string? key, int index, string raw, ColorValue color)
    {
        _result.Add(Finish(new ColorOccurrence
        {
            Id = $"c{++_seq}", Kind = kind, Location = ctx.Loc, Unit = ctx.Unit, JsonPath = path, ObjectName = ctx.ObjectName,
            PropertyName = ctx.PropertyName, Part = kind == ColorOccurrenceKind.PlainHex && ctx.Part == FormatPart.Other ? FormatPart.Text : ctx.Part,
            HasSelector = ctx.HasSelector, SelectorSummary = ctx.SelectorText, InConditionalFormatting = cond, Color = color, RawValue = raw,
            Container = container, ContainerKey = key, ContainerIndex = index, IsLiveSeries = ctx.Live,
            SeriesField = ctx.SeriesField, SeriesValue = ctx.SeriesValue, SeriesOrder = ctx.SeriesOrder, IsOverlayBackground = ctx.Overlay, IsInLockedVisual = ctx.Locked,
        }, ctx.Title));
    }

    private static ColorOccurrence Finish(ColorOccurrence o, string? title)
    {
        var (cls, reason) = SemanticClassifier.Classify(o, title);
        o.Semantic = cls;
        o.SemanticReason = reason;
        return o;
    }

    private void WalkTheme(ThemeDocument theme, ReportDocument doc)
    {
        var unit = doc.AllUnits.FirstOrDefault(u => u.FilePath == doc.Theme.CustomThemePath);
        if (unit is null) return;
        var loc = new ElementLocation { Scope = ElementScope.Theme };
        void W(JsonNode node, string path, string lastKey)
        {
            switch (node)
            {
                case JsonObject o:
                    foreach (var (k, c) in o) if (c != null) W(c, path.Length == 0 ? k : $"{path}.{k}", k);
                    break;
                case JsonArray a:
                    for (var i = 0; i < a.Count; i++)
                    {
                        if (a[i] is JsonValue av && av.TryGetValue<string>(out var s) && ColorValue.IsHexColor(s))
                            _result.Add(Finish(new ColorOccurrence
                            {
                                Id = $"c{++_seq}", Kind = ColorOccurrenceKind.ThemeDefinition, Location = loc, Unit = unit, JsonPath = av.GetPath(),
                                ObjectName = "tema", PropertyName = $"{path}[{i}]", ThemeKey = $"{path}[{i}]", Part = path == "dataColors" ? FormatPart.DataColors : FormatPart.Other,
                                Color = ColorValue.Parse(s), RawValue = s, Container = a, ContainerIndex = i,
                            }, null));
                        else if (a[i] is { } child) W(child, $"{path}[{i}]", lastKey);
                    }
                    break;
                case JsonValue v when v.TryGetValue<string>(out var str) && ColorValue.IsHexColor(str) && v.Parent is JsonObject po:
                    _result.Add(Finish(new ColorOccurrence
                    {
                        Id = $"c{++_seq}", Kind = ColorOccurrenceKind.ThemeDefinition, Location = loc, Unit = unit, JsonPath = v.GetPath(),
                        ObjectName = "tema", PropertyName = path, ThemeKey = path, Part = FormatPart.Other,
                        Color = ColorValue.Parse(str), RawValue = str, Container = po, ContainerKey = lastKey,
                    }, null));
                    break;
            }
        }
        W(unit.Root, "", "");
    }

    private static bool IsLiteralColor(JsonNode n) =>
        n is JsonObject o && (o["solid"]?["color"]?["expr"]?["Literal"] != null || o["expr"]?["Literal"] != null);

    private static bool ContainsAny(JsonNode node, HashSet<string> keys)
    {
        switch (node)
        {
            case JsonObject o:
                foreach (var (k, v) in o)
                {
                    if (keys.Contains(k)) return true;
                    if (v != null && ContainsAny(v, keys)) return true;
                }
                return false;
            case JsonArray a:
                return a.Any(x => x != null && ContainsAny(x, keys));
            default:
                return false;
        }
    }

    /// <summary>Resumen legible del selector (serie, categoría o medida a la que se aplica el color).</summary>
    public static string? SummarizeSelector(JsonObject? selector)
    {
        if (selector is null) return null;
        var parts = new List<string>();
        if (selector["metadata"] is JsonValue mv && mv.TryGetValue<string>(out var meta)) parts.Add(meta);
        void Collect(JsonNode? n)
        {
            switch (n)
            {
                case JsonObject o:
                    if (o["Literal"]?["Value"] is JsonValue lv && lv.TryGetValue<string>(out var raw))
                        parts.Add(PbiExpr.TryDecodeStringLiteral(raw, out var s) ? s : raw);
                    if (o["Property"] is JsonValue pv && pv.TryGetValue<string>(out var prop)) parts.Add(prop);
                    foreach (var (_, c) in o) Collect(c);
                    break;
                case JsonArray a:
                    foreach (var c in a) Collect(c);
                    break;
            }
        }
        Collect(selector["data"]);
        if (selector["id"] is JsonValue idv && idv.TryGetValue<string>(out var id)) parts.Add(id);
        return parts.Count == 0 ? "Selector" : string.Join(" · ", parts.Distinct());
    }
}
