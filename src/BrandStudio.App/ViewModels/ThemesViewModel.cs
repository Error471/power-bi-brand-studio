using System.Collections.ObjectModel;
using System.Windows.Threading;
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

/// <summary>
/// Biblioteca y editor de temas JSON de Power BI. El editor trabaja sobre el árbol JSON completo
/// (<see cref="ThemeDocument.Root"/>), de modo que las propiedades no editadas visualmente se conservan intactas.
/// </summary>
public sealed partial class ThemesViewModel : PageViewModel
{
    public ThemesViewModel(AppServices app)
    {
        App = app;
        _jsonTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _jsonTimer.Tick += (_, _) => { _jsonTimer.Stop(); ApplyJsonText(); };
    }

    public AppServices App { get; }
    public override string Title => "Temas";
    public override string Subtitle => "Biblioteca y editor de temas JSON de Power BI.";
    private static ShellViewModel Shell => global::BrandStudio.App.App.Shell;

    // ---------- Biblioteca ----------
    private List<ThemeListItem> _all = [];
    public ObservableCollection<ThemeListItem> Themes { get; } = [];
    [ObservableProperty] private string _search = "";
    [ObservableProperty] private ThemeListItem? _selected;
    private bool _suppressSelection;
    public bool HasThemes => _all.Count > 0;
    public bool HasNoResults => _all.Count > 0 && Themes.Count == 0;
    public string CountLabel => _all.Count == 1 ? "1 tema" : $"{_all.Count} temas";

