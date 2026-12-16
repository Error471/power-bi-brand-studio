using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using BrandStudio.Core.Domain;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.PowerBI.Json;

namespace BrandStudio.Core.TextEngine;

public enum TextKind { VisualTitle, VisualSubtitle, TextBox, ButtonText, ShapeText, AltText, PageName }

/// <summary>Texto estático visible detectado. Nunca incluye nombres de tablas, columnas, medidas, DAX ni consultas.</summary>
public sealed class TextOccurrence
{
    public required string Id { get; init; }
    public required TextKind Kind { get; init; }
    public required ElementLocation Location { get; init; }
    public required string Text { get; init; }
    public required JsonUnit Unit { get; init; }
    public VisualInfo? Visual { get; init; }
    public double? FontSizePt { get; init; }
    /// <summary>Objeto que contiene el valor y clave o forma de escritura.</summary>
    public required JsonObject Container { get; init; }
    public required string Key { get; init; }
    internal bool IsLiteral { get; init; }
    public string JsonPath => Container.GetPath() + "." + Key;
    /// <summary>Clave estable entre análisis del mismo informe (archivo + ruta JSON), usada para deseleccionar coincidencias.</summary>
    public string StableKey => BrandStudio.Core.Processing.AuthorizedChange.KeyOf(Unit) + "|" + JsonPath;

    public static string KindLabel(TextKind k) => k switch
    {
        TextKind.VisualTitle => "Título de visual",
        TextKind.VisualSubtitle => "Subtítulo",
        TextKind.TextBox => "Cuadro de texto",
        TextKind.ButtonText => "Texto de botón",
        TextKind.ShapeText => "Texto de forma",
        TextKind.AltText => "Texto alternativo",
        TextKind.PageName => "Nombre de página",
        _ => k.ToString(),
    };

    internal void Apply(string newText)
    {
        if (IsLiteral)
        {
            var lit = Container["expr"]?["Literal"] as JsonObject ?? Container["Literal"] as JsonObject;
            if (lit is null) return;
            lit["Value"] = PbiExpr.EncodeStringLiteral(newText);
        }
        else Container[Key] = newText;
        Unit.MarkDirty();
    }
}

public sealed class TextRule
{
    public string Find { get; set; } = "";
    public string Replace { get; set; } = "";
    public bool MatchCase { get; set; }
    public bool WholeWord { get; set; }
    /// <summary>Solo sustituir cuando el texto completo coincide.</summary>
    public bool ExactMatch { get; set; }
    public bool Enabled { get; set; } = true;
}

public sealed class TextMatch
{
    public required TextOccurrence Occurrence { get; init; }
    public required string OriginalText { get; init; }
    public required string NewText { get; init; }
    public bool Selected { get; set; } = true;
    public bool OverflowRisk { get; init; }
    public string? OverflowReason { get; init; }
    public IReadOnlyList<int> RuleIndexes { get; init; } = [];
}

