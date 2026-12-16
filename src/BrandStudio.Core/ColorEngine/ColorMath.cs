namespace BrandStudio.Core.ColorEngine;

public readonly record struct OkLab(double L, double A, double B)
{
    public double Chroma => Math.Sqrt(A * A + B * B);
    public double HueDegrees { get { var h = Math.Atan2(B, A) * 180 / Math.PI; return h < 0 ? h + 360 : h; } }
}

public readonly record struct OkLch(double L, double C, double H);

public readonly record struct CieLab(double L, double A, double B);

/// <summary>Conversión entre espacios de color, distancias perceptuales y contraste WCAG 2.2.</summary>
public static class ColorMath
{
    public static double SrgbToLinear(double c) => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    public static double LinearToSrgb(double c) => c <= 0.0031308 ? 12.92 * c : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;

    public static OkLab ToOkLab(ColorValue c)
    {
        double r = SrgbToLinear(c.R / 255.0), g = SrgbToLinear(c.G / 255.0), b = SrgbToLinear(c.B / 255.0);
        var l = Math.Cbrt(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
        var m = Math.Cbrt(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
        var s = Math.Cbrt(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
        return new OkLab(
            0.2104542553 * l + 0.7936177850 * m - 0.0040720468 * s,
            1.9779984951 * l - 2.4285922050 * m + 0.4505937099 * s,
            0.0259040371 * l + 0.7827717662 * m - 0.8086757660 * s);
    }

    public static ColorValue FromOkLab(OkLab lab, byte alpha = 255)
    {
        var l = Math.Pow(lab.L + 0.3963377774 * lab.A + 0.2158037573 * lab.B, 3);
        var m = Math.Pow(lab.L - 0.1055613458 * lab.A - 0.0638541728 * lab.B, 3);
        var s = Math.Pow(lab.L - 0.0894841775 * lab.A - 1.2914855480 * lab.B, 3);
        var r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
        var g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
        var b = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;
        static byte To8(double v) => (byte)Math.Round(Math.Clamp(LinearToSrgb(Math.Clamp(v, 0, 1)), 0, 1) * 255);
        return new ColorValue(To8(r), To8(g), To8(b), alpha);
    }

    public static OkLch ToOkLch(ColorValue c)
    {
        var lab = ToOkLab(c);
        return new OkLch(lab.L, lab.Chroma, lab.HueDegrees);
    }

    /// <summary>Convierte de OKLCH a sRGB reduciendo el croma hasta entrar en gama.</summary>
    public static ColorValue FromOkLch(OkLch lch, byte alpha = 255)
    {
        var c = lch.C;
        for (var i = 0; i < 40; i++)
        {
            var rad = lch.H * Math.PI / 180;
            var lab = new OkLab(Math.Clamp(lch.L, 0, 1), c * Math.Cos(rad), c * Math.Sin(rad));
            if (InGamut(lab) || c <= 0.0005) return FromOkLab(lab, alpha);
            c *= 0.92;
        }
        return FromOkLab(new OkLab(lch.L, 0, 0), alpha);
    }

    private static bool InGamut(OkLab lab)
    {
        var l = Math.Pow(lab.L + 0.3963377774 * lab.A + 0.2158037573 * lab.B, 3);
        var m = Math.Pow(lab.L - 0.1055613458 * lab.A - 0.0638541728 * lab.B, 3);
        var s = Math.Pow(lab.L - 0.0894841775 * lab.A - 1.2914855480 * lab.B, 3);
        var r = 4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s;
        var g = -1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s;
        var b = -0.0041960863 * l - 0.7034186147 * m + 1.7076147010 * s;
        const double eps = 0.0001;
        return r >= -eps && r <= 1 + eps && g >= -eps && g <= 1 + eps && b >= -eps && b <= 1 + eps;
    }

    /// <summary>Distancia euclídea en OKLab (ΔE OK). ~0.02 es apenas perceptible.</summary>
    public static double DeltaEOk(ColorValue a, ColorValue b)
    {
        var x = ToOkLab(a); var y = ToOkLab(b);
        return Math.Sqrt(Math.Pow(x.L - y.L, 2) + Math.Pow(x.A - y.A, 2) + Math.Pow(x.B - y.B, 2));
    }

    public static CieLab ToCieLab(ColorValue c)
    {
        double r = SrgbToLinear(c.R / 255.0), g = SrgbToLinear(c.G / 255.0), b = SrgbToLinear(c.B / 255.0);
        var x = (0.4124564 * r + 0.3575761 * g + 0.1804375 * b) / 0.95047;
        var y = 0.2126729 * r + 0.7151522 * g + 0.0721750 * b;
        var z = (0.0193339 * r + 0.1191920 * g + 0.9503041 * b) / 1.08883;
        static double F(double t) => t > 216.0 / 24389 ? Math.Cbrt(t) : (24389.0 / 27 * t + 16) / 116;
        double fx = F(x), fy = F(y), fz = F(z);
        return new CieLab(116 * fy - 16, 500 * (fx - fy), 200 * (fy - fz));
    }

    /// <summary>ΔE CIEDE2000.</summary>
    public static double DeltaE2000(ColorValue c1, ColorValue c2)
    {
        var l1 = ToCieLab(c1); var l2 = ToCieLab(c2);
        double avgL = (l1.L + l2.L) / 2;
        double c1a = Math.Sqrt(l1.A * l1.A + l1.B * l1.B), c2a = Math.Sqrt(l2.A * l2.A + l2.B * l2.B);
        double avgC = (c1a + c2a) / 2;
        double g = 0.5 * (1 - Math.Sqrt(Math.Pow(avgC, 7) / (Math.Pow(avgC, 7) + Math.Pow(25, 7))));
        double a1p = l1.A * (1 + g), a2p = l2.A * (1 + g);
        double c1p = Math.Sqrt(a1p * a1p + l1.B * l1.B), c2p = Math.Sqrt(a2p * a2p + l2.B * l2.B);
        double avgCp = (c1p + c2p) / 2;
        double h1p = Math.Atan2(l1.B, a1p) * 180 / Math.PI; if (h1p < 0) h1p += 360;
        double h2p = Math.Atan2(l2.B, a2p) * 180 / Math.PI; if (h2p < 0) h2p += 360;
        double avgHp = Math.Abs(h1p - h2p) > 180 ? (h1p + h2p + 360) / 2 : (h1p + h2p) / 2;
        double t = 1 - 0.17 * Math.Cos(Rad(avgHp - 30)) + 0.24 * Math.Cos(Rad(2 * avgHp)) + 0.32 * Math.Cos(Rad(3 * avgHp + 6)) - 0.20 * Math.Cos(Rad(4 * avgHp - 63));
        double dhp = h2p - h1p;
        if (Math.Abs(dhp) > 180) dhp += h2p <= h1p ? 360 : -360;
        double dLp = l2.L - l1.L, dCp = c2p - c1p, dHp = 2 * Math.Sqrt(c1p * c2p) * Math.Sin(Rad(dhp / 2));
        double sl = 1 + 0.015 * Math.Pow(avgL - 50, 2) / Math.Sqrt(20 + Math.Pow(avgL - 50, 2));
        double sc = 1 + 0.045 * avgCp, sh = 1 + 0.015 * avgCp * t;
        double dTheta = 30 * Math.Exp(-Math.Pow((avgHp - 275) / 25, 2));
        double rc = 2 * Math.Sqrt(Math.Pow(avgCp, 7) / (Math.Pow(avgCp, 7) + Math.Pow(25, 7)));
        double rt = -rc * Math.Sin(Rad(2 * dTheta));
        return Math.Sqrt(Math.Pow(dLp / sl, 2) + Math.Pow(dCp / sc, 2) + Math.Pow(dHp / sh, 2) + rt * (dCp / sc) * (dHp / sh));
        static double Rad(double d) => d * Math.PI / 180;
    }

    /// <summary>Luminancia relativa WCAG 2.2.</summary>
    public static double RelativeLuminance(ColorValue c) =>
        0.2126 * SrgbToLinear(c.R / 255.0) + 0.7152 * SrgbToLinear(c.G / 255.0) + 0.0722 * SrgbToLinear(c.B / 255.0);

    /// <summary>Compone un color con transparencia sobre un fondo opaco.</summary>
    public static ColorValue Composite(ColorValue fg, ColorValue bg)
    {
        if (!fg.HasAlpha) return fg;
        var a = fg.A / 255.0;
        return new ColorValue((byte)Math.Round(fg.R * a + bg.R * (1 - a)), (byte)Math.Round(fg.G * a + bg.G * (1 - a)), (byte)Math.Round(fg.B * a + bg.B * (1 - a)));
    }

    /// <summary>Ratio de contraste WCAG 2.2 (1..21).</summary>
    public static double ContrastRatio(ColorValue fg, ColorValue bg)
    {
        bg = bg.HasAlpha ? Composite(bg, new ColorValue(255, 255, 255)) : bg;
        fg = Composite(fg, bg);
        var l1 = RelativeLuminance(fg); var l2 = RelativeLuminance(bg);
        return (Math.Max(l1, l2) + 0.05) / (Math.Min(l1, l2) + 0.05);
    }

    /// <summary>Busca el color más próximo a <paramref name="fg"/> (mismo tono) que alcance el ratio indicado sobre <paramref name="bg"/>.</summary>
    public static ColorValue SuggestAccessible(ColorValue fg, ColorValue bg, double ratio)
    {
        if (ContrastRatio(fg, bg) >= ratio) return fg;
        var lch = ToOkLch(fg);
        var bgDark = RelativeLuminance(bg) < 0.4;
        ColorValue best = bgDark ? new ColorValue(255, 255, 255) : new ColorValue(0, 0, 0);
        for (var step = 1; step <= 100; step++)
        {
            var l = bgDark ? lch.L + step * 0.01 : lch.L - step * 0.01;
            if (l < 0 || l > 1) break;
            var candidate = FromOkLch(lch with { L = l }, fg.A);
            if (ContrastRatio(candidate, bg) >= ratio) { best = candidate; break; }
        }
        return best;
    }

    /// <summary>
    /// Tono derivado de un color del tema (propiedad Percent de ThemeDataColor): un porcentaje positivo aclara hacia
    /// el blanco y uno negativo oscurece hacia el negro. Ejemplo: #FE5B00 con +0,6 → #FFBD99.
    /// </summary>
    public static ColorValue ApplyThemePercent(ColorValue c, double percent)
    {
        var p = Math.Clamp(percent, -1, 1);
        static byte Ch(byte v, double p) => (byte)Math.Clamp(Math.Round(p >= 0 ? v + (255 - v) * p : v * (1 + p), MidpointRounding.AwayFromZero), 0, 255);
        return new ColorValue(Ch(c.R, p), Ch(c.G, p), Ch(c.B, p), c.A);
    }

    public static bool IsNeutral(ColorValue c, double chromaThreshold = 0.025) => ToOkLab(c).Chroma < chromaThreshold;
    public static bool IsNearWhite(ColorValue c) => ToOkLab(c).L > 0.96 && IsNeutral(c, 0.03);
    public static bool IsNearBlack(ColorValue c) => ToOkLab(c).L < 0.2 && IsNeutral(c, 0.04);
}
