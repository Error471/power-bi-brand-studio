using BrandStudio.Core.PowerBI;
namespace BrandStudio.Core.ColorEngine;

/// <summary>Paleta corporativa (método 2).</summary>
public sealed class CorporatePalette
{
    public ColorValue Primary { get; set; } = new(0x1F, 0x4E, 0x79);
    public ColorValue Secondary { get; set; } = new(0x2E, 0x75, 0xB6);
    public List<ColorValue> Tertiary { get; set; } = [];
    public List<ColorValue> Accents { get; set; } = [];
    public ColorValue Background { get; set; } = new(0xFF, 0xFF, 0xFF);
    public ColorValue Surface { get; set; } = new(0xF7, 0xF8, 0xFA);
    public ColorValue TextPrimary { get; set; } = new(0x1F, 0x29, 0x37);
    public ColorValue TextSecondary { get; set; } = new(0x64, 0x74, 0x8B);
    public List<ColorValue> Series { get; set; } = [];

    /// <summary>Colores con función de marca, en orden de prioridad (para correspondencias automáticas).</summary>
    public List<ColorValue> BrandColors()
    {
        var list = new List<ColorValue> { Primary, Secondary };
        list.AddRange(Tertiary);
        list.AddRange(Accents);
        list.AddRange(Series);
        return list.Distinct().ToList();
    }

    /// <summary>Serie de colores de datos: la definida o, si falta, generada a partir de la marca.</summary>
    public List<ColorValue> EffectiveSeries(int count = 10)
    {
        if (Series.Count >= 2) return Series.Take(count).ToList();
        var baseColors = BrandColors();
        var result = new List<ColorValue>(baseColors);
        var i = 0;
        while (result.Count < count && baseColors.Count > 0)
        {
            var b = baseColors[i % baseColors.Count];
            var lch = ColorMath.ToOkLch(b);
            var round = i / baseColors.Count + 1;
            var l = round % 2 == 1 ? Math.Min(0.92, lch.L + 0.14 * round) : Math.Max(0.25, lch.L - 0.1 * round);
            result.Add(ColorMath.FromOkLch(lch with { L = l }));
            i++;
        }
        return result.Take(count).ToList();
    }
}

public sealed record ColorSuggestion(ColorValue Source, ColorValue Target, double Confidence, string Reason);

public static class PaletteTools
{
    /// <summary>
    /// Gama de series: <paramref name="count"/> colores para la tercera serie y siguientes de un visual, de la misma familia
    /// cromática que el principal y el secundario. Los candidatos recorren el tono y el croma del principal al secundario
    /// (por el arco de tono más corto) con varias luminosidades; se eligen uno a uno los que más se distinguen de los ya
    /// elegidos (empezando por el principal y el secundario). Con colores muy distintos (p. ej. azul y verde) salen azules,
    /// turquesas y verdes; con dos tonos del mismo color, variantes claras y oscuras de ese color. Determinista.
    /// </summary>
    public static List<ColorValue> SeriesRange(ColorValue primary, ColorValue secondary, int count)
    {
        var p = ColorMath.ToOkLch(primary);
        var s = ColorMath.ToOkLch(secondary);
        // Un color sin croma no tiene tono propio: toma el del otro
        var hp = p.C < 0.02 ? s.H : p.H;
        var hs = s.C < 0.02 ? hp : s.H;
        var dh = ((hs - hp) % 360 + 540) % 360 - 180; // arco más corto, en (−180, 180]
        var chroma = Math.Max(p.C, s.C);
        var candidates = new List<(ColorValue Color, double T, double L)>();
        // Con dos tonos del mismo color, un leve giro de tono (±8°) dentro de la familia da más variantes distinguibles
        var spread = Math.Abs(dh) < 30 ? new[] { 0.0, -8.0, 8.0 } : [0.0];
        foreach (var t in new[] { 0.0, 0.2, 0.35, 0.5, 0.65, 0.8, 1.0 })
            foreach (var l in new[] { 0.32, 0.39, 0.46, 0.53, 0.6, 0.67, 0.74, 0.81, 0.88 })
                foreach (var jitter in spread)
                {
                    var c = p.C + (s.C - p.C) * t;
                    if (p.C >= 0.02 && s.C >= 0.02) c = Math.Max(c, chroma * 0.55); // sin grises entre dos colores vivos
                    candidates.Add((ColorMath.FromOkLch(new OkLch(l, c, (hp + dh * t + jitter + 720) % 360)), t, l));
                }
        var chosen = new List<ColorValue> { primary with { A = 255 }, secondary with { A = 255 } };
        var result = new List<ColorValue>();
        var midL = (p.L + s.L) / 2;
        // Primero los colores más centrales de la familia (tono intermedio, luminosidad media) que se distingan bien de los ya
        // elegidos; si ya no quedan, el que más se distinga
        var minDistance = 0.09;
        while (result.Count < count)
        {
            var scored = candidates.Where(x => !chosen.Contains(x.Color))
                .Select(x => (x.Color, Dist: chosen.Min(c => ColorMath.DeltaEOk(c, x.Color)), Central: -0.6 * Math.Abs(x.T - 0.5) - Math.Abs(x.L - midL)))
                .ToList();
            if (scored.Count == 0) break;
            var pick = scored.Where(x => x.Dist >= minDistance).OrderByDescending(x => x.Central).ThenByDescending(x => x.Dist).ThenBy(x => x.Color.Hex, StringComparer.Ordinal)
                .Select(x => x.Color).FirstOrDefault();
            if (pick == default) pick = scored.OrderByDescending(x => x.Dist).ThenBy(x => x.Color.Hex, StringComparer.Ordinal).First().Color;
            chosen.Add(pick);
            result.Add(pick);
        }
        return result;
    }

