using System.Globalization;
using System.Text.RegularExpressions;

namespace BrandStudio.Core.ColorEngine;

/// <summary>Color sRGB con canal alfa. Inmutable.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(ColorValueJsonConverter))]
public readonly record struct ColorValue(byte R, byte G, byte B, byte A = 255)
{
    private static readonly Regex HexRx = new(@"^#?(?<h>[0-9a-fA-F]{3}|[0-9a-fA-F]{4}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$", RegexOptions.Compiled);
    private static readonly Regex RgbRx = new(@"^rgba?\(\s*(?<r>\d{1,3})\s*,\s*(?<g>\d{1,3})\s*,\s*(?<b>\d{1,3})\s*(,\s*(?<a>[0-9.]+)\s*)?\)$", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public bool HasAlpha => A != 255;

    /// <summary>HEX en mayúsculas sin alfa: #RRGGBB.</summary>
    public string Hex => $"#{R:X2}{G:X2}{B:X2}";

    /// <summary>HEX con alfa cuando no es opaco: #RRGGBBAA.</summary>
    public string HexWithAlpha => HasAlpha ? $"#{R:X2}{G:X2}{B:X2}{A:X2}" : Hex;

    public override string ToString() => HexWithAlpha;

    public ColorValue WithAlpha(byte a) => this with { A = a };

    public static bool TryParse(string? text, out ColorValue color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        var m = HexRx.Match(text);
        if (m.Success)
        {
            var h = m.Groups["h"].Value;
            if (h.Length is 3 or 4) h = string.Concat(h.Select(c => new string(c, 2)));
            var r = byte.Parse(h[..2], NumberStyles.HexNumber);
            var g = byte.Parse(h[2..4], NumberStyles.HexNumber);
            var b = byte.Parse(h[4..6], NumberStyles.HexNumber);
            var a = h.Length == 8 ? byte.Parse(h[6..8], NumberStyles.HexNumber) : (byte)255;
            color = new ColorValue(r, g, b, a);
            return true;
        }
        m = RgbRx.Match(text);
        if (m.Success)
        {
            int r = int.Parse(m.Groups["r"].Value), g = int.Parse(m.Groups["g"].Value), b = int.Parse(m.Groups["b"].Value);
            if (r > 255 || g > 255 || b > 255) return false;
            byte a = 255;
            if (m.Groups["a"].Success && double.TryParse(m.Groups["a"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var af))
                a = (byte)Math.Round(Math.Clamp(af <= 1 ? af * 255 : af, 0, 255));
            color = new ColorValue((byte)r, (byte)g, (byte)b, a);
            return true;
        }
        return false;
    }

    public static ColorValue Parse(string text) =>
        TryParse(text, out var c) ? c : throw new FormatException($"Color no válido: {text}");

    /// <summary>Indica si el texto tiene forma de color HEX (con o sin alfa).</summary>
    public static bool IsHexColor(string? text) => text != null && text.StartsWith('#') && HexRx.IsMatch(text);

    /// <summary>Formatea el nuevo color preservando la forma del original (alfa y prefijo).</summary>
    public string FormatLike(string original)
    {
        if (TryParse(original, out var o))
        {
            var withAlpha = HasAlpha ? this : this with { A = o.A };
            var isLong = original.TrimStart('#').Length is 8 or 4;
            return isLong ? $"#{withAlpha.R:X2}{withAlpha.G:X2}{withAlpha.B:X2}{withAlpha.A:X2}" : withAlpha.HasAlpha ? withAlpha.HexWithAlpha : withAlpha.Hex;
        }
        return HexWithAlpha;
    }
}

/// <summary>Serializa los colores como cadenas HEX (#RRGGBB o #RRGGBBAA).</summary>
public sealed class ColorValueJsonConverter : System.Text.Json.Serialization.JsonConverter<ColorValue>
{
    public override ColorValue Read(ref System.Text.Json.Utf8JsonReader reader, Type typeToConvert, System.Text.Json.JsonSerializerOptions options)
    {
        var s = reader.GetString();
        return s != null && ColorValue.TryParse(s, out var c) ? c : throw new System.Text.Json.JsonException($"Color no válido: {s}");
    }

    public override void Write(System.Text.Json.Utf8JsonWriter writer, ColorValue value, System.Text.Json.JsonSerializerOptions options)
        => writer.WriteStringValue(value.A == 255 ? value.Hex : value.HexWithAlpha);
}
