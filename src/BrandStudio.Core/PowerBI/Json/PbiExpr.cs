using System.Text.Json.Nodes;

namespace BrandStudio.Core.PowerBI.Json;

/// <summary>Utilidades para expresiones de propiedades de Power BI (<c>{"expr":{"Literal":{"Value":"'texto'"}}}</c>).</summary>
public static class PbiExpr
{
    /// <summary>Devuelve el nodo Literal.Value de una propiedad si es un literal.</summary>
    public static JsonValue? GetLiteralValueNode(JsonNode? property)
    {
        if (property is not JsonObject o) return null;
        if (o["expr"] is JsonObject expr && expr["Literal"] is JsonObject lit && lit["Value"] is JsonValue v) return v;
        if (o["Literal"] is JsonObject lit2 && lit2["Value"] is JsonValue v2) return v2;
        return null;
    }

    /// <summary>Decodifica un literal de cadena de Power BI ('texto' con comillas simples escapadas como '').</summary>
    public static bool TryDecodeStringLiteral(string? raw, out string value)
    {
        value = string.Empty;
        if (raw is null || raw.Length < 2 || raw[0] != '\'' || raw[^1] != '\'') return false;
        value = raw[1..^1].Replace("''", "'");
        return true;
    }

    public static string EncodeStringLiteral(string value) => "'" + value.Replace("'", "''") + "'";

    public static string? GetStringLiteral(JsonNode? property)
    {
        var v = GetLiteralValueNode(property);
        if (v is null || !v.TryGetValue<string>(out var raw)) return null;
        return TryDecodeStringLiteral(raw, out var s) ? s : null;
    }

    public static bool? GetBoolLiteral(JsonNode? property)
    {
        var v = GetLiteralValueNode(property);
        if (v is null || !v.TryGetValue<string>(out var raw)) return null;
        return raw switch { "true" => true, "false" => false, _ => null };
    }

    public static double? GetNumberLiteral(JsonNode? property)
    {
        var v = GetLiteralValueNode(property);
        if (v is null || !v.TryGetValue<string>(out var raw)) return null;
        raw = raw.TrimEnd('D', 'L', 'M', 'd', 'l', 'm');
        return double.TryParse(raw, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    /// <summary>Lee <c>objects.&lt;objectName&gt;[*].properties.&lt;prop&gt;</c> devolviendo la primera aparición sin selector.</summary>
    public static JsonNode? GetObjectProperty(JsonObject? objects, string objectName, string propertyName)
    {
        if (objects?[objectName] is not JsonArray arr) return null;
        JsonNode? fallback = null;
        foreach (var item in arr)
        {
            if (item is not JsonObject io || io["properties"] is not JsonObject props) continue;
            if (props[propertyName] is { } p)
            {
                if (io["selector"] is null) return p;
                fallback ??= p;
            }
        }
        return fallback;
    }

    /// <summary>Devuelve un literal de color HEX desde una propiedad de color (<c>{"solid":{"color":{"expr":...}}}</c>).</summary>
    public static string? GetSolidColorHex(JsonNode? colorProperty)
    {
        if (colorProperty is not JsonObject o) return null;
        var inner = o["solid"]?["color"] ?? o;
        return GetStringLiteral(inner);
    }
}
