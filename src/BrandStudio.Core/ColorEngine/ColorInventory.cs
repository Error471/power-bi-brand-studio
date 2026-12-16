using BrandStudio.Core.PowerBI;

namespace BrandStudio.Core.ColorEngine;

/// <summary>Función de un color en el informe, deducida de los visuales que lo usan.</summary>
public enum ColorRole { None, Primary, Secondary, Accent, Background, Text, Overlay, PrimaryShade, SecondaryShade, Border, SeriesRange }

/// <summary>Entrada agregada por color (tabla de colores detectados).</summary>
public sealed class ColorInventoryEntry
{
    public required ColorValue Color { get; init; }
    public string Hex => Color.Hex;
    public List<ColorOccurrence> Occurrences { get; } = [];
    public int ExplicitCount => Occurrences.Count(o => o.Kind is ColorOccurrenceKind.ExplicitLiteral or ColorOccurrenceKind.PlainHex);
    public int InheritedCount => Occurrences.Count(o => o.Kind == ColorOccurrenceKind.ThemeReference);
    public int ThemeCount => Occurrences.Count(o => o.Kind == ColorOccurrenceKind.ThemeDefinition);
    public int TotalCount => Occurrences.Count;
    public IReadOnlyList<string> Pages => Occurrences.Select(o => o.Location.PageName).Where(p => p != null).Distinct().ToList()!;
    public int VisualCount => Occurrences.Where(o => o.Location.VisualId != null).Select(o => o.Location.PageId + "/" + o.Location.VisualId).Distinct().Count();
    public IReadOnlyList<FormatPart> Parts => Occurrences.Select(o => o.Part).Distinct().ToList();
    public string PartsSummary => string.Join(", ", Parts.Select(VisualTypeCatalog.GetFormatPartName));

    /// <summary>
    /// Clasificación predominante del color. Un color se considera de estado solo si la mayoría de sus apariciones lo son;
    /// la protección se aplica igualmente aparición por aparición (véase <see cref="ProtectedCount"/>).
    /// </summary>
    public SemanticClass Semantic
    {
        get
        {
            if (Occurrences.Count == 0) return SemanticClass.Corporate;
            if (Occurrences.All(o => o.Semantic == SemanticClass.Conditional)) return SemanticClass.Conditional;
            if (Occurrences.All(o => o.Semantic is SemanticClass.Neutral or SemanticClass.Conditional)) return SemanticClass.Neutral;
            var sem = Occurrences.Count(o => o.Semantic == SemanticClass.Semantic);
            var amb = Occurrences.Count(o => o.Semantic == SemanticClass.Ambiguous);
            var n = Occurrences.Count;
            if (sem * 2 > n) return SemanticClass.Semantic;
            if ((sem + amb) * 2 > n) return SemanticClass.Ambiguous;
            return Occurrences.Any(o => o.Semantic == SemanticClass.Corporate) ? SemanticClass.Corporate : SemanticClass.Neutral;
        }
    }

    /// <summary>Apariciones que se protegerán por defecto (estado, ambiguas o en formato condicional).</summary>
    public int ProtectedCount => Occurrences.Count(o => o.Semantic is SemanticClass.Semantic or SemanticClass.Ambiguous || o.InConditionalFormatting);
    public int AmbiguousCount => Occurrences.Count(o => o.Semantic == SemanticClass.Ambiguous);

    public bool HasConditionalUsage => Occurrences.Any(o => o.Semantic == SemanticClass.Conditional);

    /// <summary>Visuales distintos que usan el color fuera del formato condicional (sin contar series que ya no están en su visual).</summary>
    public int StyleVisualCount => CountVisuals(Occurrences.Where(o => !o.InConditionalFormatting && o.IsLiveSeries));
    /// <summary>Formatos de series que ya no están en su visual (no se ven).</summary>
    public int HiddenSeriesCount => Occurrences.Count(o => !o.IsLiveSeries);
    /// <summary>
    /// Visuales distintos en los que el color pinta los datos (relleno de barras, columnas, sectores, áreas y puntos; también
    /// heredado del tema), fuera del formato condicional. No cuentan textos, bordes, sombras, fondos ni barras de datos de tablas.
    /// </summary>
    public int DataVisualCount => CountVisuals(Occurrences.Where(IsDataFill));

    /// <summary>Visuales distintos en los que el color pinta el texto de los valores (números y etiquetas).</summary>
    public int ValueTextVisualCount => CountVisuals(Occurrences.Where(IsValueText));

