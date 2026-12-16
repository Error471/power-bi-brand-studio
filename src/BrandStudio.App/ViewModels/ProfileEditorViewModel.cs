using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using BrandStudio.App.Services;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.Common;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Profiles;
using BrandStudio.Core.Themes;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrandStudio.App.ViewModels;

public enum ProfileSection { General, Logos, Palette, Colors, Texts, Exceptions, Generation }

/// <summary>
/// Editor de un perfil corporativo. Trabaja sobre una copia del perfil: los cambios solo se aplican al guardar.
/// </summary>
public sealed partial class ProfileEditorViewModel : ObservableObject
{
    private readonly BrandProfile _original;
    private bool _loading;

    public ProfileEditorViewModel(BrandProfile profile, bool isNew)
    {
        _original = profile;
        IsNew = isNew;
        _loading = true;
        Load(profile);
        _loading = false;
        IsDirty = isNew;
        PropertyChanged += OnAnyPropertyChanged;
    }

    public bool IsNew { get; private set; }
    public string Id => _original.Id;
    public string CreatedLabel => _original.CreatedAt.LocalDateTime.ToString("dd/MM/yyyy");
    public string ModifiedLabel => IsNew ? "Sin guardar" : _original.ModifiedAt.LocalDateTime.ToString("dd/MM/yyyy HH:mm");

    [ObservableProperty] private ProfileSection _section = ProfileSection.General;
    [ObservableProperty] private bool _isDirty;

    // ----- General -----
    [ObservableProperty] private string _clientName = "";
    [ObservableProperty] private string _commercialName = "";
    [ObservableProperty] private string _notes = "";
    public string Title => string.IsNullOrWhiteSpace(CommercialName) ? (string.IsNullOrWhiteSpace(ClientName) ? "Nuevo cliente" : ClientName) : CommercialName;

    // ----- Logotipos -----
    public ObservableCollection<LogoItem> Logos { get; } = [];
    public ObservableCollection<LogoRuleItem> LogoRules { get; } = [];
    [ObservableProperty] private LogoItem? _selectedLogo;
    public System.Windows.Media.Imaging.BitmapSource? PrimaryThumbnail => (Logos.FirstOrDefault(l => l.IsPrimary) ?? Logos.FirstOrDefault())?.Thumbnail;
    public bool HasPrimaryThumbnail => PrimaryThumbnail != null;

    // ----- Paleta -----
    [ObservableProperty] private string _primary = "#1F4E79";
    [ObservableProperty] private string _secondary = "#2E75B6";
    [ObservableProperty] private string _background = "#FFFFFF";
    [ObservableProperty] private string _surface = "#F7F8FA";
    [ObservableProperty] private string _textPrimary = "#1F2937";
    [ObservableProperty] private string _textSecondary = "#64748B";
    public ObservableCollection<ColorItem> Tertiary { get; } = [];
    public ObservableCollection<ColorItem> Accents { get; } = [];
    public ObservableCollection<ColorItem> Series { get; } = [];
    [ObservableProperty] private string _variantBase = "#1F4E79";
    public ObservableCollection<ColorItem> Variants { get; } = [];
    [ObservableProperty] private int _extractCount = 5;
    [ObservableProperty] private bool _excludeNeutrals = true;
    [ObservableProperty] private bool _isExtracting;
    public ObservableCollection<ColorItem> Extracted { get; } = [];
    public IReadOnlyList<string> PaletteSuggestions => new[] { Primary, Secondary }.Concat(Accents.Select(a => a.Hex)).Concat(Series.Select(s => s.Hex)).Distinct().ToList();

    // ----- Colores -----
    [ObservableProperty] private ColorMethod _colorMethod = ColorMethod.Direct;
    public ObservableCollection<MappingItem> Mappings { get; } = [];
    public ObservableCollection<ColorItem> ProtectedColors { get; } = [];
    [ObservableProperty] private bool _protectSemanticColors = true;
    [ObservableProperty] private bool _protectConditionalFormatting = true;

    // ----- Textos -----
    public ObservableCollection<TextRuleItem> TextRules { get; } = [];
    [ObservableProperty] private bool _includePageNamesInText;