    /// <summary>Genera variantes más claras y más oscuras manteniendo tono y croma (OKLCH).</summary>
    public static List<ColorValue> Variants(ColorValue c, int lighter = 3, int darker = 3)
    {
        var lch = ColorMath.ToOkLch(c);
        var result = new List<ColorValue>();
        for (var i = lighter; i >= 1; i--)
        {
            var t = i / (double)(lighter + 1);
            var l = lch.L + (0.97 - lch.L) * t;
            result.Add(ColorMath.FromOkLch(new OkLch(l, lch.C * (1 - t * 0.7), lch.H)));
        }
        result.Add(c);
        for (var i = 1; i <= darker; i++)
        {
            var t = i / (double)(darker + 1);
            var l = lch.L - (lch.L - 0.18) * t;
            result.Add(ColorMath.FromOkLch(new OkLch(l, lch.C * (1 - t * 0.25), lch.H)));
        }
        return result;
    }

    /// <summary>Colores complementarios / análogos a partir de un color base.</summary>
    public static List<ColorValue> Harmonies(ColorValue c)
    {
        var lch = ColorMath.ToOkLch(c);
        return new[] { 30.0, -30.0, 180.0, 150.0, 210.0 }
            .Select(d => ColorMath.FromOkLch(lch with { H = (lch.H + d + 360) % 360 }))
            .ToList();
    }

    /// <summary>
    /// Propone correspondencias entre los colores originales (por frecuencia) y la paleta nueva
    /// usando función visual (fondo, texto, datos), luminosidad y saturación en OKLab.
    /// </summary>
    private static readonly HashSet<FormatPart> TextParts =
        [FormatPart.Titles, FormatPart.Subtitles, FormatPart.DataLabels, FormatPart.Axes, FormatPart.Legends, FormatPart.Text, FormatPart.Headers];