    /// <summary>
    /// Texto de los valores de un visual: colores de fuente y de etiquetas (etiquetas de datos, ejes, leyendas, títulos,
    /// tablas, tarjetas, segmentadores) y ejecuciones de texto de los cuadros de texto. No incluye el menú emergente del
    /// encabezado del visual ni el formato condicional.
    /// </summary>
    public static bool IsValueText(ColorOccurrence o)
    {
        if (o.InConditionalFormatting || !o.IsLiveSeries || o.Kind == ColorOccurrenceKind.ThemeDefinition) return false;
        var ob = o.ObjectName.ToLowerInvariant();
        var p = o.PropertyName.ToLowerInvariant();
        if (ob == "visualheadertooltip") return false;
        if (p.Contains("font") || p.Contains("labelcolor") || p.Contains("textcolor") || p == "titlecolor" || p == "detailcolor") return true;
        if (ob is "labels" or "datalabels" or "categorylabels" or "calloutvalue" or "detaillabels" && p == "color") return true;
        return ob == "general" && p == "paragraphs";
    }

    /// <summary>Apariciones visibles fuera del tema y del formato condicional.</summary>
    private IEnumerable<ColorOccurrence> StyleOccurrences => Occurrences.Where(o => !o.InConditionalFormatting && o.IsLiveSeries && o.Kind != ColorOccurrenceKind.ThemeDefinition);

    /// <summary>
    /// Color bloqueado: todas sus apariciones visibles están en la capa translúcida de las tablas de detalle o en visuales
    /// con los colores bloqueados en el informe. Se protege por defecto.
    /// </summary>
    public bool IsLocked => StyleOccurrences.Any() && StyleOccurrences.All(o => o.IsLocked);

    /// <summary>Visuales con los colores bloqueados que usan el color.</summary>
    public IReadOnlyList<string> LockedVisuals => Occurrences.Where(o => o.IsInLockedVisual).Select(o => o.Location.VisualLabel ?? o.Location.VisualId ?? "").Distinct().ToList();

    /// <summary>Explicación del bloqueo.</summary>
    public string LockReason
    {
        get
        {
            if (!IsLocked) return "";
            var parts = new List<string>();
            var overlays = Occurrences.Count(o => o.IsOverlayBackground);
            if (overlays > 0) parts.Add($"fondo translúcido que aparece al abrir una tabla de detalle ({overlays} {(overlays == 1 ? "capa" : "capas")})");
            if (LockedVisuals.Count > 0) parts.Add($"{(LockedVisuals.Count == 1 ? "visual con colores bloqueados" : "visuales con colores bloqueados")}: {string.Join(", ", LockedVisuals.Select(v => $"«{v}»"))}");
            return "Bloqueado: " + string.Join("; ", parts) + ".";
        }
    }

    /// <summary>Borde del visual (contenedor) o contorno de tablas y segmentadores; no el contorno de botones.</summary>
    public static bool IsBorder(ColorOccurrence o)
    {
        if (o.InConditionalFormatting || !o.IsLiveSeries || o.Kind == ColorOccurrenceKind.ThemeDefinition) return false;
        var ob = o.ObjectName.ToLowerInvariant();
        var p = o.PropertyName.ToLowerInvariant();
        return ob == "border" && p == "color" || p == "outlinecolor";
    }

    /// <summary>
    /// Color de una gama de series generada por la aplicación a partir del principal y el secundario
    /// (<see cref="PaletteTools.SeriesRange"/>): es un color de marca, no de estado.
    /// </summary>
    public bool IsGeneratedRange { get; set; }

    /// <summary>Posición del color en los colores de datos del tema (dataColors[n]); null si no es un color de datos del tema.</summary>
    public int? ThemeDataColorIndex => Occurrences.Where(o => o.Kind == ColorOccurrenceKind.ThemeDefinition && o.ThemeKey is { } k && k.StartsWith("dataColors[", StringComparison.Ordinal))
        .Select(o => int.TryParse(o.ThemeKey![11..^1], out var i) ? i : (int?)null).Where(i => i != null).Min();

    /// <summary>Visuales distintos cuyo borde o contorno usa el color.</summary>
    public int BorderVisualCount => CountVisuals(Occurrences.Where(IsBorder));

    public static bool IsDataFill(ColorOccurrence o) =>
        !o.InConditionalFormatting && o.IsLiveSeries && o.Part == FormatPart.DataColors && o.Kind != ColorOccurrenceKind.ThemeDefinition
        && !o.ObjectName.Equals("columnFormatting", StringComparison.OrdinalIgnoreCase);
    /// <summary>Función del color en el informe (véase <see cref="ColorInventory.AssignRoles"/>).</summary>
    public ColorRole Role { get; set; }
    /// <summary>Proporción de visuales del informe que usan el color fuera del formato condicional (0–1).</summary>
    public double VisualShare { get; set; }