    // ----- Excepciones -----
    [ObservableProperty] private string _excludedPageNames = "";
    [ObservableProperty] private string _excludedVisualTypes = "";
    [ObservableProperty] private string _excludedProperties = "";
    [ObservableProperty] private bool _includeHiddenPages = true;
    public List<FlagItem<VisualCategory>> Categories { get; } =
        Enum.GetValues<VisualCategory>().Where(c => c != VisualCategory.Other).Select(c => new FlagItem<VisualCategory>(c, ClientsLabels.Category(c))).ToList();
    public List<FlagItem<FormatPart>> Parts { get; } =
        Enum.GetValues<FormatPart>().Where(c => c != FormatPart.Other).Select(c => new FlagItem<FormatPart>(c, ClientsLabels.Part(c))).ToList();
    public string ExceptionsSummary
    {
        get
        {
            var n = Lines(ExcludedPageNames).Count + Lines(ExcludedVisualTypes).Count + Lines(ExcludedProperties).Count
                    + Categories.Count(c => c.IsChecked) + Parts.Count(p => p.IsChecked);
            return n == 0 ? "Sin excepciones: se personalizan todos los elementos compatibles." : $"{n} excepción(es) configurada(s).";
        }
    }

    // ----- Generación -----
    [ObservableProperty] private string _namingPattern = OutputNaming.DefaultPattern;
    [ObservableProperty] private ValidationLevel _validationLevel = ValidationLevel.OpenAndSaveInDesktop;
    [ObservableProperty] private bool _applyColorsToTheme = true;
    [ObservableProperty] private bool _applyColorsToVisuals = true;
    [ObservableProperty] private bool _replaceHighConfidenceLogos;
    public List<ValidationOption> ValidationOptions { get; } =
        Enum.GetValues<ValidationLevel>().Select(v => new ValidationOption(v, ClientsLabels.Validation(v))).ToList();
    public string NamingPreview
    {
        get
        {
            var s = NamingPattern ?? "";
            s = s.Replace("{informe}", "Informe_SLA").Replace("{cliente}", string.IsNullOrWhiteSpace(ClientName) ? "Cliente" : ClientName.Replace(' ', '_'))
                 .Replace("{perfil}", Title.Replace(' ', '_')).Replace("{fecha}", DateTime.Now.ToString("yyyyMMdd"))
                 .Replace("{hora}", DateTime.Now.ToString("HHmm")).Replace("{version}", "v1");
            return PathSafety.SanitizeFileName(string.IsNullOrWhiteSpace(s) ? "Informe" : s) + ".pbix";
        }
    }

    // ----- Tema -----
    [ObservableProperty] private string? _themeJson;
    public bool HasTheme => !string.IsNullOrWhiteSpace(ThemeJson);
    public string ThemeSummary
    {
        get
        {
            if (!HasTheme) return "Sin tema asociado. Las sustituciones se aplican al tema del informe y al formato explícito de los visuales.";
            try
            {
                var t = ThemeDocument.Parse(ThemeJson!);
                var errors = ThemeValidator.Validate(t).Count(i => i.IsError);
                return $"«{t.Name}» · {t.DataColors.Count} colores de datos" + (errors > 0 ? $" · {errors} error(es) de validación" : " · válido");
            }
            catch (BrandStudioException ex) { return "Tema no válido: " + ex.Message; }
        }
    }
    public List<ColorItem> ThemeColors
    {
        get
        {
            if (!HasTheme) return [];
            try { return ThemeDocument.Parse(ThemeJson!).DataColors.Take(12).Select(c => new ColorItem(c.Hex)).ToList(); }
            catch (BrandStudioException) { return []; }
        }
    }

