using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media.Imaging;
using BrandStudio.App.Controls;
using BrandStudio.App.Services;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Themes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrandStudio.App.ViewModels;

public enum ColorSort { Usage, Frequency, Lightness, Similar, Hex }

public sealed partial class WizardViewModel
{
    public ObservableCollection<ColorRow> ColorRows { get; } = [];
    public ICollectionView ColorsView { get; }
    public ObservableCollection<ColorOccurrenceRow> SelectedColorOccurrences { get; } = [];

    [ObservableProperty] private ColorMethod _method = ColorMethod.Direct;
    [ObservableProperty] private ColorRow? _selectedColor;
    [ObservableProperty] private string _colorSearch = "";
    [ObservableProperty] private bool _onlyChangedColors;
    [ObservableProperty] private ColorSort _colorSort = ColorSort.Usage;
    /// <summary>Colores con función en el informe (principal, secundario, acentos, fondo, texto), en ese orden.</summary>
    public ObservableCollection<ColorRow> MainColorRows { get; } = [];
    /// <summary>Los mismos colores para los accesos directos del selector de color.</summary>
    public IReadOnlyList<ReportColorInfo> ReportMainColors { get; private set; } = [];
    [ObservableProperty] private bool _applyToTheme = true;
    [ObservableProperty] private bool _applyToVisuals = true;
    [ObservableProperty] private bool _protectSemantic = true;
    [ObservableProperty] private bool _protectConditional = true;

    // Paleta corporativa
    [ObservableProperty] private string? _palettePrimary = "#1F4E79";
    [ObservableProperty] private string? _paletteSecondary = "#2E75B6";
    [ObservableProperty] private string? _paletteTertiary;
    [ObservableProperty] private string? _paletteAccent;
    [ObservableProperty] private string? _paletteBackground = "#FFFFFF";
    [ObservableProperty] private string? _paletteSurface = "#F7F8FA";
    [ObservableProperty] private string? _paletteText = "#1F2937";
    [ObservableProperty] private string? _paletteTextSecondary = "#64748B";
    public ObservableCollection<EditableColor> PaletteSeries { get; } = [];
    public ObservableCollection<PaletteSwatch> PrimaryVariants { get; } = [];

    // Extracción desde logotipo
    [ObservableProperty] private string? _logoPath;
    [ObservableProperty] private BitmapSource? _logoThumbnail;
    [ObservableProperty] private int _extractCount = 5;
    [ObservableProperty] private bool _excludeNeutrals = true;
    public ObservableCollection<PaletteSwatch> ExtractedColors { get; } = [];
    private byte[]? _logoData;

    public int ColorsToReplace => ColorRows.Count(r => r.HasTarget && r.Enabled && !r.IsProtected);
    public int ProtectedColorCount => ColorRows.Count(r => r.IsProtected);
    public int AmbiguousColorCount => ColorRows.Count(r => r.Semantic == SemanticClass.Ambiguous && !r.ProtectionOverridden);
    public IEnumerable<string> PaletteSuggestions => new[] { PalettePrimary, PaletteSecondary, PaletteTertiary, PaletteAccent }
        .Concat(PaletteSeries.Select(s => s.Hex)).Where(s => s != null).Select(s => s!).Distinct();

    private void BuildColorRows(ReportAnalysis a)
    {
        ColorRows.Clear();
        foreach (var e in a.Inventory.OrderByDescending(e => e.TotalCount))
            ColorRows.Add(new ColorRow(e, ProtectSemantic, OnColorsChanged));
        var groups = ColorInventory.GroupSimilar(a.Inventory);
        for (var g = 0; g < groups.Count; g++)
            foreach (var e in groups[g])
                if (ColorRows.FirstOrDefault(r => r.Entry == e) is { } row) row.Group = g;
        MainColorRows.Clear();
        foreach (var r in ColorRows.Where(r => r.IsPanelRole).OrderBy(r => r.RoleOrder).ThenByDescending(r => r.StyleVisuals)) MainColorRows.Add(r);
        ReportMainColors = MainColorRows.Select(r => new ReportColorInfo(r.Hex, r.RoleLabel, $"{r.Hex} · {r.ShareText}", $"{r.Hex} · {r.UsageTooltip}")).ToList();
        OnPropertyChanged(nameof(ReportMainColors));
        ApplyColorSort();
        // Paleta inicial: colores corporativos más frecuentes del informe (punto de partida editable)
        if (PaletteSeries.Count == 0)
        {
            var corp = a.Inventory.Where(e => e.Semantic == SemanticClass.Corporate && !ColorMath.IsNeutral(e.Color)).OrderByDescending(e => e.TotalCount).Take(6).Select(e => e.Color).ToList();
            if (corp.Count > 0) LoadPaletteFrom(PaletteTools.PaletteFromColors(corp));
        }
        OnColorsChanged();
    }

