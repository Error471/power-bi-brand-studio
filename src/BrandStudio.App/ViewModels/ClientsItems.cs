using System.Windows.Media;
using System.Windows.Media.Imaging;
using BrandStudio.App.Converters;
using BrandStudio.Core.ColorEngine;
using BrandStudio.Core.ImageEngine;
using BrandStudio.Core.PowerBI;
using BrandStudio.Core.Processing;
using BrandStudio.Core.Profiles;
using BrandStudio.Core.TextEngine;
using CommunityToolkit.Mvvm.ComponentModel;

namespace BrandStudio.App.ViewModels;

/// <summary>Color editable de una lista (series, acentos, protegidos, colores de tema...).</summary>
public sealed partial class ColorItem : ObservableObject
{
    [ObservableProperty] private string _hex;
    [ObservableProperty] private string? _label;
    [ObservableProperty] private double _share;

    public ColorItem(string hex, string? label = null, double share = 0)
    {
        _hex = hex;
        _label = label;
        _share = share;
    }

    public event Action? Changed;
    partial void OnHexChanged(string value) => Changed?.Invoke();

    public string ShareLabel => Share > 0 ? $"{Share:P0}" : "";
    public ColorValue? Value => ColorValue.TryParse(Hex, out var c) ? c : null;
}

/// <summary>Elemento de la lista de clientes.</summary>
public sealed class ProfileListItem
{
    public ProfileListItem(BrandProfile p)
    {
        Profile = p;
        Swatches = p.Palette.BrandColors().Take(6).Select(c => HexToBrush.Get(c.Hex)).ToList();
        Thumbnail = ClientsImaging.Thumbnail(p.PrimaryLogo?.Data, 96);
        Initials = string.Concat(p.DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => char.ToUpperInvariant(w[0])));
        if (Initials.Length == 0) Initials = "?";
    }

    public BrandProfile Profile { get; }
    public string Id => Profile.Id;
    public string DisplayName => string.IsNullOrWhiteSpace(Profile.DisplayName) ? "(sin nombre)" : Profile.DisplayName;
    public string Detail
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(Profile.CommercialName) && Profile.CommercialName != Profile.ClientName && !string.IsNullOrWhiteSpace(Profile.ClientName)) parts.Add(Profile.ClientName);
            parts.Add($"Modificado {Profile.ModifiedAt.LocalDateTime:dd/MM/yyyy}");
            return string.Join(" · ", parts);
        }
    }
    public IReadOnlyList<Brush> Swatches { get; }
    public BitmapSource? Thumbnail { get; }
    public bool HasThumbnail => Thumbnail != null;
    public string Initials { get; }
    public Brush PrimaryBrush => HexToBrush.Get(Profile.Palette.Primary.Hex);
    public override string ToString() => DisplayName;
    public bool Matches(string? q)
    {
        if (string.IsNullOrWhiteSpace(q)) return true;
        return Profile.ClientName.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || Profile.CommercialName.Contains(q, StringComparison.CurrentCultureIgnoreCase)
            || Profile.Notes.Contains(q, StringComparison.CurrentCultureIgnoreCase);
    }
}

public sealed partial class LogoItem : ObservableObject
{
    public LogoItem(ProfileLogo logo)
    {
        Logo = logo;
        _name = logo.Name;
        _usage = logo.Usage;
        Thumbnail = ClientsImaging.Thumbnail(logo.Data, 240);
        try
        {
            if (logo.Data != null)
            {
                var m = ImageInspector.Inspect(logo.Data);
                Info = $"{m.FormatName} · {m.Width} × {m.Height} px · {FormatSize(m.SizeBytes)}{(m.HasTransparency ? " · transparente" : "")}";
            }
            else Info = "Archivo no disponible";
        }
        catch (Exception ex) when (ex is BrandStudio.Core.Common.BrandStudioException or IOException) { Info = "Imagen no válida"; }
    }

    public ProfileLogo Logo { get; }
    [ObservableProperty] private string _name;
    [ObservableProperty] private string _usage;
    [ObservableProperty] private bool _isPrimary;
    public BitmapSource? Thumbnail { get; }
    public bool HasThumbnail => Thumbnail != null;
    public bool IsSvg => Logo.FileName.EndsWith(".svg", StringComparison.OrdinalIgnoreCase);
    public string Info { get; }
    public string FileName => Logo.FileName;
    public override string ToString() => Name;

    private static string FormatSize(long b) => b < 1024 * 1024 ? $"{b / 1024.0:0.#} KB" : $"{b / 1048576.0:0.#} MB";
}

public sealed partial class MappingItem : ObservableObject
{
    [ObservableProperty] private string _source = "#000000";
    [ObservableProperty] private string _target = "#000000";
    [ObservableProperty] private bool _enabled = true;
    [ObservableProperty] private string? _note;

    public ColorMapping ToModel() => new() { Source = Source, Target = Target, Enabled = Enabled, Note = string.IsNullOrWhiteSpace(Note) ? null : Note };
    public static MappingItem From(ColorMapping m) => new() { Source = m.Source, Target = m.Target, Enabled = m.Enabled, Note = m.Note };
}

