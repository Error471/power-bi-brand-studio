using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Core.TextEngine;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BrandStudio.App.ViewModels;

/// <summary>Fila de la tabla de colores detectados.</summary>
public sealed partial class ColorRow : ObservableObject
{
    private readonly Action _changed;
    public ColorInventoryEntry Entry { get; }
    public string Hex => Entry.Hex;
    public int Explicit => Entry.ExplicitCount;
    public int Inherited => Entry.InheritedCount;
    public int ThemeCount => Entry.ThemeCount;
    public int Total => Entry.TotalCount;
    public int PageCount => Entry.Pages.Count;
    public string PagesTooltip => Entry.Pages.Count == 0 ? "Tema o nivel de informe" : string.Join("\n", Entry.Pages);
    public int Visuals => Entry.VisualCount;
    public string Parts => Entry.PartsSummary;
    /// <summary>
    /// Clasificación mostrada. El principal y el secundario del informe (los que pintan los datos en más visuales) son
    /// colores de marca aunque algunas series tengan nombres de estado («Abandonada», «Cancelado»…): no se protegen
    /// automáticamente, aunque el usuario puede protegerlos.
    /// </summary>
    public SemanticClass Semantic => NeedsSemanticUnprotect ? SemanticClass.Corporate : Entry.Semantic;
    /// <summary>true si es principal o secundario pero el clasificador lo consideraba de estado o ambiguo.</summary>
    public bool NeedsSemanticUnprotect => (IsMainRole || Entry.IsGeneratedRange || Entry.Role is ColorRole.PrimaryShade or ColorRole.SecondaryShade)
                                          && Entry.Semantic is SemanticClass.Semantic or SemanticClass.Ambiguous;
    public string SemanticLabel => ColorInventoryEntry.SemanticLabel(Semantic);
    public string SemanticShort => Semantic switch
    {
        SemanticClass.Corporate => "Corporativo",
        SemanticClass.Neutral => "Neutro",
        SemanticClass.Semantic => "Estado",
        SemanticClass.Conditional => "Condicional",
        SemanticClass.Ambiguous => "Ambiguo",
        _ => SemanticLabel,
    };
    public string SemanticReason => NeedsSemanticUnprotect
        ? $"{RoleLabel} del informe: pinta los datos de {Entry.DataVisualCount} visuales. Se trata como color de marca aunque algunas series tengan nombres de estado ({Entry.SemanticReason})."
        : Entry.SemanticReason;
    public bool IsSensitive => Semantic is SemanticClass.Semantic or SemanticClass.Ambiguous;
    public double Lightness { get; }
    public int Group { get; set; }

    // Función del color en el informe (principal, secundario…) y proporción de visuales que lo usan
    public ColorRole Role => Entry.Role;
    public string RoleLabel => ColorInventoryEntry.RoleLabel(Entry.Role);
    public bool HasRole => Entry.Role != ColorRole.None;
    public bool IsMainRole => Entry.Role is ColorRole.Primary or ColorRole.Secondary;
    public int RoleOrder => Entry.Role switch
    {
        ColorRole.Primary => 0, ColorRole.Secondary => 1, ColorRole.Accent => 2, ColorRole.Background => 3, ColorRole.Text => 4,
        ColorRole.Border => 5, ColorRole.Overlay => 6, ColorRole.PrimaryShade => 7, ColorRole.SecondaryShade => 8, ColorRole.SeriesRange => 8, _ => 9,
    };
    /// <summary>Tono del principal o del secundario: referencia al tema que cambia sola con su color.</summary>
    public bool IsShade => Entry.Role is ColorRole.PrimaryShade or ColorRole.SecondaryShade;
    /// <summary>Se muestra en el panel de colores principales y en los accesos del selector (los tonos no).</summary>
    public bool IsPanelRole => HasRole && !IsShade && Entry.Role != ColorRole.SeriesRange;
    /// <summary>Grupo de la tabla de colores: los principales a la vista; la gama de series y el resto, plegados.</summary>
    public string GroupName => IsPanelRole ? MainGroupName : IsSeriesRange || IsShade ? "Gama de series" : "Otros colores del informe";
    public int GroupOrder => IsPanelRole ? 0 : IsSeriesRange || IsShade ? 1 : 2;
    public const string MainGroupName = "Colores principales del informe";
    /// <summary>Color de la gama de series (colores de datos del tema a partir del tercero).</summary>
    public bool IsSeriesRange => Entry.Role == ColorRole.SeriesRange;
    /// <summary>El destino lo ha calculado la aplicación a partir del principal y el secundario (no el usuario).</summary>
    public bool IsAutoTarget { get; private set; }
    private bool _settingAuto;