    private bool _updatingRange;

    /// <summary>
    /// Gama de series: cuando el principal o el secundario tienen destino, los colores de datos del tema a partir del tercero
    /// se recalculan en la familia de los nuevos colores (salvo los que el usuario haya fijado a mano).
    /// </summary>
    private void UpdateSeriesRange()
    {
        if (_updatingRange) return;
        var p = ColorRows.FirstOrDefault(r => r.Role == ColorRole.Primary);
        var s = ColorRows.FirstOrDefault(r => r.Role == ColorRole.Secondary);
        var range = ColorRows.Where(r => r.IsSeriesRange).OrderBy(r => r.Entry.ThemeDataColorIndex).ToList();
        if (p is null || s is null || range.Count == 0) return;
        _updatingRange = true;
        try
        {
            List<ColorValue>? colors = null;
            if ((p.HasTarget || s.HasTarget) && ColorValue.TryParse(p.Target ?? p.Hex, out var pc) && ColorValue.TryParse(s.Target ?? s.Hex, out var sc))
                colors = PaletteTools.SeriesRange(pc, sc, range.Count);
            for (var i = 0; i < range.Count; i++)
                if (range[i].IsAutoTarget || !range[i].HasTarget)
                    range[i].SetAutoTarget(colors?[i].Hex);
        }
        finally { _updatingRange = false; }
    }

    private void OnColorsChanged()
    {
        UpdateSeriesRange();
        OnPropertyChanged(nameof(ColorsToReplace));
        OnPropertyChanged(nameof(ProtectedColorCount));
        OnPropertyChanged(nameof(AmbiguousColorCount));
        InvalidatePlan();
    }

    private bool FilterColor(object o)
    {
        if (o is not ColorRow r) return false;
        if (OnlyChangedColors && !r.HasTarget) return false;
        if (ColorSearch.Length == 0) return true;
        var q = ColorSearch.Trim().TrimStart('#');
        return r.Hex.Contains(q, StringComparison.OrdinalIgnoreCase)
               || r.SemanticLabel.Contains(q, StringComparison.CurrentCultureIgnoreCase)
               || r.RoleCaption.Contains(q, StringComparison.CurrentCultureIgnoreCase)
               || r.IsLocked && "bloqueado".Contains(q, StringComparison.CurrentCultureIgnoreCase)
               || r.Parts.Contains(q, StringComparison.CurrentCultureIgnoreCase)
               || r.Entry.Pages.Any(p => p.Contains(q, StringComparison.CurrentCultureIgnoreCase));
    }

    partial void OnColorSearchChanged(string value) => ApplyColorSort();
    partial void OnOnlyChangedColorsChanged(bool value) => ApplyColorSort();
    partial void OnColorSortChanged(ColorSort value) => ApplyColorSort();