    public static List<ColorSuggestion> SuggestMapping(IReadOnlyList<ColorInventoryEntry> source, CorporatePalette palette)
    {
        var suggestions = new List<ColorSuggestion>();
        var brand = palette.EffectiveSeries(Math.Max(8, palette.BrandColors().Count));
        var usedBrand = new Dictionary<ColorValue, int>();
        var candidates = source.Where(e => e.Semantic is SemanticClass.Corporate or SemanticClass.Neutral).ToList();
        // Colores con mayor peso primero: los más frecuentes reciben los colores principales
        var chromatic = candidates.Where(e => !ColorMath.IsNeutral(e.Color)).OrderByDescending(e => e.TotalCount).ToList();
        var neutrals = candidates.Where(e => ColorMath.IsNeutral(e.Color)).ToList();

        foreach (var e in neutrals)
        {
            var lab = ColorMath.ToOkLab(e.Color);
            ColorValue? target = null; string reason = "";
            if (lab.L > 0.97) continue; // blanco puro: se mantiene
            if (lab.L > 0.9) { target = palette.Surface; reason = "Gris muy claro → color de superficie"; }
            else if (lab.L < 0.35) { target = palette.TextPrimary; reason = "Neutro oscuro → texto principal"; }
            else if (lab.L < 0.65) { target = palette.TextSecondary; reason = "Neutro medio → texto secundario"; }
            if (target is { } t && t != e.Color) suggestions.Add(new ColorSuggestion(e.Color, t, 0.55, reason));
        }

        var i = 0;
        foreach (var e in chromatic)
        {
            var srcLab = ColorMath.ToOkLab(e.Color);
            // Clasificación por luminosidad: muy claros → variantes claras del principal; resto → serie de marca
            if (srcLab.L > 0.88)
            {
                var light = Variants(palette.Primary, 3, 0)[0];
                suggestions.Add(new ColorSuggestion(e.Color, light, 0.6, "Tono muy claro (fondo/acento suave) → variante clara del color principal"));
                continue;
            }
            // Función visual: un color oscuro usado sobre todo en textos se trata como color de texto
            var located = e.Occurrences.Where(o => o.Part != FormatPart.Other && o.Kind != ColorOccurrenceKind.ThemeDefinition).ToList();
            var textShare = located.Count == 0 ? 0 : located.Count(o => TextParts.Contains(o.Part)) / (double)located.Count;
            var srcChroma = ColorMath.ToOkLch(e.Color).C;
            if (srcLab.L < 0.4 && (textShare >= 0.4 || srcChroma < 0.08))
            {
                if (palette.TextPrimary != e.Color)
                    suggestions.Add(new ColorSuggestion(e.Color, palette.TextPrimary, 0.75, textShare >= 0.4 ? "Color oscuro usado principalmente en textos → texto principal" : "Tono muy oscuro y poco saturado → texto principal"));
                continue;
            }
            // Elegir el color de marca con luminosidad más parecida entre los menos usados
            var best = brand
                .Select((b, idx) => (b, idx, score: Math.Abs(ColorMath.ToOkLab(b).L - srcLab.L) * 1.5 + (usedBrand.GetValueOrDefault(b) * 0.25) + idx * 0.02))
                .OrderBy(x => x.score).First();
            usedBrand[best.b] = usedBrand.GetValueOrDefault(best.b) + 1;
            var conf = Math.Clamp(1 - Math.Abs(ColorMath.ToOkLab(best.b).L - srcLab.L) * 2, 0.35, 0.95);
            var role = i == 0 ? "Color más frecuente → color principal" : i == 1 ? "Segundo color más frecuente → secundario" : "Asignado por luminosidad y frecuencia";
            suggestions.Add(new ColorSuggestion(e.Color, i == 0 ? palette.Primary : i == 1 ? palette.Secondary : best.b, i < 2 ? 0.9 : conf, role));
            i++;
        }
        return suggestions;
    }