    /// <summary>Destino calculado automáticamente (gama de series); se distingue de los que fija el usuario.</summary>
    public void SetAutoTarget(string? hex)
    {
        _settingAuto = true;
        Target = hex;
        IsAutoTarget = hex != null;
        _settingAuto = false;
        OnPropertyChanged(nameof(IsAutoTarget));
    }

    /// <summary>Color bloqueado (capa translúcida de las tablas de detalle o visual con los colores bloqueados).</summary>
    public bool IsLocked => Entry.IsLocked;
    public string LockReason => Entry.LockReason;
    /// <summary>Texto bajo el código: la función del color o, si no tiene, «Bloqueado».</summary>
    public string RoleCaption => HasRole ? RoleLabel : IsLocked ? "Bloqueado" : "";
    public bool HasRoleCaption => RoleCaption.Length > 0;
    public string RoleTooltip => IsLocked ? $"{LockReason} Desmarque «Prot.» para poder cambiarlo." : UsageTooltip;
    /// <summary>Se le puede asignar un color de destino (no protegido y no derivado del tema).</summary>
    public bool CanSetTarget => !IsProtected && !IsShade;
    public int StyleVisuals => Entry.StyleVisualCount;
    /// <summary>Proporción de visuales (0–1) para la barra de uso.</summary>
    public double Share => Entry.VisualShare;
    public string ShareText => Entry.VisualShare >= 0.005 ? $"{Entry.VisualShare * 100:0} %" : Entry.StyleVisualCount > 0 ? "<1 %" : "—";
    public string UsageSummary => Entry.StyleVisualCount == 1 ? "1 visual" : $"{Entry.StyleVisualCount} visuales";
    public string UsageTooltip =>
        (Entry.Role switch
        {
            ColorRole.Text => $"Texto de los valores: color de los números y etiquetas de {Entry.ValueTextVisualCount} visuales (etiquetas de datos, ejes, leyendas, títulos, tablas, tarjetas). Asígnele un destino para cambiar solo esos textos. ",
            ColorRole.Border => $"Bordes: color del borde de {Entry.BorderVisualCount} visuales y de los contornos de tablas y segmentadores. Asígnele un destino para cambiar solo los bordes. ",
            ColorRole.SeriesRange => $"Gama de series: color n.º {(Entry.ThemeDataColorIndex ?? 0) + 1} de los datos del tema, usado por la tercera serie y siguientes de los visuales. Al asignar un destino al principal o al secundario se recalcula solo, en la misma familia de colores; también puede cambiarlo a mano. ",
            ColorRole.Overlay => "Fondo translúcido que aparece detrás de una tabla de detalle al abrirla (capa que cubre la página). Bloqueado por defecto. ",
            ColorRole.PrimaryShade or ColorRole.SecondaryShade => $"{RoleLabel}: color de las series siguientes, guardado como tono del color del tema. Cambia automáticamente con el {(Entry.Role == ColorRole.PrimaryShade ? "principal" : "secundario")}; no necesita destino. ",
            _ => HasRole ? $"{RoleLabel} del informe. " : "",
        }) +
        $"Presente en {UsageSummary} ({ShareText} del informe)" +
        (Entry.DataVisualCount > 0 ? $"; como color de datos en {Entry.DataVisualCount}." : ".") +
        (Entry.HasConditionalUsage ? " Además aparece en formato condicional." : "") +
        (Entry.HiddenSeriesCount > 0 ? $" No cuentan {Entry.HiddenSeriesCount} formatos de series que ya no aparecen en su visual." : "");

    [ObservableProperty] private string? _target;
    [ObservableProperty] private bool _enabled = true;
    /// <summary>Estado de protección efectivo mostrado en la tabla.</summary>
    [ObservableProperty] private bool _isProtected;
    /// <summary>true si el usuario ha cambiado la protección automática.</summary>
    public bool ProtectionOverridden { get; private set; }
    private bool _loading;

