using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Themes;

namespace BrandStudio.App.ViewModels;

/// <summary>Creación de temas de Power BI a partir de paletas corporativas o colores extraídos.</summary>
public static class ThemesFactory
{
    /// <summary>Tema de informe con los colores de la paleta (los colores semánticos good/neutral/bad no se definen: se heredan del tema base).</summary>
    public static ThemeDocument FromPalette(string name, CorporatePalette palette)
    {
        var t = ThemeDocument.CreateEmpty(string.IsNullOrWhiteSpace(name) ? "Tema corporativo" : name.Trim());
        t.DataColors = palette.EffectiveSeries(10);
        t.SetColor("foreground", palette.TextPrimary);
        t.SetColor("foregroundNeutralSecondary", palette.TextSecondary);
        t.SetColor("background", palette.Background);
        t.SetColor("backgroundLight", palette.Surface);
        t.SetColor("tableAccent", palette.Primary);
        t.SetColor("hyperlink", palette.Primary);
        t.SetColor("firstLevelElements", palette.TextPrimary);
        t.SetColor("secondLevelElements", palette.TextSecondary);
        return t;
    }

    /// <summary>Tema de partida con una paleta equilibrada y neutra.</summary>
    public static ThemeDocument Blank(string name)
    {
        var t = ThemeDocument.CreateEmpty(name);
        t.DataColors = new[] { "#1F4E79", "#2E75B6", "#EAB308", "#64748B", "#0F766E", "#9333EA", "#C2410C", "#0EA5E9" }
            .Select(ColorValue.Parse).ToList();
        t.SetColor("foreground", ColorValue.Parse("#1F2937"));
        t.SetColor("background", ColorValue.Parse("#FFFFFF"));
        t.SetColor("tableAccent", ColorValue.Parse("#1F4E79"));
        return t;
    }
}
