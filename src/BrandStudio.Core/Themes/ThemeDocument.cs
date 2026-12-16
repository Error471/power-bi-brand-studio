using System.Text.Json.Nodes;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.PowerBI.Json;

namespace BrandStudio.Core.Themes;

/// <summary>Tema JSON de Power BI. Conserva intactas las propiedades no modificadas.</summary>
public sealed class ThemeDocument
{
    /// <summary>Claves de color de nivel superior documentadas para temas de informe.</summary>
    public static readonly string[] ColorKeys =
    [
        "foreground", "foregroundNeutralSecondary", "foregroundNeutralTertiary", "background", "backgroundLight", "backgroundNeutral",
        "tableAccent", "good", "neutral", "bad", "maximum", "center", "minimum", "null", "hyperlink", "visitedHyperlink",
        "firstLevelElements", "secondLevelElements", "thirdLevelElements", "fourthLevelElements", "secondaryBackground",
    ];

    /// <summary>Claves con significado semántico (estado, divergencia) protegidas por defecto.</summary>
    public static readonly HashSet<string> SemanticKeys = new(StringComparer.OrdinalIgnoreCase) { "good", "neutral", "bad", "maximum", "center", "minimum", "null" };

    public JsonObject Root { get; }

    public ThemeDocument(JsonObject root) => Root = root;

    public static ThemeDocument CreateEmpty(string name) => new(new JsonObject { ["name"] = name, ["dataColors"] = new JsonArray() });

    public static ThemeDocument Parse(string json)
    {
        var node = JsonText.Parse(json, "tema JSON");
        if (node is not JsonObject o) throw new BrandStudioException(ErrorCode.InvalidTheme, "El tema debe ser un objeto JSON.");
        return new ThemeDocument(o);
    }

    public static ThemeDocument Load(string path)
    {
        var info = new FileInfo(path);
        if (info.Length > 20 * 1024 * 1024) throw new BrandStudioException(ErrorCode.InvalidTheme, "El archivo de tema es demasiado grande.");
        var (text, _, _) = JsonText.Decode(File.ReadAllBytes(path));
        return Parse(text);
    }