    public ColorRow(ColorInventoryEntry e, bool protectSemantic, Action changed)
    {
        Entry = e;
        _changed = changed;
        Lightness = ColorMath.ToOkLch(e.Color).L;
        _loading = true;
        IsProtected = protectSemantic && IsSensitive || IsLocked;
        _loading = false;
    }

    public bool HasTarget => Target != null && !string.Equals(Target, Hex, StringComparison.OrdinalIgnoreCase);
    public string StatusLabel => IsProtected ? (IsLocked && !ProtectionOverridden ? "Bloqueado" : "Protegido") : HasTarget && Enabled ? "Se sustituirá" : "Sin cambios";

    public void ResetProtection(bool protectSemantic)
    {
        _loading = true;
        ProtectionOverridden = false;
        IsProtected = protectSemantic && IsSensitive || IsLocked;
        _loading = false;
        OnPropertyChanged(nameof(StatusLabel));
    }

    public void SetProtection(bool value, bool overridden)
    {
        _loading = true;
        IsProtected = value;
        ProtectionOverridden = overridden;
        _loading = false;
        OnPropertyChanged(nameof(StatusLabel));
    }

    partial void OnTargetChanged(string? value)
    {
        if (!_settingAuto && IsAutoTarget) { IsAutoTarget = false; OnPropertyChanged(nameof(IsAutoTarget)); }
        OnPropertyChanged(nameof(HasTarget));
        OnPropertyChanged(nameof(StatusLabel));
        if (!_loading) _changed();
    }
    partial void OnEnabledChanged(bool value) { OnPropertyChanged(nameof(StatusLabel)); if (!_loading) _changed(); }
    partial void OnIsProtectedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSetTarget));
        if (_loading) return;
        ProtectionOverridden = true;
        OnPropertyChanged(nameof(StatusLabel));
        _changed();
    }
}

/// <summary>Aparición concreta de un color (detalle de ubicación).</summary>
public sealed record ColorOccurrenceRow(string Page, string Visual, string Property, string Kind, string Semantic, string Raw);

/// <summary>Imagen detectada en el informe y su posible sustitución.</summary>
public sealed partial class ImageRow : ObservableObject
{
    private readonly Action _changed;
    public ImageAsset Asset { get; }
    public string Name => Asset.Name;
    public BitmapSource? Thumbnail { get; }
    public string Dimensions => Asset.Metadata is { } m ? $"{m.Width} × {m.Height}" : "—";
    public string Format => Asset.Metadata?.FormatName ?? "—";
    public long Size => Asset.Data.LongLength;
    public string Pages => Asset.PageNames.Count == 0 ? "Sin referencias en páginas" : string.Join(", ", Asset.PageNames);
    public int References => Asset.ReferenceCount;
    public double Confidence => Asset.LogoConfidence;
    public string ConfidenceLabel => Asset.ConfidenceLabel;
    public string ConfidenceReasons => Asset.LogoReasons.Count == 0 ? "Sin indicios de logotipo" : string.Join("\n", Asset.LogoReasons);
    public bool IsLikelyLogo => Asset.LogoConfidence >= 0.45;
    public bool HasTransparency => Asset.Metadata?.HasTransparency == true;

    [ObservableProperty] private bool _replace;
    [ObservableProperty] private byte[]? _newImage;
    [ObservableProperty] private string? _newImageName;
    [ObservableProperty] private BitmapSource? _newThumbnail;
    [ObservableProperty] private BitmapSource? _composedPreview;
    [ObservableProperty] private LogoFitMode _fit = LogoFitMode.FitCentered;
    [ObservableProperty] private double _margin;
    public string? ProfileLogoId { get; set; }

    public ImageRow(ImageAsset asset, Action changed)
    {
        Asset = asset;
        _changed = changed;
        Thumbnail = BrandStudio.App.Services.Previews.Thumbnail(asset.Data, 200);
    }

    public static BitmapSource? Freeze(BitmapSource? b)
    {
        if (b is { IsFrozen: false, CanFreeze: true }) b.Freeze();
        return b;
    }

    public void SetNewImage(byte[] data, string name, string? logoId = null)
    {
        NewImage = data;
        NewImageName = name;
        ProfileLogoId = logoId;
        NewThumbnail = BrandStudio.App.Services.Previews.Thumbnail(data, 200);
        Replace = true;
        UpdatePreview();
    }

