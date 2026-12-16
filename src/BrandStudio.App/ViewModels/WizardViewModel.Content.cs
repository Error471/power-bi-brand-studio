using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using BrandStudio.App.Services;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Core.TextEngine;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace BrandStudio.App.ViewModels;

public sealed record CategoryOption(VisualCategory Category, string Name) : INotifyPropertyChanged
{
    private bool _included = true;
    public bool Included { get => _included; set { _included = value; PropertyChanged?.Invoke(this, new(nameof(Included))); Changed?.Invoke(); } }
    public Action? Changed { get; set; }
    public int Count { get; init; }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed record PartOption(FormatPart Part, string Name) : INotifyPropertyChanged
{
    private bool _included = true;
    public bool Included { get => _included; set { _included = value; PropertyChanged?.Invoke(this, new(nameof(Included))); Changed?.Invoke(); } }
    public Action? Changed { get; set; }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed partial class WizardViewModel
{
    // ---------- Imágenes ----------
    public ObservableCollection<ImageRow> ImageRows { get; } = [];
    [ObservableProperty] private ImageRow? _selectedImage;
    [ObservableProperty] private bool _showOnlyLogos;
    public ICollectionView? ImagesView { get; private set; }
    public IReadOnlyList<FitOption> FitModes { get; } =
    [
        new(LogoFitMode.FitCentered, "Ajustar proporcionalmente y centrar"),
        new(LogoFitMode.FitWidth, "Ajustar al ancho"),
        new(LogoFitMode.FitHeight, "Ajustar al alto"),
        new(LogoFitMode.KeepOriginalSize, "Mantener tamaño de la imagen nueva"),
    ];
    public int ImagesToReplace => ImageRows.Count(r => r.Replace && r.NewImage != null);

    private void BuildImageRows(ReportAnalysis a)
    {
        ImageRows.Clear();
        foreach (var asset in a.Images.OrderByDescending(i => i.LogoConfidence).ThenByDescending(i => i.ReferenceCount))
            ImageRows.Add(new ImageRow(asset, OnImagesChanged));
        ImagesView = CollectionViewSource.GetDefaultView(ImageRows);
        ImagesView.Filter = o => !ShowOnlyLogos || o is ImageRow { IsLikelyLogo: true };
        OnPropertyChanged(nameof(ImagesView));
        SelectedImage = ImageRows.FirstOrDefault();
    }

    partial void OnShowOnlyLogosChanged(bool value) => ImagesView?.Refresh();

    private void OnImagesChanged()
    {
        OnPropertyChanged(nameof(ImagesToReplace));
        InvalidatePlan();
    }

    [RelayCommand]
    private void ChooseReplacement(ImageRow? row)
    {
        row ??= SelectedImage;
        if (row is null) return;
        var file = Dialogs.OpenFile(Dialogs.ImageFilter, $"Imagen que sustituirá a «{row.Name}»");
        if (file is null) return;
        if (LoadImageFile(file) is { } data) { row.SetNewImage(data, Path.GetFileName(file)); OnImagesChanged(); }
    }

    /// <summary>Aplica la misma imagen a todos los candidatos a logotipo (sustitución masiva).</summary>
    [RelayCommand]
    private void ReplaceAllLogos()
    {
        var file = Dialogs.OpenFile(Dialogs.ImageFilter, "Logotipo que sustituirá a todos los candidatos");
        if (file is null || LoadImageFile(file) is not { } data) return;
        var targets = ImageRows.Where(r => r.IsLikelyLogo).ToList();
        if (targets.Count == 0 && SelectedImage != null) targets.Add(SelectedImage);
        foreach (var r in targets) r.SetNewImage(data, Path.GetFileName(file));
        OnImagesChanged();
        App.Shell().Notify($"Logotipo asignado a {targets.Count} imagen(es) en todas sus páginas.", ToastKind.Success);
    }

    [RelayCommand]
    private void ClearReplacement(ImageRow? row)
    {
        row ??= SelectedImage;
        row?.ClearNewImage();
        OnImagesChanged();
    }

    [RelayCommand]
    private void UseProfileLogo(ImageRow? row)
    {
        row ??= SelectedImage;
        var logo = SelectedProfile?.PrimaryLogo;
        if (row is null || logo?.Data is null) { App.Shell().Notify("El perfil seleccionado no tiene logotipo principal.", ToastKind.Warning); return; }
        row.SetNewImage(logo.Data, logo.Name, logo.Id);
        OnImagesChanged();
    }

    private static byte[]? LoadImageFile(string file)
    {
        try
        {
            var data = File.ReadAllBytes(file);
            var meta = ImageInspector.Inspect(data);
            if (meta.Format == ImageFormat.Svg) SvgSanitizer.EnsureSafe(data);
            if (meta.Format == ImageFormat.Unknown) throw new InvalidDataException("Formato de imagen no reconocido.");
            return data;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BrandStudio.Core.Common.BrandStudioException or NotSupportedException or InvalidDataException)
        {
            Dialogs.Error("No se puede usar la imagen", ex.Message);
            return null;
        }
    }

    // ---------- Textos ----------
    public ObservableCollection<TextRuleRow> TextRules { get; } = [];
    public ObservableCollection<TextMatchRow> TextMatches { get; } = [];
    [ObservableProperty] private bool _includePageNames;
    private readonly HashSet<string> _deselectedTexts = [];
    public int SelectedTextMatches => TextMatches.Count(m => m.Selected);
    public int OverflowCount => TextMatches.Count(m => m.Selected && m.Overflow);

    [RelayCommand]
    private void AddTextRule()
    {
        TextRules.Add(new TextRuleRow(OnTextRulesChanged));
    }

    [RelayCommand]
    private void RemoveTextRule(TextRuleRow r)
    {
        TextRules.Remove(r);
        OnTextRulesChanged();
    }

    partial void OnIncludePageNamesChanged(bool value) => OnTextRulesChanged();

    private void OnTextRulesChanged()
    {
        InvalidatePlan();
        Debounce(RefreshTextMatches);
    }

    public void RefreshTextMatches()
    {
        foreach (var m in TextMatches) if (!m.Selected) _deselectedTexts.Add(m.Key); else _deselectedTexts.Remove(m.Key);
        foreach (var m in TextMatches) m.PropertyChanged -= OnMatchChanged;
        TextMatches.Clear();
        if (Analysis is null) return;
        var rules = TextRules.Where(r => r.Enabled && r.Find.Length > 0).Select(r => r.ToRule()).ToList();
        if (rules.Count > 0)
        {
            var occ = Analysis.Texts.Where(t => IncludePageNames || t.Kind != TextKind.PageName).ToList();
            foreach (var m in TextReplacer.FindMatches(occ, rules).Take(2000))
            {
                var row = new TextMatchRow(m, !_deselectedTexts.Contains(m.Occurrence.StableKey));
                row.PropertyChanged += OnMatchChanged;
                TextMatches.Add(row);
            }
        }
        OnPropertyChanged(nameof(SelectedTextMatches));
        OnPropertyChanged(nameof(OverflowCount));
    }

    private void OnMatchChanged(object? s, PropertyChangedEventArgs e)
    {
        if (s is TextMatchRow r)
        {
            if (r.Selected) _deselectedTexts.Remove(r.Key); else _deselectedTexts.Add(r.Key);
        }
        OnPropertyChanged(nameof(SelectedTextMatches));
        OnPropertyChanged(nameof(OverflowCount));
        InvalidatePlan();
    }

    [RelayCommand]
    private void SelectAllMatches(string? value)
    {
        var v = value != "false";
        foreach (var m in TextMatches) m.Selected = v;
    }

    // ---------- Páginas y visuales ----------
    public ObservableCollection<TreeNode> Tree { get; } = [];
    public ObservableCollection<CategoryOption> Categories { get; } = [];
    public ObservableCollection<PartOption> Parts { get; } = [];
    public ObservableCollection<string> VisualTypes { get; } = [];
    [ObservableProperty] private string _treeSearch = "";
    [ObservableProperty] private string _typeFilter = "Todos los tipos";
    [ObservableProperty] private string _contentFilter = "Todos";
    [ObservableProperty] private bool _includeHiddenPages = true;
    [ObservableProperty] private bool _includeReportLevel = true;
    [ObservableProperty] private TreeNode? _selectedNode;
    public IReadOnlyList<string> ContentFilters { get; } = ["Todos", "Con colores", "Con imágenes", "Con formato condicional", "Visuales personalizados", "Protegidos", "Excluidos"];
    private readonly HashSet<string> _excludedVisualTypes = new(StringComparer.OrdinalIgnoreCase);

    public int SelectedPages => Tree.FirstOrDefault()?.Children.Count(p => p.IsChecked != false && (IncludeHiddenPages || !p.IsHiddenPage)) ?? 0;
    public int SelectedVisuals => Tree.FirstOrDefault()?.Children.Where(p => IncludeHiddenPages || !p.IsHiddenPage).SelectMany(p => p.Children).Count(v => v.IsChecked == true) ?? 0;
    public int TotalVisuals => Tree.FirstOrDefault()?.Children.Sum(p => p.Children.Count) ?? 0;
    public int ProtectedVisualCount => Tree.FirstOrDefault()?.Descendants().Count(n => n.Kind == TreeNodeKind.Visual && n.IsProtected) ?? 0;

    private void BuildTree(ReportAnalysis a)
    {
        Tree.Clear();
        var root = new TreeNode { Kind = TreeNodeKind.Report, Name = a.Document.Name, Glyph = "", Detail = $"{a.PageCount} páginas · {a.VisualCount} visuales", IsExpanded = true, Changed = OnScopeChanged };
        var colorVisuals = a.Colors.Where(c => c.Location.VisualId != null).Select(c => c.Location.PageId + "/" + c.Location.VisualId).ToHashSet();
        var condVisuals = a.Colors.Where(c => c.InConditionalFormatting && c.Location.VisualId != null).Select(c => c.Location.PageId + "/" + c.Location.VisualId).ToHashSet();
        var imageVisuals = a.Images.SelectMany(i => i.References).Where(r => r.Location.VisualId != null).Select(r => r.Location.PageId + "/" + r.Location.VisualId).ToHashSet();
        foreach (var p in a.Document.Pages.OrderBy(p => p.Order))
        {
            var detail = $"{p.Visuals.Count(v => !v.IsGroup)} visuales" + (p.IsHidden ? " · oculta" : "") + p.Kind switch { PageKind.Tooltip => " · tooltip", PageKind.Drillthrough => " · drillthrough", _ => "" };
            var page = new TreeNode { Parent = root, Kind = TreeNodeKind.Page, Name = p.DisplayName, Id = p.Id, PageId = p.Id, Glyph = p.IsHidden ? "" : "", Detail = detail, IsHiddenPage = p.IsHidden };
            foreach (var v in p.Visuals.Where(v => !v.IsGroup).OrderBy(v => v.Position.Z))
            {
                var key = p.Id + "/" + v.Id;
                page.Children.Add(new TreeNode
                {
                    Parent = page, Kind = TreeNodeKind.Visual, Name = v.DisplayLabel, Id = v.Id, PageId = p.Id,
                    VisualType = VisualTypeCatalog.GetDisplayName(v.VisualType), Category = VisualTypeCatalog.GetCategory(v.VisualType, v.IsCustomVisual),
                    Glyph = v.IsCustomVisual ? "" : "", Detail = VisualTypeCatalog.GetDisplayName(v.VisualType) + (v.IsCustomVisual ? " · personalizado" : "")
                        + (v.IsColorLocked ? " · colores bloqueados" : ""),
                    HasColors = colorVisuals.Contains(key), HasImages = imageVisuals.Contains(key), HasConditional = condVisuals.Contains(key), IsCustom = v.IsCustomVisual,
                });
            }
            root.Children.Add(page);
        }
        Tree.Add(root);

        Categories.Clear();
        foreach (var g in a.Document.AllVisuals.Where(v => !v.IsGroup).GroupBy(v => VisualTypeCatalog.GetCategory(v.VisualType, v.IsCustomVisual)).OrderByDescending(g => g.Count()))
            Categories.Add(new CategoryOption(g.Key, VisualTypeCatalog.GetCategoryName(g.Key)) { Count = g.Count(), Changed = OnScopeChanged });
        Parts.Clear();
        foreach (var part in Enum.GetValues<FormatPart>().Where(p => p != FormatPart.Other))
            Parts.Add(new PartOption(part, VisualTypeCatalog.GetFormatPartName(part)) { Changed = OnScopeChanged });
        VisualTypes.Clear();
        VisualTypes.Add("Todos los tipos");
        foreach (var t in root.Descendants().Where(n => n.Kind == TreeNodeKind.Visual).Select(n => n.VisualType).Distinct().OrderBy(t => t)) VisualTypes.Add(t);
        RaiseScope();
    }

    private void OnScopeChanged()
    {
        RaiseScope();
        InvalidatePlan();
    }

    private void RaiseScope()
    {
        OnPropertyChanged(nameof(SelectedPages));
        OnPropertyChanged(nameof(SelectedVisuals));
        OnPropertyChanged(nameof(TotalVisuals));
        OnPropertyChanged(nameof(ProtectedVisualCount));
    }

    partial void OnIncludeHiddenPagesChanged(bool value) => OnScopeChanged();
    partial void OnIncludeReportLevelChanged(bool value) => InvalidatePlan();
    partial void OnTreeSearchChanged(string value) => FilterTree();
    partial void OnTypeFilterChanged(string value) => FilterTree();
    partial void OnContentFilterChanged(string value) => FilterTree();

    private void FilterTree()
    {
        var root = Tree.FirstOrDefault();
        if (root is null) return;
        var q = TreeSearch.Trim();
        var any = q.Length > 0 || TypeFilter != "Todos los tipos" || ContentFilter != "Todos";
        foreach (var page in root.Children)
        {
            var pageMatch = q.Length > 0 && (page.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || page.Id.Contains(q, StringComparison.OrdinalIgnoreCase));
            var visible = 0;
            foreach (var v in page.Children)
            {
                var ok = (q.Length == 0 || pageMatch || v.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || v.Id.Contains(q, StringComparison.OrdinalIgnoreCase) || v.VisualType.Contains(q, StringComparison.CurrentCultureIgnoreCase))
                         && (TypeFilter == "Todos los tipos" || v.VisualType == TypeFilter)
                         && ContentFilter switch
                         {
                             "Con colores" => v.HasColors,
                             "Con imágenes" => v.HasImages,
                             "Con formato condicional" => v.HasConditional,
                             "Visuales personalizados" => v.IsCustom,
                             "Protegidos" => v.IsProtected,
                             "Excluidos" => v.IsChecked == false,
                             _ => true,
                         };
                v.IsVisible = ok;
                if (ok) visible++;
            }
            page.IsVisible = !any || visible > 0 || pageMatch;
            if (any && visible > 0) page.IsExpanded = true;
        }
    }

    [RelayCommand]
    private void SelectAllPages(string? value)
    {
        var root = Tree.FirstOrDefault();
        if (root != null) root.IsChecked = value != "false";
    }

    [RelayCommand]
    private void ExpandAll(string? value)
    {
        var root = Tree.FirstOrDefault();
        if (root is null) return;
        foreach (var p in root.Children) p.IsExpanded = value != "false";
    }

    [RelayCommand]
    private void ToggleProtect(TreeNode? n)
    {
        if (n is null) return;
        if (n.Kind == TreeNodeKind.Visual) n.IsProtected = !n.IsProtected;
        else
        {
            var v = !n.Descendants().Where(d => d.Kind == TreeNodeKind.Visual).All(d => d.IsProtected);
            foreach (var d in n.Descendants().Where(d => d.Kind == TreeNodeKind.Visual)) d.IsProtected = v;
        }
        OnScopeChanged();
    }

    [RelayCommand]
    private void ExcludeVisualType(TreeNode? n)
    {
        if (n is null || n.Kind != TreeNodeKind.Visual) return;
        var root = Tree.First();
        foreach (var v in root.Descendants().Where(d => d.Kind == TreeNodeKind.Visual && d.VisualType == n.VisualType)) v.IsChecked = false;
        App.Shell().Notify($"Se han excluido todos los visuales de tipo «{n.VisualType}».", ToastKind.Info);
    }

    private void ApplyScopeToTree(ScopeSelection s)
    {
        var root = Tree.FirstOrDefault();
        if (root is null) return;
        IncludeHiddenPages = s.IncludeHiddenPages;
        IncludeReportLevel = s.IncludeReportLevelFormatting;
        foreach (var page in root.Children)
        {
            foreach (var v in page.Children)
            {
                var key = page.Id + "/" + v.Id;
                v.IsChecked = !s.ExcludedPages.Contains(page.Id) && !s.ExcludedVisuals.Contains(key);
                v.IsProtected = s.ProtectedVisuals.Contains(key);
            }
            if (page.Children.Count == 0) page.IsChecked = !s.ExcludedPages.Contains(page.Id);
            else page.RecomputeFromChildren();
        }
        foreach (var c in Categories) c.Included = !s.ExcludedCategories.Contains(c.Category);
        foreach (var p in Parts) p.Included = !s.ExcludedParts.Contains(p.Part);
        _excludedVisualTypes.Clear();
        foreach (var t in s.ExcludedVisualTypes) _excludedVisualTypes.Add(t);
        RaiseScope();
    }

    private ScopeSelection BuildScope()
    {
        var s = new ScopeSelection { IncludeHiddenPages = IncludeHiddenPages, IncludeReportLevelFormatting = IncludeReportLevel };
        var root = Tree.FirstOrDefault();
        if (root != null)
            foreach (var page in root.Children)
            {
                if (page.IsChecked == false) { s.ExcludedPages.Add(page.Id); continue; }
                foreach (var v in page.Children)
                {
                    if (v.IsChecked == false) s.ExcludedVisuals.Add(page.Id + "/" + v.Id);
                    if (v.IsProtected) s.ProtectedVisuals.Add(page.Id + "/" + v.Id);
                }
            }
        foreach (var c in Categories.Where(c => !c.Included)) s.ExcludedCategories.Add(c.Category);
        foreach (var p in Parts.Where(p => !p.Included)) s.ExcludedParts.Add(p.Part);
        foreach (var t in _excludedVisualTypes) s.ExcludedVisualTypes.Add(t);
        return s;
    }
}


/// <summary>Opción de ajuste de logotipo (ToString para el cuadro de selección).</summary>
public sealed record FitOption(LogoFitMode Key, string Value)
{
    public override string ToString() => Value;
}