    private static List<string> Lines(string? s) =>
        (s ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

    private void Load(BrandProfile p)
    {
        ClientName = p.ClientName;
        CommercialName = p.CommercialName;
        Notes = p.Notes;
        foreach (var l in p.Logos) Logos.Add(new LogoItem(l) { IsPrimary = l.Id == (p.PrimaryLogo?.Id) });
        SelectedLogo = Logos.FirstOrDefault(l => l.IsPrimary) ?? Logos.FirstOrDefault();
        RebuildLogoRules(p.LogoRules);

        var pal = p.Palette;
        Primary = pal.Primary.Hex; Secondary = pal.Secondary.Hex; Background = pal.Background.Hex; Surface = pal.Surface.Hex;
        TextPrimary = pal.TextPrimary.Hex; TextSecondary = pal.TextSecondary.Hex;
        foreach (var c in pal.Tertiary) Tertiary.Add(Track(new ColorItem(c.Hex)));
        foreach (var c in pal.Accents) Accents.Add(Track(new ColorItem(c.Hex)));
        foreach (var c in pal.Series) Series.Add(Track(new ColorItem(c.Hex)));
        VariantBase = Primary;
        RegenerateVariants();

        ColorMethod = p.ColorMethod;
        foreach (var m in p.ColorMappings) Mappings.Add(Track(MappingItem.From(m)));
        foreach (var c in p.ProtectedColors) ProtectedColors.Add(Track(new ColorItem(ColorValue.TryParse(c, out var cv) ? cv.Hex : c)));
        ProtectSemanticColors = p.ProtectSemanticColors;
        ProtectConditionalFormatting = p.ProtectConditionalFormatting;

        foreach (var r in p.TextRules) TextRules.Add(Track(TextRuleItem.From(r)));
        IncludePageNamesInText = p.IncludePageNamesInText;

        var ex = p.Exceptions;
        ExcludedPageNames = string.Join(Environment.NewLine, ex.ExcludedPageNames);
        ExcludedVisualTypes = string.Join(Environment.NewLine, ex.ExcludedVisualTypes);
        ExcludedProperties = string.Join(Environment.NewLine, ex.ExcludedProperties);
        IncludeHiddenPages = ex.IncludeHiddenPages;
        foreach (var c in Categories) { c.IsChecked = ex.ExcludedCategories.Contains(c.Value); Track(c); }
        foreach (var c in Parts) { c.IsChecked = ex.ExcludedParts.Contains(c.Value); Track(c); }

        var g = p.Generation;
        NamingPattern = g.NamingPattern;
        ValidationLevel = g.ValidationLevel;
        ApplyColorsToTheme = g.ApplyColorsToTheme;
        ApplyColorsToVisuals = g.ApplyColorsToVisuals;
        ReplaceHighConfidenceLogos = g.ReplaceHighConfidenceLogos;
        ThemeJson = p.ThemeJson;

        foreach (var col in new System.Collections.Specialized.INotifyCollectionChanged[] { Tertiary, Accents, Series, Mappings, ProtectedColors, TextRules, Logos, LogoRules })
            col.CollectionChanged += (_, _) => MarkDirty();
    }

    private T Track<T>(T item) where T : ObservableObject
    {
        item.PropertyChanged += (_, _) => MarkDirty();
        return item;
    }

    private void MarkDirty()
    {
        if (_loading) return;
        IsDirty = true;
        OnPropertyChanged(nameof(ExceptionsSummary));
        OnPropertyChanged(nameof(PaletteSuggestions));
        OnPropertyChanged(nameof(PrimaryThumbnail));
        OnPropertyChanged(nameof(HasPrimaryThumbnail));
    }

    private void OnAnyPropertyChanged(object? s, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Section) or nameof(IsDirty) or nameof(SelectedLogo) or nameof(IsExtracting) or nameof(ExtractCount) or nameof(ExcludeNeutrals)
                or nameof(VariantBase) or nameof(Title) or nameof(NamingPreview) or nameof(ExceptionsSummary) or nameof(HasTheme) or nameof(ThemeSummary)
                or nameof(ThemeColors) or nameof(PaletteSuggestions) or nameof(PrimaryThumbnail) or nameof(HasPrimaryThumbnail):
                break;
            default:
                MarkDirty();
                break;
        }
        if (e.PropertyName is nameof(ClientName) or nameof(CommercialName)) { OnPropertyChanged(nameof(Title)); OnPropertyChanged(nameof(NamingPreview)); }
        if (e.PropertyName is nameof(NamingPattern)) OnPropertyChanged(nameof(NamingPreview));
        if (e.PropertyName is nameof(ExcludedPageNames) or nameof(ExcludedVisualTypes) or nameof(ExcludedProperties)) OnPropertyChanged(nameof(ExceptionsSummary));
        if (e.PropertyName is nameof(ThemeJson)) { OnPropertyChanged(nameof(HasTheme)); OnPropertyChanged(nameof(ThemeSummary)); OnPropertyChanged(nameof(ThemeColors)); }
        if (e.PropertyName is nameof(VariantBase)) RegenerateVariants();
        if (e.PropertyName is nameof(Primary) or nameof(Secondary)) OnPropertyChanged(nameof(PaletteSuggestions));
    }

    private void RebuildLogoRules(IEnumerable<LogoRule> rules)
    {
        LogoRules.Clear();
        foreach (var r in rules)
        {
            var logo = Logos.FirstOrDefault(l => l.Logo.Id == r.LogoId);
            var target = r.ResourceName ?? (r.OriginalPHash != null ? "Imagen reconocida por similitud visual" : "Imagen reconocida por hash");
            LogoRules.Add(new LogoRuleItem(r, $"{target} → {logo?.Name ?? "(logotipo eliminado)"}"));
        }
    }

    // ================= Comandos: logotipos =================

    [RelayCommand]
    private void AddLogo()
    {
        var files = Dialogs.OpenFiles(Dialogs.ImageFilter, multi: true, title: "Añadir logotipos");
        if (files.Length == 0) return;
        var tmp = new BrandProfile { Logos = Logos.Select(l => l.Logo).ToList() };
        var errors = new List<string>();
        foreach (var f in files)
        {
            try
            {
                var logo = ProfileStore.AddLogo(tmp, f, Logos.Count == 0 ? "Principal" : "Alternativo");
                var item = Track(new LogoItem(logo) { IsPrimary = Logos.Count == 0 });
                Logos.Add(item);
                SelectedLogo = item;
            }
            catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException)
            {
                errors.Add($"{Path.GetFileName(f)}: {ex.Message}");
            }
        }
        if (errors.Count > 0) Dialogs.Error("Algunas imágenes no se han añadido", string.Join("\n", errors));
    }

    [RelayCommand]
    private void SetPrimaryLogo(LogoItem? item)
    {
        if (item is null) return;
        foreach (var l in Logos)
        {
            l.IsPrimary = ReferenceEquals(l, item);
            l.Usage = l.IsPrimary ? "Principal" : (l.Usage == "Principal" ? "Alternativo" : l.Usage);
        }
    }

    [RelayCommand]
    private void RemoveLogo(LogoItem? item)
    {
        if (item is null) return;
        var used = LogoRules.Count(r => r.Rule.LogoId == item.Logo.Id);
        var msg = $"Se quitará «{item.Name}» del perfil." + (used > 0 ? $" También se eliminarán {used} regla(s) de sustitución que lo utilizan." : "");
        if (!Dialogs.Confirm("Quitar logotipo", msg, "Quitar", destructive: true)) return;
        Logos.Remove(item);
        foreach (var r in LogoRules.Where(r => r.Rule.LogoId == item.Logo.Id).ToList()) LogoRules.Remove(r);
        if (item.IsPrimary && Logos.Count > 0) SetPrimaryLogo(Logos[0]);
        if (ReferenceEquals(SelectedLogo, item)) SelectedLogo = Logos.FirstOrDefault();
    }

    [RelayCommand]
    private void RemoveLogoRule(LogoRuleItem? r)
    {
        if (r != null) LogoRules.Remove(r);
    }

    // ================= Comandos: paleta =================

    [RelayCommand] private void AddTertiary() => Tertiary.Add(Track(new ColorItem(NextFrom(Tertiary, Secondary))));
    [RelayCommand] private void AddAccent() => Accents.Add(Track(new ColorItem(NextFrom(Accents, Primary))));
    [RelayCommand] private void AddSeries() => Series.Add(Track(new ColorItem(NextFrom(Series, Primary))));
    [RelayCommand] private void RemoveTertiary(ColorItem? c) { if (c != null) Tertiary.Remove(c); }
    [RelayCommand] private void RemoveAccent(ColorItem? c) { if (c != null) Accents.Remove(c); }
    [RelayCommand] private void RemoveSeries(ColorItem? c) { if (c != null) Series.Remove(c); }

    private static string NextFrom(IList<ColorItem> list, string fallback)
    {
        var last = list.LastOrDefault()?.Value ?? (ColorValue.TryParse(fallback, out var f) ? f : new ColorValue(0x1F, 0x4E, 0x79));
        return PaletteTools.Harmonies(last)[0].Hex;
    }

    [RelayCommand]
    private void GenerateSeries()
    {
        var pal = BuildPalette();
        pal.Series = [];
        Series.Clear();
        foreach (var c in pal.EffectiveSeries(10)) Series.Add(Track(new ColorItem(c.Hex)));
        Shell.Notify("Serie de 10 colores generada a partir de los colores de marca.", ToastKind.Success);
    }

    private void RegenerateVariants()
    {
        Variants.Clear();
        if (!ColorValue.TryParse(VariantBase, out var c)) return;
        var list = PaletteTools.Variants(c, 4, 4);
        // Etiquetas: +4 (más clara) … Base … −4 (más oscura)
        for (var i = 0; i < list.Count; i++)
            Variants.Add(new ColorItem(list[i].Hex, i < 4 ? $"+{4 - i}" : i == 4 ? "●" : $"−{i - 4}"));
    }

    [RelayCommand] private void UsePrimaryAsVariantBase() => VariantBase = Primary;

    [RelayCommand]
    private void AddVariantToAccents(ColorItem? c)
    {
        if (c is null) return;
        if (Accents.Any(a => string.Equals(a.Hex, c.Hex, StringComparison.OrdinalIgnoreCase))) return;
        Accents.Add(Track(new ColorItem(c.Hex)));
        Shell.Notify($"{c.Hex} añadido a los colores de acento.", ToastKind.Success);
    }

    [RelayCommand]
    private void CopyHex(ColorItem? c)
    {
        if (c is null) return;
        try { Clipboard.SetText(c.Hex); Shell.Notify($"{c.Hex} copiado al portapapeles."); }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    [RelayCommand]
    private async Task ExtractFromLogo()
    {
        byte[]? data = SelectedLogo?.Logo.Data;
        string source = SelectedLogo?.Name ?? "";
        if (data is null)
        {
            var file = Dialogs.OpenFile(Dialogs.ImageFilter, "Seleccionar logotipo para extraer colores");
            if (file is null) return;
            try { data = await File.ReadAllBytesAsync(file); source = Path.GetFileName(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("No se puede leer la imagen", ex.Message); return; }
        }
        if (data != null && ImageInspector.DetectFormat(data) == ImageFormat.Svg)
        {
            Dialogs.Info("Extracción no disponible para SVG", "La extracción de colores necesita una imagen de mapa de bits (PNG, JPEG, BMP o WebP). Añada una versión en mapa de bits del logotipo.");
            return;
        }
        IsExtracting = true;
        try
        {
            var count = ExtractCount; var excl = ExcludeNeutrals; var bytes = data!;
            var result = await Task.Run(() =>
            {
                ImageInspector.Inspect(bytes);
                var (rgba, _, _) = ImageInspector.GetRgba(bytes, 256);
                return PaletteTools.ExtractDominant(rgba, count, excl);
            });
            Extracted.Clear();
            foreach (var (color, share) in result) Extracted.Add(new ColorItem(color.Hex, null, share));
            if (Extracted.Count == 0) Shell.Notify("No se encontraron colores predominantes (pruebe a incluir neutros).", ToastKind.Warning);
            else Shell.Notify($"{Extracted.Count} colores extraídos de «{source}».", ToastKind.Success);
        }
        catch (BrandStudioException ex) { Dialogs.Error("No se pudieron extraer los colores", ex.Message); }
        finally { IsExtracting = false; }
    }

    [RelayCommand]
    private void ApplyExtractedPalette()
    {
        var colors = Extracted.Select(e => e.Value).Where(v => v.HasValue).Select(v => v!.Value).ToList();
        if (colors.Count == 0) return;
        var pal = PaletteTools.PaletteFromColors(colors);
        Primary = pal.Primary.Hex;
        Secondary = pal.Secondary.Hex;
        Accents.Clear();
        foreach (var a in pal.Accents) Accents.Add(Track(new ColorItem(a.Hex)));
        Series.Clear();
        foreach (var c in pal.EffectiveSeries(10)) Series.Add(Track(new ColorItem(c.Hex)));
        VariantBase = Primary;
        Shell.Notify("Paleta propuesta aplicada. Puede ajustar cualquier color manualmente.", ToastKind.Success);
    }

    [RelayCommand]
    private void AddExtractedToSeries()
    {
        foreach (var e in Extracted)
            if (!Series.Any(s => string.Equals(s.Hex, e.Hex, StringComparison.OrdinalIgnoreCase))) Series.Add(Track(new ColorItem(e.Hex)));
    }

    // ================= Comandos: colores =================

    [RelayCommand] private void AddMapping() => Mappings.Add(Track(new MappingItem { Source = "#005A9C", Target = Primary }));
    [RelayCommand] private void RemoveMapping(MappingItem? m) { if (m != null) Mappings.Remove(m); }
    [RelayCommand] private void AddProtected() => ProtectedColors.Add(Track(new ColorItem("#DC2626")));
    [RelayCommand] private void RemoveProtected(ColorItem? c) { if (c != null) ProtectedColors.Remove(c); }

    [RelayCommand]
    private void ImportPalette()
    {
        var file = Dialogs.OpenFile("Paletas (*.json;*.txt;*.csv)|*.json;*.txt;*.csv|Todos los archivos (*.*)|*.*", "Importar paleta");
        if (file is null) return;
        try
        {
            var text = File.ReadAllText(file);
            List<ColorValue> colors;
            if (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase) && text.TrimStart().StartsWith('{'))
                colors = ThemeDocument.Parse(text).DataColors;
            else
                colors = System.Text.RegularExpressions.Regex.Matches(text, "#[0-9A-Fa-f]{6}(?:[0-9A-Fa-f]{2})?")
                    .Select(m => ColorValue.Parse(m.Value)).Distinct().ToList();
            if (colors.Count == 0) { Dialogs.Info("Sin colores", "El archivo no contiene colores HEX reconocibles."); return; }
            Series.Clear();
            foreach (var c in colors.Take(20)) Series.Add(Track(new ColorItem(c.Hex)));
            Shell.Notify($"{Math.Min(20, colors.Count)} colores importados como serie de datos.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo importar la paleta", ex.Message); }
    }

    // ================= Comandos: textos =================

    [RelayCommand] private void AddTextRule() => TextRules.Add(Track(new TextRuleItem { Find = "Empresa ABC", Replace = string.IsNullOrWhiteSpace(CommercialName) ? ClientName : CommercialName }));
    [RelayCommand] private void RemoveTextRule(TextRuleItem? r) { if (r != null) TextRules.Remove(r); }

    // ================= Comandos: tema =================

    [RelayCommand]
    private void ImportThemeFile()
    {
        var file = Dialogs.OpenFile(Dialogs.ThemeFilter, "Asociar tema JSON");
        if (file is null) return;
        try
        {
            var t = ThemeDocument.Load(file);
            var errors = ThemeValidator.Validate(t).Where(i => i.IsError).ToList();
            if (errors.Count > 0 && !Dialogs.Confirm("El tema tiene errores", $"Se han encontrado {errors.Count} error(es) de estructura, por ejemplo: {errors[0].Path}: {errors[0].Message}\n\n¿Asociarlo de todos modos?", "Asociar"))
                return;
            ThemeJson = t.ToJson();
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo leer el tema", ex.Message); }
    }

    public void SetTheme(ThemeDocument t) => ThemeJson = t.ToJson();

    [RelayCommand]
    private void GenerateThemeFromPalette() => ThemeJson = ThemesFactory.FromPalette(Title, BuildPalette()).ToJson();

    [RelayCommand]
    private void ClearTheme() => ThemeJson = null;

    // ================= Persistencia =================

    public CorporatePalette BuildPalette()
    {
        static ColorValue P(string hex, ColorValue fallback) => ColorValue.TryParse(hex, out var c) ? c : fallback;
        var d = new CorporatePalette();
        return new CorporatePalette
        {
            Primary = P(Primary, d.Primary), Secondary = P(Secondary, d.Secondary), Background = P(Background, d.Background), Surface = P(Surface, d.Surface),
            TextPrimary = P(TextPrimary, d.TextPrimary), TextSecondary = P(TextSecondary, d.TextSecondary),
            Tertiary = Tertiary.Select(c => c.Value).Where(v => v.HasValue).Select(v => v!.Value).ToList(),
            Accents = Accents.Select(c => c.Value).Where(v => v.HasValue).Select(v => v!.Value).ToList(),
            Series = Series.Select(c => c.Value).Where(v => v.HasValue).Select(v => v!.Value).ToList(),
        };
    }

    /// <summary>Construye el perfil con los valores del editor (sin modificar el original hasta guardar correctamente).</summary>
    public BrandProfile BuildProfile()
    {
        var p = _original.Duplicate(ClientName);
        p.Id = _original.Id;
        p.CreatedAt = _original.CreatedAt;
        p.ModifiedAt = _original.ModifiedAt;
        p.ClientName = ClientName.Trim();
        p.CommercialName = CommercialName.Trim();
        p.Notes = Notes;
        p.Logos = Logos.Select(l => { l.Logo.Name = string.IsNullOrWhiteSpace(l.Name) ? l.Logo.Name : l.Name.Trim(); l.Logo.Usage = l.Usage; return l.Logo; }).ToList();
        p.PrimaryLogoId = Logos.FirstOrDefault(l => l.IsPrimary)?.Logo.Id ?? Logos.FirstOrDefault()?.Logo.Id;
        p.LogoRules = LogoRules.Select(r => r.Rule).ToList();
        p.Palette = BuildPalette();
        p.ColorMethod = ColorMethod;
        p.ColorMappings = Mappings.Where(m => ColorValue.TryParse(m.Source, out _) && ColorValue.TryParse(m.Target, out _)).Select(m => m.ToModel()).ToList();
        p.ProtectedColors = ProtectedColors.Select(c => c.Value).Where(v => v.HasValue).Select(v => v!.Value.Hex).Distinct().ToList();
        p.ProtectSemanticColors = ProtectSemanticColors;
        p.ProtectConditionalFormatting = ProtectConditionalFormatting;
        p.TextRules = TextRules.Where(r => !string.IsNullOrEmpty(r.Find)).Select(r => r.ToModel()).ToList();
        p.IncludePageNamesInText = IncludePageNamesInText;
        p.Exceptions = new ProfileExceptions
        {
            ExcludedPageNames = Lines(ExcludedPageNames),
            ExcludedVisualTypes = Lines(ExcludedVisualTypes),
            ExcludedProperties = Lines(ExcludedProperties),
            ExcludedCategories = Categories.Where(c => c.IsChecked).Select(c => c.Value).ToList(),
            ExcludedParts = Parts.Where(c => c.IsChecked).Select(c => c.Value).ToList(),
            IncludeHiddenPages = IncludeHiddenPages,
        };
        p.Generation = new GenerationPreferences
        {
            NamingPattern = string.IsNullOrWhiteSpace(NamingPattern) ? OutputNaming.DefaultPattern : NamingPattern.Trim(),
            ValidationLevel = ValidationLevel,
            ApplyColorsToTheme = ApplyColorsToTheme,
            ApplyColorsToVisuals = ApplyColorsToVisuals,
            ReplaceHighConfidenceLogos = ReplaceHighConfidenceLogos,
        };
        p.ThemeJson = string.IsNullOrWhiteSpace(ThemeJson) ? null : ThemeJson;
        return p;
    }

    public void MarkSaved(BrandProfile saved)
    {
        _original.ModifiedAt = saved.ModifiedAt;
        IsNew = false;
        IsDirty = false;
        OnPropertyChanged(nameof(ModifiedLabel));
        OnPropertyChanged(nameof(IsNew));
    }

    private static ShellViewModel Shell => global::BrandStudio.App.App.Shell;
}