    private void ApplyColorSort()
    {
        using (ColorsView.DeferRefresh())
        {
            ColorsView.SortDescriptions.Clear();
            ColorsView.GroupDescriptions.Clear();
            // Agrupado (principales a la vista, resto plegado) salvo al buscar, al filtrar o al ordenar por parecido
            if (ColorSort != ColorSort.Similar && ColorSearch.Length == 0 && !OnlyChangedColors)
            {
                // Orden de los grupos: principales, gama de series y otros (los nombres ya siguen ese orden alfabético)
                var groups = new PropertyGroupDescription(nameof(ColorRow.GroupName));
                groups.SortDescriptions.Add(new SortDescription("Name", ListSortDirection.Ascending));
                ColorsView.GroupDescriptions.Add(groups);
                ColorsView.SortDescriptions.Add(new(nameof(ColorRow.GroupOrder), ListSortDirection.Ascending));
            }
            switch (ColorSort)
            {
                case ColorSort.Usage:
                    ColorsView.SortDescriptions.Add(new(nameof(ColorRow.RoleOrder), ListSortDirection.Ascending));
                    ColorsView.SortDescriptions.Add(new(nameof(ColorRow.StyleVisuals), ListSortDirection.Descending));
                    ColorsView.SortDescriptions.Add(new(nameof(ColorRow.Total), ListSortDirection.Descending));
                    break;
                case ColorSort.Frequency: ColorsView.SortDescriptions.Add(new(nameof(ColorRow.Total), ListSortDirection.Descending)); break;
                case ColorSort.Lightness: ColorsView.SortDescriptions.Add(new(nameof(ColorRow.Lightness), ListSortDirection.Descending)); break;
                case ColorSort.Hex: ColorsView.SortDescriptions.Add(new(nameof(ColorRow.Hex), ListSortDirection.Ascending)); break;
                case ColorSort.Similar:
                    ColorsView.SortDescriptions.Add(new(nameof(ColorRow.Group), ListSortDirection.Ascending));
                    ColorsView.SortDescriptions.Add(new(nameof(ColorRow.Total), ListSortDirection.Descending));
                    break;
            }
        }
    }