public static class TextScanner
{
    public static List<TextOccurrence> Scan(ReportDocument doc, bool includePageNames)
    {
        var list = new List<TextOccurrence>();
        var seq = 0;
        foreach (var page in doc.Pages)
        {
            if (includePageNames)
                list.Add(new TextOccurrence
                {
                    Id = $"t{++seq}", Kind = TextKind.PageName, Location = ElementLocation.ForPage(page), Text = page.DisplayName,
                    Unit = doc.Format == ReportFormat.PbirLegacy ? doc.ReportUnit : page.Unit, Container = page.DisplayNameOwner, Key = "displayName",
                });
            foreach (var v in page.Visuals)
            {
                var loc = ElementLocation.ForVisual(page, v);
                AddLiteralProps(list, ref seq, v.ContainerObjects, "title", "text", TextKind.VisualTitle, loc, v);
                AddLiteralProps(list, ref seq, v.ContainerObjects, "subTitle", "text", TextKind.VisualSubtitle, loc, v);
                AddLiteralProps(list, ref seq, v.ContainerObjects, "general", "altText", TextKind.AltText, loc, v);
                if (v.VisualType is "actionButton" or "pageNavigator" or "bookmarkNavigator")
                    AddLiteralProps(list, ref seq, v.Objects, "text", "text", TextKind.ButtonText, loc, v);
                if (v.VisualType is "shape" or "basicShape")
                    AddLiteralProps(list, ref seq, v.Objects, "text", "text", TextKind.ShapeText, loc, v);
                if (v.VisualType == "textbox" && v.Objects?["general"] is JsonArray gen)
                {
                    foreach (var g in gen.OfType<JsonObject>())
                    {
                        if (g["properties"]?["paragraphs"] is not JsonArray paragraphs) continue;
                        foreach (var p in paragraphs.OfType<JsonObject>())
                        {
                            if (p["textRuns"] is not JsonArray runs) continue;
                            foreach (var run in runs.OfType<JsonObject>())
                            {
                                if (run["value"] is not JsonValue val || !val.TryGetValue<string>(out var text) || string.IsNullOrWhiteSpace(text)) continue;
                                double? fs = null;
                                if (run["textStyle"]?["fontSize"] is JsonValue fsv && fsv.TryGetValue<string>(out var fss) && double.TryParse(fss.Replace("pt", ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f)) fs = f;
                                list.Add(new TextOccurrence { Id = $"t{++seq}", Kind = TextKind.TextBox, Location = loc, Text = text, Unit = v.Unit, Visual = v, Container = run, Key = "value", FontSizePt = fs ?? 11 });
                            }
                        }
                    }
                }
            }
        }
        return list;
    }

    private static void AddLiteralProps(List<TextOccurrence> list, ref int seq, JsonObject? objects, string objectName, string prop, TextKind kind, ElementLocation loc, VisualInfo v)
    {
        if (objects?[objectName] is not JsonArray arr) return;
        foreach (var item in arr.OfType<JsonObject>())
        {
            if (item["properties"] is not JsonObject props || props[prop] is not JsonObject p) continue;
            var text = PbiExpr.GetStringLiteral(p);
            if (string.IsNullOrWhiteSpace(text)) continue;
            var fs = PbiExpr.GetNumberLiteral(props["fontSize"]);
            list.Add(new TextOccurrence { Id = $"t{++seq}", Kind = kind, Location = loc, Text = text!, Unit = v.Unit, Visual = v, Container = p, Key = prop, IsLiteral = true, FontSizePt = fs ?? (kind == TextKind.VisualTitle ? 12 : 10) });
        }
    }
}

public static class TextReplacer
{
    /// <summary>
    /// Calcula las coincidencias aplicando todas las reglas activas en una sola pasada sobre el texto original
    /// (sin sustituciones encadenadas).
    /// </summary>
    public static List<TextMatch> FindMatches(IReadOnlyList<TextOccurrence> occurrences, IReadOnlyList<TextRule> rules)
    {
        var active = rules.Select((r, i) => (r, i)).Where(x => x.r.Enabled && !string.IsNullOrEmpty(x.r.Find)).ToList();
        var result = new List<TextMatch>();
        if (active.Count == 0) return result;
        foreach (var occ in occurrences)
        {
            var applied = new List<int>();
            string newText;
            var exact = active.FirstOrDefault(x => x.r.ExactMatch && string.Equals(occ.Text.Trim(), x.r.Find.Trim(), x.r.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase));
            if (exact.r != null)
            {
                newText = exact.r.Replace;
                applied.Add(exact.i);
            }
            else
            {
                var partial = active.Where(x => !x.r.ExactMatch).OrderByDescending(x => x.r.Find.Length).ToList();
                if (partial.Count == 0) continue;
                // Patrón combinado: la coincidencia más larga primero; cada fragmento se sustituye una sola vez
                var pattern = string.Join("|", partial.Select((x, k) =>
                {
                    var esc = Regex.Escape(x.r.Find);
                    var body = x.r.WholeWord ? $@"(?<![\p{{L}}\p{{N}}_]){esc}(?![\p{{L}}\p{{N}}_])" : esc;
                    return x.r.MatchCase ? $"(?<g{k}>{body})" : $"(?<g{k}>(?i:{body}))";
                }));
                var rx = new Regex(pattern, RegexOptions.CultureInvariant);
                newText = rx.Replace(occ.Text, m =>
                {
                    for (var k = 0; k < partial.Count; k++)
                        if (m.Groups[$"g{k}"].Success) { applied.Add(partial[k].i); return partial[k].r.Replace; }
                    return m.Value;
                });
            }
            if (newText == occ.Text) continue;
            var (risk, reason) = EstimateOverflow(occ, newText);
            result.Add(new TextMatch { Occurrence = occ, OriginalText = occ.Text, NewText = newText, OverflowRisk = risk, OverflowReason = reason, RuleIndexes = applied.Distinct().ToList() });
        }
        return result;
    }

    /// <summary>Estimación heurística de desbordamiento (ancho medio de carácter ≈ 0,55 em en Segoe UI).</summary>
    public static (bool, string?) EstimateOverflow(TextOccurrence occ, string newText)
    {
        if (newText.Length <= occ.Text.Length) return (false, null);
        if (occ.Kind == TextKind.PageName)
            return newText.Length > 30 ? (true, "Nombre de página largo: puede truncarse en las pestañas.") : (false, null);
        var width = occ.Visual?.Position.Width ?? 0;
        if (width <= 0) return (false, null);
        var px = (occ.FontSizePt ?? 11) * 96 / 72;
        var longestLine = newText.Split('\n').Max(l => l.Length);
        var estimated = longestLine * px * 0.55 + 16;
        if (estimated > width && occ.Kind is TextKind.VisualTitle or TextKind.VisualSubtitle or TextKind.ButtonText)
            return (true, $"Ancho estimado {estimated:0} px > ancho del visual {width:0} px.");
        if (occ.Kind == TextKind.TextBox && newText.Length > occ.Text.Length * 1.25 && estimated > width)
            return (true, "El texto es bastante más largo que el original y puede no caber en el cuadro.");
        return (false, null);
    }
}