    public void ClearNewImage()
    {
        NewImage = null;
        NewImageName = null;
        NewThumbnail = null;
        ComposedPreview = null;
        Replace = false;
    }

    public LogoPlacementOptions Placement => new() { Fit = Fit, MarginPercent = Margin, KeepVisualGeometry = true };

    /// <summary>Composición real de la nueva imagen en el lienzo de la original (la misma que se escribirá en el informe).</summary>
    public void UpdatePreview()
    {
        if (NewImage is null || Asset.Metadata is not { Width: > 0, Height: > 0 } m) { ComposedPreview = null; return; }
        try
        {
            var isSvg = ImageInspector.DetectFormat(NewImage) == ImageFormat.Svg;
            var composed = isSvg
                ? LogoComposer.ComposeSvg(NewImage, m.Width, m.Height, Placement)
                : LogoComposer.ComposeRaster(NewImage, m.Width, m.Height, Placement);
            ComposedPreview = BrandStudio.App.Services.Previews.Thumbnail(composed, 240);
        }
        catch (Exception) { ComposedPreview = null; }
    }

    partial void OnReplaceChanged(bool value) => _changed();
    partial void OnFitChanged(LogoFitMode value) { UpdatePreview(); _changed(); }
    partial void OnMarginChanged(double value) { UpdatePreview(); _changed(); }
}

public sealed partial class TextRuleRow : ObservableObject
{
    private readonly Action _changed;
    public TextRuleRow(Action changed) => _changed = changed;
    [ObservableProperty] private string _find = "";
    [ObservableProperty] private string _replace = "";
    [ObservableProperty] private bool _matchCase;
    [ObservableProperty] private bool _wholeWord;
    [ObservableProperty] private bool _exactMatch;
    [ObservableProperty] private bool _enabled = true;
    partial void OnFindChanged(string value) => _changed();
    partial void OnReplaceChanged(string value) => _changed();
    partial void OnMatchCaseChanged(bool value) => _changed();
    partial void OnWholeWordChanged(bool value) => _changed();
    partial void OnExactMatchChanged(bool value) => _changed();
    partial void OnEnabledChanged(bool value) => _changed();
    public TextRule ToRule() => new() { Find = Find, Replace = Replace, MatchCase = MatchCase, WholeWord = WholeWord, ExactMatch = ExactMatch, Enabled = Enabled };
}

public sealed partial class TextMatchRow : ObservableObject
{
    public TextMatch Match { get; }
    public TextMatchRow(TextMatch m, bool selected) { Match = m; _selected = selected; }
    public string Key => Match.Occurrence.StableKey;
    public string Location => Match.Occurrence.Location.PageName is { } p ? $"{p} › {Match.Occurrence.Location.VisualLabel ?? "Página"}" : "Informe";
    public string Kind => TextOccurrence.KindLabel(Match.Occurrence.Kind);
    public string Before => Match.OriginalText;
    public string After => Match.NewText;
    public bool Overflow => Match.OverflowRisk;
    public string? OverflowReason => Match.OverflowReason;
    [ObservableProperty] private bool _selected;
}

public enum TreeNodeKind { Report, Page, Visual }