public sealed partial class TextRuleItem : ObservableObject
{
    [ObservableProperty] private string _find = "";
    [ObservableProperty] private string _replace = "";
    [ObservableProperty] private bool _matchCase;
    [ObservableProperty] private bool _wholeWord;
    [ObservableProperty] private bool _exactMatch;
    [ObservableProperty] private bool _enabled = true;

    public TextRule ToModel() => new() { Find = Find, Replace = Replace, MatchCase = MatchCase, WholeWord = WholeWord, ExactMatch = ExactMatch, Enabled = Enabled };
    public static TextRuleItem From(TextRule r) => new() { Find = r.Find, Replace = r.Replace, MatchCase = r.MatchCase, WholeWord = r.WholeWord, ExactMatch = r.ExactMatch, Enabled = r.Enabled };
}

/// <summary>Opción seleccionable de una enumeración (categorías y partes de formato excluidas).</summary>
public sealed partial class FlagItem<T>(T value, string label) : ObservableObject where T : struct, Enum
{
    public T Value { get; } = value;
    public string Label { get; } = label;
    [ObservableProperty] private bool _isChecked;
}

public sealed class LogoRuleItem(LogoRule rule, string description)
{
    public LogoRule Rule { get; } = rule;
    public string Description { get; } = description;
    public string Placement => Rule.Placement.Fit switch
    {
        LogoFitMode.FitWidth => "Ajustar al ancho",
        LogoFitMode.FitHeight => "Ajustar al alto",
        LogoFitMode.KeepOriginalSize => "Mantener tamaño original",
        _ => "Ajuste proporcional centrado",
    } + (Rule.Placement.MarginPercent > 0 ? $" · margen {Rule.Placement.MarginPercent:0} %" : "");
}

public static class ClientsLabels
{
    public static string Category(VisualCategory c) => c switch
    {
        VisualCategory.BarChart => "Gráficos de barras",
        VisualCategory.ColumnChart => "Gráficos de columnas",
        VisualCategory.PieChart => "Gráficos circulares",
        VisualCategory.LineChart => "Gráficos de líneas",
        VisualCategory.AreaChart => "Gráficos de áreas",
        VisualCategory.ComboChart => "Gráficos combinados",
        VisualCategory.Table => "Tablas",
        VisualCategory.Matrix => "Matrices",
        VisualCategory.Card => "Tarjetas",
        VisualCategory.Kpi => "KPI",
        VisualCategory.Gauge => "Medidores",
        VisualCategory.Slicer => "Segmentadores",
        VisualCategory.Button => "Botones",
        VisualCategory.Shape => "Formas",
        VisualCategory.TextBox => "Cuadros de texto",
        VisualCategory.Image => "Imágenes",
        VisualCategory.Map => "Mapas",
        VisualCategory.Scatter => "Dispersión",
        VisualCategory.Funnel => "Embudo",
        VisualCategory.Treemap => "Rectángulos",
        VisualCategory.Waterfall => "Cascada",
        VisualCategory.Ribbon => "Cinta",
        VisualCategory.Group => "Grupos",
        VisualCategory.CustomVisual => "Visuales personalizados",
        _ => "Otros",
    };

    public static string Part(FormatPart p) => p switch
    {
        FormatPart.DataColors => "Colores de datos",
        FormatPart.Titles => "Títulos",
        FormatPart.Subtitles => "Subtítulos",
        FormatPart.DataLabels => "Etiquetas de datos",
        FormatPart.Axes => "Ejes",
        FormatPart.Legends => "Leyendas",
        FormatPart.Borders => "Bordes",
        FormatPart.Shadows => "Sombras",
        FormatPart.VisualBackground => "Fondos de visuales",
        FormatPart.PageBackground => "Fondos de página",
        FormatPart.CanvasBackground => "Fondo del lienzo",
        FormatPart.Headers => "Encabezados",
        FormatPart.Icons => "Iconos",
        FormatPart.Text => "Textos",
        FormatPart.Dividers => "Líneas divisorias",
        FormatPart.FilterPane => "Panel de filtros",
        _ => "Otras propiedades",
    };

    public static string Validation(ValidationLevel v) => v switch
    {
        ValidationLevel.Structural => "Estructural (sin abrir Power BI Desktop)",
        ValidationLevel.OpenInDesktop => "Abrir en Power BI Desktop",
        _ => "Abrir y guardar en Power BI Desktop (recomendado)",
    };
}

public sealed record ValidationOption(ValidationLevel Value, string Label)
{
    public override string ToString() => Label;
}

public static class ClientsImaging
{
    /// <summary>Miniatura decodificada (los SVG se validan y se dibujan localmente; null si no es representable).</summary>
    public static BitmapSource? Thumbnail(byte[]? data, int width)
    {
        if (data is null || data.Length == 0) return null;
        return BrandStudio.App.Services.Previews.Thumbnail(data, width);
    }
}