    // ---------- Editor ----------
    private ThemeDocument? _doc;
    private bool _syncing;
    private readonly DispatcherTimer _jsonTimer;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(FileLabel))] private string? _filePath;
    public string FileLabel => FilePath is null ? "Tema nuevo, todavía no guardado en la biblioteca" : "Biblioteca · " + Path.GetFileName(FilePath);
    [ObservableProperty] private bool _hasEditor;
    [ObservableProperty] private bool _isDirty;
    [ObservableProperty] private ThemeSection _section = ThemeSection.Visual;
    [ObservableProperty] private string _themeName = "";
    public ObservableCollection<ColorItem> DataColors { get; } = [];
    public ObservableCollection<ThemeColorKeyItem> ColorKeys { get; } = [];
    public List<ThemeColorGroup> ColorGroups { get; private set; } = [];
    [ObservableProperty] private string _jsonText = "";
    [ObservableProperty] private string? _jsonError;
    public ObservableCollection<IssueItem> Issues { get; } = [];
    public int ErrorCount => Issues.Count(i => i.Issue.IsError);
    public int WarningCount => Issues.Count(i => i.Severity == "Advertencia");
    public int InfoCount => Issues.Count - ErrorCount - WarningCount;
    public string ValidationSummary => ErrorCount > 0 ? $"{ErrorCount} error(es)" : WarningCount > 0 ? $"Válido con {WarningCount} advertencia(s)" : "Estructura válida";
    public string ValidationStatus => ErrorCount > 0 ? "err" : WarningCount > 0 ? "warn" : "ok";
    public string UnknownSummary
    {
        get
        {
            if (_doc is null) return "";
            var known = new HashSet<string>(ThemeDocument.ColorKeys.Concat(["name", "dataColors"]), StringComparer.Ordinal);
            var extra = _doc.Root.Where(kv => !known.Contains(kv.Key)).Select(kv => kv.Key).ToList();
            return extra.Count == 0 ? "El tema solo contiene colores." :
                $"Además contiene {string.Join(", ", extra.Take(6))}{(extra.Count > 6 ? "…" : "")}: se conservan intactos (edítelos en la pestaña JSON).";
        }
    }

    // Vista previa esquemática
    public string PreviewBackground => ColorKeys.FirstOrDefault(k => k.Key == "background") is { IsSet: true } b ? b.Hex : "#FFFFFF";
    public string PreviewForeground => ColorKeys.FirstOrDefault(k => k.Key == "foreground") is { IsSet: true } f ? f.Hex : "#252423";
    public string PreviewAccent => ColorKeys.FirstOrDefault(k => k.Key == "tableAccent") is { IsSet: true } a ? a.Hex : (DataColors.FirstOrDefault()?.Hex ?? "#118DFF");
    public List<PreviewBar> PreviewBars
    {
        get
        {
            var heights = new[] { 0.55, 0.85, 0.4, 0.7, 0.95, 0.5, 0.65, 0.3 };
            var cols = DataColors.Select(c => c.Hex).DefaultIfEmpty("#118DFF").ToList();
            return heights.Select((h, i) => new PreviewBar(cols[i % cols.Count], h * 96)).ToList();
        }
    }
    public List<string> PreviewPie => DataColors.Take(4).Select(c => c.Hex).ToList();

    // ---------- Comparar y combinar ----------
    [ObservableProperty] private ThemeListItem? _compareWith;
    [ObservableProperty] private string? _compareFile;
    public ObservableCollection<DiffItem> Differences { get; } = [];
    [ObservableProperty] private bool _hasCompared;
    public string CompareTitle => CompareFile != null ? Path.GetFileName(CompareFile) : CompareWith?.Name ?? "";

    // ---------- Creación ----------
    [ObservableProperty] private bool _isCreateOpen;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _busyText = "";
    public ObservableCollection<BrandProfile> Profiles { get; } = [];
    [ObservableProperty] private BrandProfile? _pickedProfile;
    [ObservableProperty] private int _extractCount = 6;
    [ObservableProperty] private bool _excludeNeutrals = true;

    public override void OnNavigatedTo(object? parameter) => Reload(FilePath);

    public override bool CanLeave() => ConfirmDiscard();

    private bool ConfirmDiscard()
    {
        FlushJson();
        if (!HasEditor || !IsDirty) return true;
        return Dialogs.Confirm("Cambios sin guardar", $"El tema «{ThemeName}» tiene cambios sin guardar. ¿Descartarlos?", "Descartar", destructive: true);
    }

    private void Reload(string? selectPath = null)
    {
        try
        {
            _all = App.Themes.List().Select(t =>
            {
                IReadOnlyList<string> colors;
                try { colors = ThemeDocument.Load(t.FilePath).DataColors.Take(8).Select(c => c.Hex).ToList(); }
                catch (Exception ex) when (ex is BrandStudioException or IOException) { colors = []; }
                return new ThemeListItem(t, colors);
            }).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _all = [];
            Shell.Notify("No se pudo leer la biblioteca de temas: " + ex.Message, ToastKind.Error);
        }
        ApplyFilter();
        if (HasEditor && IsDirty) return;
        var target = (selectPath != null ? Themes.FirstOrDefault(t => PathEq(t.FilePath, selectPath)) : null) ?? Themes.FirstOrDefault();
        _suppressSelection = true;
        Selected = target;
        _suppressSelection = false;
        if (target != null) OpenStored(target);
        else if (!HasEditor || FilePath != null) CloseEditor();
    }

    private static bool PathEq(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private void ApplyFilter()
    {
        var keep = Selected;
        Themes.Clear();
        foreach (var t in _all.Where(t => string.IsNullOrWhiteSpace(Search) || t.Name.Contains(Search, StringComparison.CurrentCultureIgnoreCase))) Themes.Add(t);
        OnPropertyChanged(nameof(HasThemes));
        OnPropertyChanged(nameof(HasNoResults));
        OnPropertyChanged(nameof(CountLabel));
        if (keep != null && Themes.Contains(keep)) { _suppressSelection = true; Selected = keep; _suppressSelection = false; }
    }

    partial void OnSearchChanged(string value) => ApplyFilter();

    partial void OnSelectedChanged(ThemeListItem? oldValue, ThemeListItem? newValue)
    {
        if (_suppressSelection || newValue is null) return;
        if (FilePath != null && PathEq(FilePath, newValue.FilePath)) return;
        if (!ConfirmDiscard())
        {
            System.Windows.Application.Current.Dispatcher.BeginInvoke(() =>
            {
                _suppressSelection = true;
                Selected = FilePath != null ? Themes.FirstOrDefault(t => PathEq(t.FilePath, FilePath)) : null;
                _suppressSelection = false;
            });
            return;
        }
        OpenStored(newValue);
    }

    private void OpenStored(ThemeListItem item)
    {
        try { LoadDocument(ThemeDocument.Load(item.FilePath), item.FilePath, dirty: false); }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException)
        {
            CloseEditor();
            Shell.Notify($"No se pudo abrir «{item.Name}»: {ex.Message}", ToastKind.Error);
        }
    }

    private void CloseEditor()
    {
        _doc = null;
        FilePath = null;
        HasEditor = false;
        IsDirty = false;
    }

    /// <summary>Carga un documento en el editor (visual, JSON y validación).</summary>
    private void LoadDocument(ThemeDocument doc, string? path, bool dirty)
    {
        _doc = doc;
        FilePath = path;
        HasEditor = true;
        Differences.Clear();
        HasCompared = false;
        RefreshVisualFromDoc();
        RefreshJsonFromDoc();
        Revalidate();
        IsDirty = dirty;
    }

    private void RefreshVisualFromDoc()
    {
        if (_doc is null) return;
        _syncing = true;
        try
        {
            ThemeName = _doc.Name;
            DataColors.Clear();
            foreach (var c in _doc.DataColors) DataColors.Add(TrackColor(new ColorItem(c.HexWithAlpha)));
            ColorKeys.Clear();
            foreach (var key in ThemeDocument.ColorKeys)
            {
                var item = new ThemeColorKeyItem(key, ThemeColorKeyItem.LabelFor(key), ThemeColorKeyItem.GroupFor(key), _doc.GetColor(key)?.HexWithAlpha);
                item.Changed += OnVisualChanged;
                ColorKeys.Add(item);
            }
            var order = new[] { "Fondos", "Texto y estructura", "Acentos", "Estados (semánticos)", "Escalas divergentes" };
            ColorGroups = ColorKeys.GroupBy(k => k.Group).OrderBy(g => Array.IndexOf(order, g.Key)).Select(g => new ThemeColorGroup(g.Key, g.ToList())).ToList();
            OnPropertyChanged(nameof(ColorGroups));
        }
        finally { _syncing = false; }
        RaisePreview();
    }

    private ColorItem TrackColor(ColorItem c)
    {
        c.Changed += OnVisualChanged;
        return c;
    }

    private void RaisePreview()
    {
        OnPropertyChanged(nameof(PreviewBackground));
        OnPropertyChanged(nameof(PreviewForeground));
        OnPropertyChanged(nameof(PreviewAccent));
        OnPropertyChanged(nameof(PreviewBars));
        OnPropertyChanged(nameof(PreviewPie));
        OnPropertyChanged(nameof(UnknownSummary));
    }

    private void RefreshJsonFromDoc()
    {
        if (_doc is null) return;
        _syncing = true;
        try { JsonText = _doc.ToJson(); JsonError = null; }
        finally { _syncing = false; }
    }

    private void Revalidate()
    {
        Issues.Clear();
        if (_doc != null)
            foreach (var i in ThemeValidator.Validate(_doc).OrderBy(i => i.IsError ? 0 : i.Severity == "Advertencia" ? 1 : 2)) Issues.Add(new IssueItem(i));
        OnPropertyChanged(nameof(ErrorCount));
        OnPropertyChanged(nameof(WarningCount));
        OnPropertyChanged(nameof(InfoCount));
        OnPropertyChanged(nameof(ValidationSummary));
        OnPropertyChanged(nameof(ValidationStatus));
    }

    /// <summary>Editor visual → documento JSON (solo se tocan name, dataColors y las claves de color).</summary>
    private void OnVisualChanged()
    {
        if (_syncing || _doc is null) return;
        _doc.Name = ThemeName;
        _doc.DataColors = DataColors.Select(c => c.Value).Where(v => v.HasValue).Select(v => v!.Value).ToList();
        foreach (var k in ColorKeys)
            _doc.SetColor(k.Key, k.IsSet && ColorValue.TryParse(k.Hex, out var cv) ? cv : null);
        RefreshJsonFromDoc();
        Revalidate();
        RaisePreview();
        IsDirty = true;
    }

    partial void OnThemeNameChanged(string value) => OnVisualChanged();

    partial void OnJsonTextChanged(string value)
    {
        if (_syncing) return;
        IsDirty = true;
        _jsonTimer.Stop();
        _jsonTimer.Start();
    }

    /// <summary>Editor JSON → documento y editor visual. Si el JSON no es válido se conserva el último documento correcto.</summary>
    private void ApplyJsonText()
    {
        if (_doc is null) return;
        try
        {
            var parsed = ThemeDocument.Parse(JsonText);
            _doc = parsed;
            JsonError = null;
            RefreshVisualFromDoc();
            Revalidate();
        }
        catch (BrandStudioException ex) { JsonError = ex.Message; }
    }

    private void FlushJson()
    {
        if (_jsonTimer.IsEnabled) { _jsonTimer.Stop(); ApplyJsonText(); }
    }

    partial void OnSectionChanged(ThemeSection oldValue, ThemeSection newValue)
    {
        if (oldValue == ThemeSection.Json) FlushJson();
        if (newValue == ThemeSection.Compare && CompareWith is null && CompareFile is null)
            CompareWith = Themes.FirstOrDefault(t => FilePath is null || !PathEq(t.FilePath, FilePath));
        else if (newValue == ThemeSection.Compare) RunCompare();
    }

    // ================= Colores de datos =================

    [RelayCommand]
    private void AddDataColor()
    {
        var last = DataColors.LastOrDefault()?.Value ?? new ColorValue(0x11, 0x8D, 0xFF);
        DataColors.Add(TrackColor(new ColorItem(PaletteTools.Harmonies(last)[0].Hex)));
        OnVisualChanged();
    }

    [RelayCommand]
    private void RemoveDataColor(ColorItem? c)
    {
        if (c is null) return;
        DataColors.Remove(c);
        OnVisualChanged();
    }

    [RelayCommand]
    private void MoveColorUp(ColorItem? c)
    {
        if (c is null) return;
        var i = DataColors.IndexOf(c);
        if (i > 0) { DataColors.Move(i, i - 1); OnVisualChanged(); }
    }

    [RelayCommand]
    private void MoveColorDown(ColorItem? c)
    {
        if (c is null) return;
        var i = DataColors.IndexOf(c);
        if (i >= 0 && i < DataColors.Count - 1) { DataColors.Move(i, i + 1); OnVisualChanged(); }
    }

    [RelayCommand]
    private void ClearColorKey(ThemeColorKeyItem? k)
    {
        if (k is null) return;
        k.IsSet = false;
    }

    // ================= JSON =================

    [RelayCommand]
    private void FormatJson()
    {
        FlushJson();
        if (JsonError != null) { Shell.Notify("Corrija el JSON antes de darle formato.", ToastKind.Warning); return; }
        RefreshJsonFromDoc();
    }

    [RelayCommand]
    private void CopyJson()
    {
        try { System.Windows.Clipboard.SetText(JsonText); Shell.Notify("JSON copiado al portapapeles."); }
        catch (System.Runtime.InteropServices.COMException) { }
    }

    // ================= Persistencia =================

    [RelayCommand]
    private void Save()
    {
        FlushJson();
        if (_doc is null) return;
        if (JsonError != null) { Dialogs.Error("JSON no válido", "Corrija el JSON antes de guardar:\n" + JsonError); Section = ThemeSection.Json; return; }
        if (ErrorCount > 0 && !Dialogs.Confirm("El tema tiene errores", $"La validación ha encontrado {ErrorCount} error(es). Power BI Desktop podría rechazar el tema. ¿Guardarlo de todos modos?", "Guardar"))
        {
            Section = ThemeSection.Validation;
            return;
        }
        try
        {
            var path = App.Themes.Save(_doc, FilePath);
            FilePath = path;
            IsDirty = false;
            Shell.Notify($"Tema «{_doc.Name}» guardado en la biblioteca.", ToastKind.Success);
            App.NotifyDataChanged();
            Reload(path);
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo guardar el tema", ex.Message); }
    }

    [RelayCommand]
    private void Revert()
    {
        if (!HasEditor) return;
        if (!Dialogs.Confirm("Descartar cambios", FilePath is null ? "Se descartará el tema nuevo." : "Se restaurará la última versión guardada del tema.", "Descartar", destructive: true)) return;
        IsDirty = false;
        _jsonTimer.Stop();
        if (FilePath is null) { CloseEditor(); Reload(); return; }
        var p = FilePath;
        FilePath = null;
        Reload(p);
    }

    [RelayCommand]
    private void Import()
    {
        var files = Dialogs.OpenFiles(Dialogs.ThemeFilter, multi: true, title: "Importar temas");
        if (files.Length == 0) return;
        if (!ConfirmDiscard()) return;
        string? last = null;
        var errors = new List<string>();
        foreach (var f in files)
        {
            try { last = App.Themes.Import(f); }
            catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { errors.Add($"{Path.GetFileName(f)}: {ex.Message}"); }
        }
        if (last != null)
        {
            IsDirty = false;
            Reload(last);
            Shell.Notify(files.Length - errors.Count == 1 ? "Tema importado en la biblioteca." : $"{files.Length - errors.Count} temas importados.", ToastKind.Success);
            App.NotifyDataChanged();
        }
        if (errors.Count > 0) Dialogs.Error("Algunos temas no se han importado", string.Join("\n", errors));
    }

    [RelayCommand]
    private void Export()
    {
        FlushJson();
        if (_doc is null) return;
        if (JsonError != null) { Dialogs.Error("JSON no válido", "Corrija el JSON antes de exportar:\n" + JsonError); return; }
        var dest = Dialogs.SaveFile(Dialogs.ThemeFilter, PathSafety.SanitizeFileName(string.IsNullOrWhiteSpace(_doc.Name) ? "Tema" : _doc.Name) + ".json", "Exportar tema");
        if (dest is null) return;
        try
        {
            var tmp = dest + ".tmp";
            File.WriteAllText(tmp, _doc.ToJson(), new System.Text.UTF8Encoding(false));
            File.Move(tmp, dest, true);
            Shell.Notify($"Tema exportado a {Path.GetFileName(dest)}.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo exportar el tema", ex.Message); }
    }

    [RelayCommand]
    private void Duplicate()
    {
        FlushJson();
        if (_doc is null || !ConfirmDiscard()) return;
        var copy = _doc.Clone();
        copy.Name = _doc.Name + " (copia)";
        IsDirty = false;
        _suppressSelection = true; Selected = null; _suppressSelection = false;
        LoadDocument(copy, null, dirty: true);
    }

    [RelayCommand]
    private void Delete()
    {
        if (FilePath is null) { if (HasEditor) { IsDirty = false; CloseEditor(); Reload(); } return; }
        if (!Dialogs.Confirm("Eliminar tema", $"Se eliminará «{ThemeName}» de la biblioteca. Los perfiles que tengan una copia asociada no se verán afectados.", "Eliminar", destructive: true)) return;
        try
        {
            App.Themes.Delete(FilePath);
            IsDirty = false;
            CloseEditor();
            Reload();
            Shell.Notify("Tema eliminado.");
            App.NotifyDataChanged();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo eliminar el tema", ex.Message); }
    }

    // ================= Creación =================

    [RelayCommand]
    private void OpenCreate()
    {
        Profiles.Clear();
        try { foreach (var p in App.Profiles.LoadAll()) Profiles.Add(p); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Shell.Notify(ex.Message, ToastKind.Error); }
        PickedProfile = Profiles.FirstOrDefault();
        IsCreateOpen = true;
    }

    [RelayCommand] private void CloseCreate() => IsCreateOpen = false;

    private bool StartNew(ThemeDocument doc)
    {
        if (!ConfirmDiscard()) return false;
        IsCreateOpen = false;
        IsDirty = false;
        _suppressSelection = true; Selected = null; _suppressSelection = false;
        LoadDocument(doc, null, dirty: true);
        Section = ThemeSection.Visual;
        return true;
    }

    [RelayCommand]
    private void CreateBlank() => StartNew(ThemesFactory.Blank(UniqueName("Nuevo tema")));

    [RelayCommand]
    private void CreateFromProfile()
    {
        if (PickedProfile is null) return;
        var p = PickedProfile;
        ThemeDocument doc;
        if (!string.IsNullOrWhiteSpace(p.ThemeJson))
        {
            // El perfil ya tiene un tema asociado: se parte de él y se completa con la paleta
            try { doc = ThemeValidator.Merge(ThemeDocument.Parse(p.ThemeJson), ThemesFactory.FromPalette(p.DisplayName, p.Palette)); }
            catch (BrandStudioException) { doc = ThemesFactory.FromPalette(p.DisplayName, p.Palette); }
        }
        else doc = ThemesFactory.FromPalette(p.DisplayName, p.Palette);
        doc.Name = UniqueName($"Tema {p.DisplayName}");
        if (StartNew(doc)) Shell.Notify($"Tema creado a partir de la paleta de «{p.DisplayName}». Revíselo y guárdelo.", ToastKind.Success);
    }

    [RelayCommand]
    private async Task CreateFromLogo()
    {
        var file = Dialogs.OpenFile(Dialogs.ImageFilter, "Seleccionar logotipo");
        if (file is null) return;
        IsCreateOpen = false;
        IsBusy = true; BusyText = "Extrayendo colores del logotipo…";
        try
        {
            var count = ExtractCount; var excl = ExcludeNeutrals;
            var palette = await Task.Run(() =>
            {
                var data = File.ReadAllBytes(file);
                ImageInspector.Inspect(data);
                if (ImageInspector.DetectFormat(data) == ImageFormat.Svg)
                    throw new BrandStudioException(ErrorCode.InvalidImage, "La extracción de colores necesita una imagen de mapa de bits (PNG, JPEG, BMP o WebP).");
                var (rgba, _, _) = ImageInspector.GetRgba(data, 256);
                var colors = PaletteTools.ExtractDominant(rgba, count, excl).Select(x => x.Color).ToList();
                if (colors.Count == 0) throw new BrandStudioException(ErrorCode.InvalidImage, "No se encontraron colores predominantes. Pruebe a incluir los neutros.");
                return PaletteTools.PaletteFromColors(colors);
            });
            var doc = ThemesFactory.FromPalette(UniqueName("Tema " + Path.GetFileNameWithoutExtension(file)), palette);
            if (StartNew(doc)) Shell.Notify("Tema generado a partir de los colores del logotipo.", ToastKind.Success);
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo crear el tema", ex.Message); }
        finally { IsBusy = false; }
    }

    [RelayCommand]
    private async Task ExtractFromReport()
    {
        var file = Dialogs.OpenFile(Dialogs.ReportFilter, "Extraer el tema de un informe");
        if (file is null) return;
        IsCreateOpen = false;
        IsBusy = true; BusyText = "Leyendo el tema del informe (sin modificarlo)…";
        try
        {
            var doc = await Task.Run(() =>
            {
                // Lectura sin modificar el archivo (ZipPackage abre el PBIX solo en modo lectura por entrada)
                var analysis = ReportAnalyzer.Analyze(ReportLoader.Load(file), false);
                return analysis.CustomTheme?.Clone() ?? analysis.BaseTheme?.Clone();
            });
            if (doc is null) { Dialogs.Info("Sin tema", "El informe no contiene un tema personalizado ni un tema base legible."); return; }
            if (StartNew(doc)) Shell.Notify($"Tema «{doc.Name}» extraído de {Path.GetFileName(file)}. El informe no se ha modificado.", ToastKind.Success);
        }
        catch (BrandStudioException ex) { Dialogs.Error("No se pudo extraer el tema", ex.Message); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo extraer el tema", ex.Message); }
        finally { IsBusy = false; }
    }

    private string UniqueName(string baseName)
    {
        var name = baseName; var n = 2;
        while (_all.Any(t => string.Equals(t.Name, name, StringComparison.CurrentCultureIgnoreCase))) name = $"{baseName} {n++}";
        return name;
    }

    // ================= Comparar y combinar =================

    private ThemeDocument? LoadOther()
    {
        try
        {
            if (CompareFile != null) return ThemeDocument.Load(CompareFile);
            if (CompareWith != null) return ThemeDocument.Load(CompareWith.FilePath);
        }
        catch (Exception ex) when (ex is BrandStudioException or IOException or UnauthorizedAccessException) { Dialogs.Error("No se pudo leer el tema", ex.Message); }
        return null;
    }

    partial void OnCompareWithChanged(ThemeListItem? value)
    {
        if (value != null) CompareFile = null;
        OnPropertyChanged(nameof(CompareTitle));
        RunCompare();
    }

    partial void OnCompareFileChanged(string? value) => OnPropertyChanged(nameof(CompareTitle));

    [RelayCommand]
    private void CompareWithFile()
    {
        var f = Dialogs.OpenFile(Dialogs.ThemeFilter, "Comparar con un archivo de tema");
        if (f is null) return;
        CompareFile = f;
        RunCompare();
    }

    private void RunCompare()
    {
        FlushJson();
        Differences.Clear();
        HasCompared = false;
        if (_doc is null) return;
        var other = LoadOther();
        if (other is null) return;
        foreach (var d in ThemeValidator.Compare(_doc, other)) Differences.Add(new DiffItem(d));
        HasCompared = true;
    }

    [RelayCommand]
    private void MergeOther()
    {
        FlushJson();
        if (_doc is null) return;
        var other = LoadOther();
        if (other is null) return;
        if (!Dialogs.Confirm("Combinar temas", $"Las propiedades de «{other.Name}» prevalecerán sobre las del tema actual; el resto se conserva. El resultado queda en el editor sin guardar.", "Combinar"))
            return;
        var name = _doc.Name;
        var merged = ThemeValidator.Merge(_doc, other);
        merged.Name = name;
        _doc = merged;
        RefreshVisualFromDoc();
        RefreshJsonFromDoc();
        Revalidate();
        IsDirty = true;
        RunCompare();
        Shell.Notify("Temas combinados. Revise el resultado y guárdelo.", ToastKind.Success);
    }
}

public sealed record PreviewBar(string Color, double Height);