    private static int CountVisuals(IEnumerable<ColorOccurrence> occ) =>
        occ.Where(o => o.Location.VisualId != null).Select(o => o.Location.PageId + "/" + o.Location.VisualId).Distinct().Count();

    public static string RoleLabel(ColorRole r) => r switch
    {
        ColorRole.Primary => "Principal",
        ColorRole.Secondary => "Secundario",
        ColorRole.Accent => "Acento",
        ColorRole.Background => "Fondo",
        ColorRole.Text => "Texto de los valores",
        ColorRole.Overlay => "Fondo translúcido de detalle",
        ColorRole.PrimaryShade => "Tono del principal",
        ColorRole.SecondaryShade => "Tono del secundario",
        ColorRole.Border => "Bordes",
        ColorRole.SeriesRange => "Gama de series",
        _ => "",
    };

    public string SemanticReason => Occurrences.FirstOrDefault(o => o.Semantic == Semantic)?.SemanticReason ?? "";

    public static string SemanticLabel(SemanticClass c) => c switch
    {
        SemanticClass.Corporate => "Corporativo",
        SemanticClass.Neutral => "Neutro",
        SemanticClass.Semantic => "Semántico (estado)",
        SemanticClass.Conditional => "Formato condicional",
        SemanticClass.Ambiguous => "Ambiguo · confirmar",
        _ => c.ToString(),
    };
}