/// <summary>Nodo del árbol informe › páginas › visuales con casilla de tres estados.</summary>
public sealed partial class TreeNode : ObservableObject
{
    private bool _suppress;
    public TreeNode? Parent { get; init; }
    public required TreeNodeKind Kind { get; init; }
    public required string Name { get; init; }
    public string Id { get; init; } = "";
    public string PageId { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Glyph { get; init; } = "";
    public bool IsHiddenPage { get; init; }
    public string VisualType { get; init; } = "";
    public VisualCategory Category { get; init; }
    public bool HasColors { get; init; }
    public bool HasImages { get; init; }
    public bool HasConditional { get; init; }
    public bool IsCustom { get; init; }
    public ObservableCollection<TreeNode> Children { get; } = [];
    public Action? Changed { get; set; }

    [ObservableProperty] private bool? _isChecked = true;
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private bool _isProtected;
    [ObservableProperty] private bool _isVisible = true;

    partial void OnIsCheckedChanged(bool? value)
    {
        if (_suppress) return;
        if (value.HasValue)
            foreach (var c in Children) c.SetCheckedFromParent(value.Value);
        Parent?.RecomputeFromChildren();
        RootChanged();
    }

    partial void OnIsProtectedChanged(bool value) => RootChanged();

    private void RootChanged()
    {
        var n = this;
        while (n.Parent != null) n = n.Parent;
        n.Changed?.Invoke();
    }

    private void SetCheckedFromParent(bool value)
    {
        _suppress = true;
        IsChecked = value;
        _suppress = false;
        foreach (var c in Children) c.SetCheckedFromParent(value);
    }

    public void RecomputeFromChildren()
    {
        if (Children.Count == 0) return;
        bool? state = Children.All(c => c.IsChecked == true) ? true : Children.All(c => c.IsChecked == false) ? false : null;
        _suppress = true;
        IsChecked = state;
        _suppress = false;
        Parent?.RecomputeFromChildren();
    }

    /// <summary>Al pulsar sobre un estado parcial, se marca todo (comportamiento habitual del explorador).</summary>
    public void Toggle() => IsChecked = IsChecked != true;

    public IEnumerable<TreeNode> Descendants()
    {
        foreach (var c in Children)
        {
            yield return c;
            foreach (var d in c.Descendants()) yield return d;
        }
    }
}

public sealed partial class OperationRow : ObservableObject
{
    public PlannedOperation Op { get; }
    private readonly Action _changed;
    public OperationRow(PlannedOperation op, Action changed) { Op = op; _changed = changed; _enabled = op.Enabled; }
    public string Kind => PlannedOperation.KindLabel(Op.Kind);
    public string Status => PlannedOperation.StatusLabel(Op.Status);
    public OperationStatus StatusValue => Op.Status;
    public string Page => Op.Location.PageName ?? (Op.Location.Scope == Core.Domain.ElementScope.Theme ? "Tema" : "Informe");
    public string Element => Op.Location.VisualLabel ?? "—";
    public string Property => Op.Property;
    public string Before => Op.Before;
    public string After => Op.After;
    public string Reason => Op.Reason;
    public bool IsColor => Op.Kind is OperationKind.Color or OperationKind.ThemeColor or OperationKind.ThemeFreeze;
    public bool CanToggle => Op.Status == OperationStatus.Apply;
    [ObservableProperty] private bool _enabled;
    partial void OnEnabledChanged(bool value) { Op.Enabled = value; _changed(); }
}

public sealed partial class ContrastRow : ObservableObject
{
    public ContrastIssue Issue { get; }
    public ContrastRow(ContrastIssue i) => Issue = i;
    public string Location => Issue.Location.PageName is { } p ? $"{p} › {Issue.Location.VisualLabel ?? "Página"}" : "Tema";
    public string Element => Issue.Element;
    public string Kind => Issue.KindLabel;
    public string? Fg => Issue.Foreground?.Hex;
    public string? Bg => Issue.Background?.Hex;
    public string Ratio => Issue.Ratio is { } r ? (Issue.Kind == ContrastKind.SeriesSimilarity ? $"ΔE {r:0.0}" : $"{r:0.00}:1") : "—";
    public string Required => Issue.Kind == ContrastKind.SeriesSimilarity ? $"ΔE ≥ {Issue.Required:0}" : $"{Issue.Required:0.#}:1";
    public ContrastResult Result => Issue.Result;
    public string ResultLabel => Issue.ResultLabel;
    public string Recommendation => Issue.Recommendation;
    public string? Suggested => Issue.Suggested?.Hex;
    public bool CanFix => Issue.Suggested != null && Issue.Result == ContrastResult.Fail && (Issue.FixOccurrenceKeys.Count > 0 || Issue.OriginalForeground != null);
    /// <summary>Por qué no se puede corregir automáticamente (se muestra en lugar de la casilla).</summary>
    public string FixHint => CanFix ? "Aplicar la propuesta"
        : Issue.Result == ContrastResult.Indeterminate ? "No se puede corregir automáticamente: el color efectivo depende del tema, de una expresión o de un fondo desconocido. Revíselo en Power BI Desktop."
        : "Sin propuesta automática: elija otro color de destino en el paso Colores.";
    [ObservableProperty] private bool _applyFix;
}

public sealed record PaletteSwatch(string Hex, string Label);

public sealed record MappingPreview(string Source, string Target, int Count);

public sealed record ProcessLogLine(DateTime Time, string Message, bool IsWarning);