    /// <summary>Extrae los colores predominantes de un conjunto de píxeles RGBA mediante k-means en OKLab.</summary>
    public static List<(ColorValue Color, double Share)> ExtractDominant(ReadOnlySpan<byte> rgba, int count, bool excludeNeutrals, int seed = 7)
    {
        var samples = new List<OkLab>();
        var step = Math.Max(1, rgba.Length / 4 / 40000);
        for (var p = 0; p + 3 < rgba.Length; p += 4 * step)
        {
            if (rgba[p + 3] < 128) continue; // ignorar transparencia
            var c = new ColorValue(rgba[p], rgba[p + 1], rgba[p + 2]);
            if (excludeNeutrals && (ColorMath.IsNeutral(c, 0.035) || ColorMath.IsNearWhite(c) || ColorMath.IsNearBlack(c))) continue;
            samples.Add(ColorMath.ToOkLab(c));
        }
        if (samples.Count == 0) return [];
        count = Math.Clamp(count, 1, 16);
        var k = Math.Min(count + 2, samples.Count);
        var rnd = new Random(seed);
        // Inicialización k-means++
        var centers = new List<OkLab> { samples[rnd.Next(samples.Count)] };
        while (centers.Count < k)
        {
            var d = samples.Select(s => centers.Min(c => Dist(s, c))).ToArray();
            var total = d.Sum();
            if (total <= 0) break;
            var r = rnd.NextDouble() * total;
            var idx = 0;
            for (; idx < d.Length - 1 && (r -= d[idx]) > 0; idx++) { }
            centers.Add(samples[idx]);
        }
        var assign = new int[samples.Count];
        for (var iter = 0; iter < 25; iter++)
        {
            var changed = false;
            for (var s = 0; s < samples.Count; s++)
            {
                var best = 0; var bd = double.MaxValue;
                for (var c = 0; c < centers.Count; c++) { var dd = Dist(samples[s], centers[c]); if (dd < bd) { bd = dd; best = c; } }
                if (assign[s] != best) { assign[s] = best; changed = true; }
            }
            for (var c = 0; c < centers.Count; c++)
            {
                double l = 0, a = 0, b = 0; var n = 0;
                for (var s = 0; s < samples.Count; s++) if (assign[s] == c) { l += samples[s].L; a += samples[s].A; b += samples[s].B; n++; }
                if (n > 0) centers[c] = new OkLab(l / n, a / n, b / n);
            }
            if (!changed && iter > 0) break;
        }
        var clusters = centers.Select((c, idx) => (c, n: assign.Count(x => x == idx))).Where(x => x.n > 0).OrderByDescending(x => x.n).ToList();
        // Fusionar centros muy próximos
        var merged = new List<(OkLab c, int n)>();
        foreach (var cl in clusters)
        {
            var near = merged.FindIndex(m => Math.Sqrt(Dist(m.c, cl.c)) < 0.05);
            if (near >= 0) merged[near] = (merged[near].c, merged[near].n + cl.n);
            else merged.Add(cl);
        }
        var totalN = (double)samples.Count;
        return merged.Take(count).Select(m => (ColorMath.FromOkLab(m.c), m.n / totalN)).ToList();
        static double Dist(OkLab x, OkLab y) => (x.L - y.L) * (x.L - y.L) + (x.A - y.A) * (x.A - y.A) + (x.B - y.B) * (x.B - y.B);
    }

    /// <summary>Construye una paleta corporativa a partir de colores extraídos de un logotipo.</summary>
    public static CorporatePalette PaletteFromColors(IReadOnlyList<ColorValue> colors)
    {
        var p = new CorporatePalette();
        if (colors.Count == 0) return p;
        // Principal: el más saturado entre los dominantes con luminosidad media
        var ordered = colors.OrderByDescending(c => ColorMath.ToOkLch(c).C * (1 - Math.Abs(ColorMath.ToOkLab(c).L - 0.55))).ToList();
        p.Primary = ordered[0];
        p.Secondary = ordered.Count > 1 ? ordered[1] : Variants(ordered[0], 0, 2)[1];
        p.Accents = ordered.Skip(2).Take(3).ToList();
        if (p.Accents.Count == 0) p.Accents = Harmonies(p.Primary).Take(2).ToList();
        var primaryLch = ColorMath.ToOkLch(p.Primary);
        p.Surface = ColorMath.FromOkLch(new OkLch(0.975, Math.Min(0.01, primaryLch.C), primaryLch.H));
        p.TextPrimary = ColorMath.FromOkLch(new OkLch(0.25, Math.Min(0.03, primaryLch.C), primaryLch.H));
        p.TextSecondary = ColorMath.FromOkLch(new OkLch(0.5, Math.Min(0.03, primaryLch.C), primaryLch.H));
        p.Series = p.EffectiveSeries(8);
        return p;
    }

    /// <summary>Pares de colores de series demasiado parecidos (ΔE2000 &lt; umbral).</summary>
    public static List<(ColorValue A, ColorValue B, double DeltaE)> SimilarPairs(IReadOnlyList<ColorValue> series, double threshold = 10)
    {
        var result = new List<(ColorValue, ColorValue, double)>();
        for (var i = 0; i < series.Count; i++)
            for (var j = i + 1; j < series.Count; j++)
            {
                var d = ColorMath.DeltaE2000(series[i], series[j]);
                if (d < threshold) result.Add((series[i], series[j], d));
            }
        return result;
    }
}