public static class ColorInventory
{
    public static List<ColorInventoryEntry> Build(IEnumerable<ColorOccurrence> occurrences)
    {
        var map = new Dictionary<string, ColorInventoryEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var o in occurrences)
        {
            if (o.Color is not { } c) continue;
            var key = c.Hex;
            if (!map.TryGetValue(key, out var e)) map[key] = e = new ColorInventoryEntry { Color = c with { A = 255 } };
            e.Occurrences.Add(o);
        }
        return map.Values.OrderByDescending(e => e.TotalCount).ThenBy(e => e.Hex).ToList();
    }

    /// <summary>
    /// Deduce la función de cada color a partir de los visuales que lo usan (sin contar el formato condicional):
    /// los dos colores cromáticos que pintan los datos (barras, columnas, sectores…) en más visuales son el principal y el
    /// secundario;
    /// otros cromáticos presentes en al menos el 5 % de los visuales son acentos; el neutro claro más usado es el
    /// fondo, y el color que pinta números y etiquetas en más visuales (usado sobre todo como texto), el texto de los valores.
    /// </summary>
    public static void AssignRoles(IReadOnlyList<ColorInventoryEntry> entries, int totalVisuals)
    {
        foreach (var e in entries)
        {
            e.Role = ColorRole.None;
            e.VisualShare = totalVisuals > 0 ? Math.Min(1, e.StyleVisualCount / (double)totalVisuals) : 0;
        }
        var minVisuals = Math.Max(2, (int)Math.Ceiling(totalVisuals * 0.05));
        var chromatic = entries.Where(e => !ColorMath.IsNeutral(e.Color, 0.04) && e.StyleVisualCount > 0)
            .OrderByDescending(e => e.DataVisualCount).ThenByDescending(e => e.StyleVisualCount).ThenBy(e => e.Hex, StringComparer.Ordinal).ToList();
        // Tonos derivados (referencias al tema aclaradas u oscurecidas) y colores bloqueados no compiten por principal o secundario
        var main = chromatic.Where(e => e.DataVisualCount > 0 && !IsShadeOnly(e) && !e.IsLocked).Take(2).ToList();
        if (main.Count > 0) main[0].Role = ColorRole.Primary;
        if (main.Count > 1) main[1].Role = ColorRole.Secondary;
        // Capa translúcida de las tablas de detalle
        foreach (var e in entries.Where(e => e.Role == ColorRole.None && e.Occurrences.Any(o => o.IsOverlayBackground)
                     && e.Occurrences.Count(o => o.IsOverlayBackground) * 2 >= e.Occurrences.Count(o => !o.InConditionalFormatting && o.IsLiveSeries && o.Kind != ColorOccurrenceKind.ThemeDefinition && !o.IsInLockedVisual)))
            e.Role = ColorRole.Overlay;
        // Bordes: el color usado sobre todo en bordes de visuales y contornos de tablas (al menos 3 visuales)
        if (entries.Where(e => e.Role == ColorRole.None && e.BorderVisualCount >= 3
                && e.Occurrences.Count(ColorInventoryEntry.IsBorder) * 2 >= e.Occurrences.Count(o => !o.InConditionalFormatting && o.IsLiveSeries && o.Kind != ColorOccurrenceKind.ThemeDefinition))
                .OrderByDescending(e => e.BorderVisualCount).FirstOrDefault() is { } border)
            border.Role = ColorRole.Border;
        // Tonos del principal y del secundario: siguen a su color al cambiar el tema
        foreach (var e in entries.Where(e => e.Role == ColorRole.None && IsShadeOnly(e)))
        {
            var bases = e.Occurrences.Where(ColorInventoryEntry.IsDataFill).Select(o => o.ThemeBaseColor!.Value.Hex).Distinct().ToList();
            if (main.Count > 0 && bases.All(b => b == main[0].Hex)) e.Role = ColorRole.PrimaryShade;
            else if (main.Count > 1 && bases.All(b => b == main[1].Hex)) e.Role = ColorRole.SecondaryShade;
        }
        foreach (var e in chromatic.Where(e => e.Role == ColorRole.None && !e.IsLocked && e.StyleVisualCount >= minVisuals)
                     .OrderByDescending(e => e.StyleVisualCount).Take(3))
            e.Role = ColorRole.Accent;
        // Gama de series: colores de datos del tema a partir del tercero (la tercera serie y siguientes de los visuales)
        foreach (var e in entries.Where(e => e.Role == ColorRole.None && e.ThemeDataColorIndex >= 2 && !ColorMath.IsNeutral(e.Color, 0.04)))
            e.Role = ColorRole.SeriesRange;
        // ¿La gama del tema es la que genera la aplicación a partir del principal y el secundario?
        foreach (var e in entries) e.IsGeneratedRange = false;
        var range = entries.Where(e => e.Role == ColorRole.SeriesRange).ToList();
        if (main.Count == 2 && range.Count > 0)
        {
            var generated = PaletteTools.SeriesRange(main[0].Color, main[1].Color, range.Max(e => e.ThemeDataColorIndex!.Value) - 1);
            foreach (var e in range)
                e.IsGeneratedRange = e.ThemeDataColorIndex!.Value - 2 < generated.Count && generated[e.ThemeDataColorIndex.Value - 2].Hex == e.Hex;
        }
        var neutral = entries.Where(e => ColorMath.IsNeutral(e.Color, 0.04) && e.StyleVisualCount > 0).ToList();
        if (neutral.Where(e => ColorMath.ToOkLab(e.Color).L >= 0.85).OrderByDescending(e => e.StyleVisualCount).FirstOrDefault() is { } bg) bg.Role = ColorRole.Background;
        // Texto de los valores: el color que pinta números y etiquetas en más visuales, siempre que se use sobre todo como texto
        var text = entries.Where(e => e.Role == ColorRole.None && e.ValueTextVisualCount > 0)
            .Where(e => e.Occurrences.Count(ColorInventoryEntry.IsValueText) * 2 >= Math.Max(1, e.Occurrences.Count(o => !o.InConditionalFormatting && o.IsLiveSeries && o.Kind != ColorOccurrenceKind.ThemeDefinition)))
            .OrderByDescending(e => e.ValueTextVisualCount).ThenBy(e => e.Hex, StringComparer.Ordinal).FirstOrDefault();
        if (text != null) text.Role = ColorRole.Text;
    }

    /// <summary>Color que solo pinta datos como tono derivado de un color del tema (referencia con aclarado u oscurecido).</summary>
    private static bool IsShadeOnly(ColorInventoryEntry e)
    {
        var fills = e.Occurrences.Where(ColorInventoryEntry.IsDataFill).ToList();
        return fills.Count > 0 && fills.All(o => o.Kind == ColorOccurrenceKind.ThemeReference && o.ThemePercent is { } p && p != 0 && o.ThemeBaseColor != null);
    }

    /// <summary>Agrupa colores perceptualmente similares (ΔE OK por debajo del umbral).</summary>
    public static List<List<ColorInventoryEntry>> GroupSimilar(IReadOnlyList<ColorInventoryEntry> entries, double threshold = 0.04)
    {
        var groups = new List<List<ColorInventoryEntry>>();
        foreach (var e in entries.OrderByDescending(x => x.TotalCount))
        {
            var g = groups.FirstOrDefault(gr => ColorMath.DeltaEOk(gr[0].Color, e.Color) < threshold);
            if (g is null) groups.Add([e]);
            else g.Add(e);
        }
        return groups;
    }
}