    partial void OnSelectedColorChanged(ColorRow? value)
    {
        SelectedColorOccurrences.Clear();
        if (value is null) return;
        foreach (var o in value.Entry.Occurrences.Take(400))
            SelectedColorOccurrences.Add(new ColorOccurrenceRow(
                o.Location.PageName ?? (o.Location.Scope == BrandStudio.Core.Domain.ElementScope.Theme ? "Tema" : "Informe"),
                o.Location.VisualLabel ?? "—",
                o.PropertyLabel + (o.SelectorSummary is { } s ? $" ({s})" : ""),
                o.Kind switch
                {
                    ColorOccurrenceKind.ThemeReference => $"Heredado del tema{(o.ThemePercent is { } pc && pc != 0 ? $" {pc:+0.##;-0.##}" : "")}",
                    ColorOccurrenceKind.ThemeDefinition => "Definición del tema",
                    _ => o.InConditionalFormatting ? "Formato condicional" : "Explícito",
                },
                ColorInventoryEntry.SemanticLabel(o.Semantic) + (o.SemanticReason.Length > 0 ? " · " + o.SemanticReason : ""),
                o.RawValue));
    }

    partial void OnProtectSemanticChanged(bool value)
    {
        foreach (var r in ColorRows) r.ResetProtection(value);
        OnColorsChanged();
    }
    partial void OnProtectConditionalChanged(bool value) => InvalidatePlan();
    /// <summary>La serie en secundario de los visuales sin principal pasa al principal del cliente.</summary>
    [ObservableProperty] private bool _promoteMainSeries = true;
    /// <summary>Texto de los segmentadores sin color propio en el color del texto de los valores (o negro).</summary>
    [ObservableProperty] private bool _blackSlicerText = true;
    partial void OnPromoteMainSeriesChanged(bool value) => InvalidatePlan();
    partial void OnBlackSlicerTextChanged(bool value) => InvalidatePlan();

    /// <summary>Color del texto de los segmentadores: destino del texto de los valores, o casi negro si no tiene.</summary>
    private string? SlicerTextColorFor() => !BlackSlicerText ? null
        : ColorRows.FirstOrDefault(r => r.Role == ColorRole.Text) is { HasTarget: true } t ? t.Target : "#0A0A0A";
    partial void OnApplyToThemeChanged(bool value) => InvalidatePlan();
    partial void OnApplyToVisualsChanged(bool value) => InvalidatePlan();
    partial void OnMethodChanged(ColorMethod value) => InvalidatePlan();

    partial void OnPalettePrimaryChanged(string? value) => RefreshVariants();

    private void RefreshVariants()
    {
        PrimaryVariants.Clear();
        if (!ColorValue.TryParse(PalettePrimary ?? "", out var c)) return;
        var v = PaletteTools.Variants(c, 3, 3);
        string[] labels = ["Claro 3", "Claro 2", "Claro 1", "Base", "Oscuro 1", "Oscuro 2", "Oscuro 3"];
        var list = v.Take(3).Concat([c]).Concat(v.Skip(3)).ToList();
        for (var i = 0; i < list.Count; i++) PrimaryVariants.Add(new PaletteSwatch(list[i].Hex, i < labels.Length ? labels[i] : ""));
        OnPropertyChanged(nameof(PaletteSuggestions));
    }

    [RelayCommand]
    private void ProposeMapping()
    {
        if (Analysis is null) return;
        var palette = CurrentPalette();
        var suggestions = PaletteTools.SuggestMapping(Analysis.Inventory, palette);
        var applied = 0;
        foreach (var s in suggestions)
        {
            var row = ColorRows.FirstOrDefault(r => string.Equals(r.Hex, s.Source.Hex, StringComparison.OrdinalIgnoreCase));
            if (row is null || row.IsProtected) continue;
            row.Target = s.Target.Hex;
            row.Enabled = true;
            applied++;
        }
        ColorsView.Refresh();
        App.Shell().Notify(applied == 0 ? "No se encontraron colores modificables a los que asignar la paleta." : $"Se han propuesto {applied} correspondencia(s). Puede modificarlas individualmente.", applied == 0 ? ToastKind.Warning : ToastKind.Success);
    }

    [RelayCommand]
    private void AddSeriesColor()
    {
        var hex = BrandStudio.App.Controls.ColorPickerDialog.Pick(PaletteSeries.LastOrDefault()?.Hex ?? PalettePrimary, PaletteSuggestions, ReportMainColors);
        if (hex != null) PaletteSeries.Add(new EditableColor(hex));
    }

    [RelayCommand]
    private void RemoveSeriesColor(EditableColor c) => PaletteSeries.Remove(c);

    [RelayCommand]
    private void GenerateSeries()
    {
        var p = CurrentPalette();
        p.Series = [];
        PaletteSeries.Clear();
        foreach (var s in p.EffectiveSeries(8)) PaletteSeries.Add(new EditableColor(s.Hex));
    }

    [RelayCommand]
    private void UseVariant(PaletteSwatch s)
    {
        if (SelectedColor is { IsProtected: false } row) { row.Target = s.Hex; return; }
        Clipboard.SetText(s.Hex);
        App.Shell().Notify($"{s.Hex} copiado al portapapeles.", ToastKind.Info);
    }

    [RelayCommand]
    private void ImportPalette()
    {
        var file = Dialogs.OpenFile("Paleta (tema JSON de Power BI)|*.json", "Importar paleta desde un tema");
        if (file is null) return;
        try
        {
            var t = ThemeDocument.Load(file);
            var colors = t.DataColors;
            if (colors.Count == 0) throw new InvalidDataException("El tema no contiene colores de datos (dataColors).");
            var palette = PaletteTools.PaletteFromColors(colors);
            if (t.GetColor("background") is { } bg) palette.Background = bg;
            if (t.GetColor("foreground") is { } fg) palette.TextPrimary = fg;
            palette.Series = colors;
            LoadPaletteFrom(palette);
            Method = ColorMethod.CorporatePalette;
            App.Shell().Notify($"Paleta importada de «{t.Name}» ({colors.Count} colores).", ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or BrandStudio.Core.Common.BrandStudioException)
        {
            Dialogs.Error("No se pudo importar la paleta", ex.Message);
        }
    }

    [RelayCommand]
    private void ClearTargets()
    {
        foreach (var r in ColorRows) r.Target = null;
        ColorsView.Refresh();
    }

    [RelayCommand]
    private void ResetColors()
    {
        foreach (var r in ColorRows) { r.Target = null; r.Enabled = true; r.ResetProtection(ProtectSemantic); }
        ColorsView.Refresh();
        OnColorsChanged();
        App.Shell().Notify("Se han restablecido los colores a su estado original.", ToastKind.Info);
    }

    [RelayCommand]
    private void CopyHex(ColorRow? r)
    {
        r ??= SelectedColor;
        if (r is null) return;
        try { Clipboard.SetText(r.Hex); App.Shell().Notify($"{r.Hex} copiado al portapapeles.", ToastKind.Info); }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    /// <summary>Asigna el mismo color de destino a varias filas seleccionadas.</summary>
    public void SetTargetForMany(IReadOnlyList<ColorRow> rows)
    {
        if (rows.Count == 0) return;
        var hex = BrandStudio.App.Controls.ColorPickerDialog.Pick(rows[0].Target ?? rows[0].Hex, PaletteSuggestions, ReportMainColors);
        if (hex is null) return;
        foreach (var r in rows.Where(r => !r.IsProtected)) r.Target = hex;
        var skipped = rows.Count(r => r.IsProtected);
        if (skipped > 0) App.Shell().Notify($"{skipped} color(es) protegido(s) no se han modificado. Desactive su protección si desea sustituirlos.", ToastKind.Warning);
    }

    public void SetProtectionForMany(IReadOnlyList<ColorRow> rows, bool value)
    {
        foreach (var r in rows) r.SetProtection(value, true);
        OnColorsChanged();
    }

    // ---------- Extracción desde logotipo ----------
    [RelayCommand]
    private void LoadLogo()
    {
        var file = Dialogs.OpenFile(Dialogs.ImageFilter, "Seleccionar logotipo corporativo");
        if (file is null) return;
        try
        {
            var data = File.ReadAllBytes(file);
            var meta = ImageInspector.Inspect(data);
            if (meta.Format == ImageFormat.Svg) SvgSanitizer.EnsureSafe(data);
            _logoData = data;
            LogoPath = file;
            LogoThumbnail = BrandStudio.App.Services.Previews.Thumbnail(data, 220);
            ExtractFromLogo();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BrandStudio.Core.Common.BrandStudioException or NotSupportedException or InvalidDataException)
        {
            Dialogs.Error("No se puede usar la imagen", ex.Message);
        }
    }

    partial void OnExtractCountChanged(int value) { if (_logoData != null) ExtractFromLogo(); }
    partial void OnExcludeNeutralsChanged(bool value) { if (_logoData != null) ExtractFromLogo(); }

    [RelayCommand]
    private void ExtractFromLogo()
    {
        if (_logoData is null) return;
        try
        {
            var (rgba, _, _) = BrandStudio.App.Services.Previews.GetRgba(_logoData, 400);
            var dominant = PaletteTools.ExtractDominant(rgba, Math.Clamp(ExtractCount, 1, 12), ExcludeNeutrals);
            ExtractedColors.Clear();
            foreach (var (c, share) in dominant) ExtractedColors.Add(new PaletteSwatch(c.Hex, $"{share:P0}"));
            if (dominant.Count > 0)
            {
                LoadPaletteFrom(PaletteTools.PaletteFromColors(dominant.Select(d => d.Color).ToList()));
                Method = ColorMethod.FromLogo;
            }
            else App.Shell().Notify("No se han encontrado colores predominantes. Pruebe a incluir blancos, negros y grises.", ToastKind.Warning);
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidDataException or ArgumentException or IOException)
        {
            Dialogs.Error("No se pudieron extraer los colores", ex.Message);
        }
    }

    [RelayCommand]
    private void UseLogoAsReplacement()
    {
        if (_logoData is null || LogoPath is null) return;
        var targets = ImageRows.Where(r => r.IsLikelyLogo).ToList();
        foreach (var r in targets) r.SetNewImage(_logoData, Path.GetFileName(LogoPath));
        App.Shell().Notify(targets.Count == 0 ? "No hay logotipos detectados con confianza suficiente: selecciónelos en el paso «Logotipos y textos»." : $"Logotipo asignado a {targets.Count} imagen(es) candidata(s). Revíselo en el paso «Logotipos y textos».", targets.Count == 0 ? ToastKind.Warning : ToastKind.Success);
    }
}