    /// <summary>Lee un valor de cadena tolerando nodos de otro tipo (número, objeto, null) en temas malformados.</summary>
    private static string? AsString(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    public string Name
    {
        get => AsString(Root["name"]) ?? "Tema";
        set => Root["name"] = value;
    }

    public List<ColorValue> DataColors
    {
        get => (Root["dataColors"] as JsonArray)?.Select(n => ColorValue.TryParse(AsString(n), out var c) ? c : (ColorValue?)null)
                   .Where(c => c.HasValue).Select(c => c!.Value).ToList() ?? [];
        set => Root["dataColors"] = new JsonArray(value.Select(c => (JsonNode)JsonValue.Create(c.HexWithAlpha)!).ToArray());
    }

    public ColorValue? GetColor(string key) =>
        Root[key] is JsonValue v && v.TryGetValue<string>(out var s) && ColorValue.TryParse(s, out var c) ? c : null;

    public void SetColor(string key, ColorValue? color)
    {
        if (color is null) Root.Remove(key);
        else Root[key] = color.Value.HexWithAlpha;
    }

    public string ToJson(bool indented = true) => JsonText.Serialize(Root, indented);

    public ThemeDocument Clone() => new((JsonObject)Root.DeepClone());

    /// <summary>Resuelve una referencia ThemeDataColor (ColorId 0 = fondo, 1 = primer plano, 2+ = dataColors[n-2]).</summary>
    public ColorValue? ResolveThemeDataColor(int colorId)
    {
        if (colorId == 0) return GetColor("background") ?? new ColorValue(255, 255, 255);
        if (colorId == 1) return GetColor("foreground") ?? new ColorValue(0x25, 0x24, 0x23);
        var dc = DataColors;
        var i = colorId - 2;
        return i >= 0 && i < dc.Count ? dc[i] : null;
    }
}

public sealed record ThemeIssue(string Severity, string Path, string Message)
{
    public bool IsError => Severity == "Error";
}

public sealed record ThemeDifference(string Path, string? Left, string? Right);

/// <summary>Validación estructural local de temas (sin dependencia de Internet).</summary>
public static class ThemeValidator
{
    public static List<ThemeIssue> Validate(ThemeDocument theme)
    {
        var issues = new List<ThemeIssue>();
        var root = theme.Root;
        if (root["name"] is not JsonValue nv || !nv.TryGetValue<string>(out var name) || string.IsNullOrWhiteSpace(name))
            issues.Add(new("Error", "name", "El tema debe tener una propiedad 'name' de tipo texto."));
        if (root["dataColors"] is { } dc)
        {
            if (dc is not JsonArray arr) issues.Add(new("Error", "dataColors", "'dataColors' debe ser una lista de colores."));
            else
            {
                for (var i = 0; i < arr.Count; i++)
                    if (arr[i] is not JsonValue v || !v.TryGetValue<string>(out var s) || !ColorValue.IsHexColor(s))
                        issues.Add(new("Error", $"dataColors[{i}]", "Debe ser un color HEX (#RRGGBB o #RRGGBBAA)."));
                if (arr.Count == 0) issues.Add(new("Advertencia", "dataColors", "La lista de colores de datos está vacía."));
            }
        }
        foreach (var key in ThemeDocument.ColorKeys)
        {
            if (root[key] is null) continue;
            if (root[key] is not JsonValue v || !v.TryGetValue<string>(out var s) || !ColorValue.IsHexColor(s))
                issues.Add(new("Error", key, "Debe ser un color HEX."));
        }
        foreach (var key in new[] { "textClasses", "visualStyles" })
            if (root[key] is { } n && n is not JsonObject)
                issues.Add(new("Error", key, $"'{key}' debe ser un objeto."));
        if (root["visualStyles"] is JsonObject vs)
        {
            foreach (var (visual, selectors) in vs)
            {
                if (selectors is not JsonObject so) { issues.Add(new("Error", $"visualStyles.{visual}", "Debe ser un objeto de selectores.")); continue; }
                foreach (var (sel, cards) in so)
                    if (cards is not JsonObject) issues.Add(new("Error", $"visualStyles.{visual}.{sel}", "Debe ser un objeto de tarjetas de formato."));
            }
        }
        if (root["textClasses"] is JsonObject tc)
            foreach (var (cls, def) in tc)
            {
                if (def is not JsonObject d) { issues.Add(new("Error", $"textClasses.{cls}", "Debe ser un objeto.")); continue; }
                if (d["color"] is JsonValue cv && cv.TryGetValue<string>(out var cs) && !ColorValue.IsHexColor(cs))
                    issues.Add(new("Error", $"textClasses.{cls}.color", "Debe ser un color HEX."));
                if (d["fontSize"] is JsonValue fv && !fv.TryGetValue<double>(out _))
                    issues.Add(new("Error", $"textClasses.{cls}.fontSize", "Debe ser numérico."));
            }
        var known = new HashSet<string>(ThemeDocument.ColorKeys.Concat(["name", "dataColors", "textClasses", "visualStyles", "$schema"]), StringComparer.Ordinal);
        foreach (var (k, _) in root)
            if (!known.Contains(k)) issues.Add(new("Información", k, "Propiedad no reconocida: se conservará intacta."));
        return issues;
    }

    public static List<ThemeDifference> Compare(ThemeDocument left, ThemeDocument right)
    {
        var diffs = new List<ThemeDifference>();
        void Walk(JsonNode? a, JsonNode? b, string path)
        {
            if (a is JsonObject oa && b is JsonObject ob)
            {
                foreach (var key in oa.Select(k => k.Key).Union(ob.Select(k => k.Key)).Distinct())
                    Walk(oa[key], ob[key], path.Length == 0 ? key : $"{path}.{key}");
                return;
            }
            if (a is JsonArray aa && b is JsonArray ab)
            {
                for (var i = 0; i < Math.Max(aa.Count, ab.Count); i++)
                    Walk(i < aa.Count ? aa[i] : null, i < ab.Count ? ab[i] : null, $"{path}[{i}]");
                return;
            }
            var sa = a?.ToJsonString(); var sb = b?.ToJsonString();
            if (sa != sb) diffs.Add(new ThemeDifference(path, sa, sb));
        }
        Walk(left.Root, right.Root, "");
        return diffs;
    }

    /// <summary>Combina dos temas: las propiedades del superpuesto prevalecen; el resto se conserva.</summary>
    public static ThemeDocument Merge(ThemeDocument baseTheme, ThemeDocument overlay)
    {
        var result = baseTheme.Clone();
        void Merge(JsonObject target, JsonObject source)
        {
            foreach (var (k, v) in source)
            {
                if (v is JsonObject so && target[k] is JsonObject to) Merge(to, so);
                else target[k] = v?.DeepClone();
            }
        }
        Merge(result.Root, overlay.Root);
        return result;
    }
}
