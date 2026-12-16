using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace BrandStudio.App.Controls;

/// <summary>Propiedades adjuntas del sistema de diseño (icono, texto de ayuda, radio de esquinas).</summary>
public static class Ui
{
    public static readonly DependencyProperty IconProperty =
        DependencyProperty.RegisterAttached("Icon", typeof(string), typeof(Ui), new FrameworkPropertyMetadata(null));
    public static string? GetIcon(DependencyObject o) => (string?)o.GetValue(IconProperty);
    public static void SetIcon(DependencyObject o, string? v) => o.SetValue(IconProperty, v);

    public static readonly DependencyProperty PlaceholderProperty =
        DependencyProperty.RegisterAttached("Placeholder", typeof(string), typeof(Ui), new PropertyMetadata(null));
    public static string? GetPlaceholder(DependencyObject o) => (string?)o.GetValue(PlaceholderProperty);
    public static void SetPlaceholder(DependencyObject o, string? v) => o.SetValue(PlaceholderProperty, v);

    public static readonly DependencyProperty CornerRadiusProperty =
        DependencyProperty.RegisterAttached("CornerRadius", typeof(CornerRadius), typeof(Ui), new PropertyMetadata(new CornerRadius(8)));
    public static CornerRadius GetCornerRadius(DependencyObject o) => (CornerRadius)o.GetValue(CornerRadiusProperty);
    public static void SetCornerRadius(DependencyObject o, CornerRadius v) => o.SetValue(CornerRadiusProperty, v);

    public static readonly DependencyProperty BadgeProperty =
        DependencyProperty.RegisterAttached("Badge", typeof(string), typeof(Ui), new PropertyMetadata(null));
    public static string? GetBadge(DependencyObject o) => (string?)o.GetValue(BadgeProperty);
    public static void SetBadge(DependencyObject o, string? v) => o.SetValue(BadgeProperty, v);

    /// <summary>
    /// Modo compacto heredable (menú lateral contraído): los elementos de navegación muestran solo su icono.
    /// </summary>
    public static readonly DependencyProperty CompactProperty =
        DependencyProperty.RegisterAttached("Compact", typeof(bool), typeof(Ui), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.Inherits));
    public static bool GetCompact(DependencyObject o) => (bool)o.GetValue(CompactProperty);
    public static void SetCompact(DependencyObject o, bool v) => o.SetValue(CompactProperty, v);

    /// <summary>Destello al pasar el ratón (botones principales).</summary>
    public static readonly DependencyProperty SheenProperty =
        DependencyProperty.RegisterAttached("Sheen", typeof(bool), typeof(Ui), new PropertyMetadata(false));
    public static bool GetSheen(DependencyObject o) => (bool)o.GetValue(SheenProperty);
    public static void SetSheen(DependencyObject o, bool v) => o.SetValue(SheenProperty, v);

    public static readonly DependencyProperty SwatchProperty =
        DependencyProperty.RegisterAttached("Swatch", typeof(Brush), typeof(Ui), new PropertyMetadata(null));
    public static Brush? GetSwatch(DependencyObject o) => (Brush?)o.GetValue(SwatchProperty);
    public static void SetSwatch(DependencyObject o, Brush? v) => o.SetValue(SwatchProperty, v);
}

/// <summary>Glifos de Segoe Fluent Icons / Segoe MDL2 Assets (fuentes vectoriales del sistema).</summary>
public static class Icons
{
    public const string Home = "";
    public const string Add = "";
    public const string Document = "";
    public const string People = "";
    public const string Palette = "";
    public const string History = "";
    public const string Settings = "";
    public const string Diagnostic = "";
    public const string Info = "";
}

/// <summary>Convertidores de rutas para mostrar nombre de archivo y carpeta.</summary>
public sealed class PathParts : System.Windows.Data.IValueConverter
{
    public static readonly PathParts FileName = new() { _folder = false };
    public static readonly PathParts Folder = new() { _folder = true };
    private bool _folder;
    public object Convert(object? value, Type t, object? p, System.Globalization.CultureInfo c)
    {
        var s = value as string ?? "";
        try { return _folder ? Path.GetDirectoryName(s) ?? "" : Path.GetFileName(s); } catch (ArgumentException) { return s; }
    }
    public object ConvertBack(object? value, Type t, object? p, System.Globalization.CultureInfo c) => System.Windows.Data.Binding.DoNothing;
}

/// <summary>Iniciales de un nombre (máximo dos letras) para avatares.</summary>
public sealed class Initials : System.Windows.Data.IValueConverter
{
    public static readonly Initials Instance = new();
    public object Convert(object? value, Type t, object? p, System.Globalization.CultureInfo c)
    {
        var words = (value as string ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length switch
        {
            0 => "?",
            1 => OneWord(words[0]),
            _ => string.Concat(words[0][0], words[1][0]).ToUpperInvariant(),
        };
    }
    public object ConvertBack(object? value, Type t, object? p, System.Globalization.CultureInfo c) => System.Windows.Data.Binding.DoNothing;

    /// <summary>«ClienteB» → «CB»; «Acme» → «AC».</summary>
    private static string OneWord(string w)
    {
        var second = w.Skip(1).FirstOrDefault(ch => char.IsUpper(ch) || char.IsDigit(ch));
        return (second != default ? string.Concat(w[0], second) : w[..Math.Min(2, w.Length)]).ToUpperInvariant();
    }
}

/// <summary>Icono según el estado de un trabajo.</summary>
public sealed class StatusGlyph : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type t, object? p, System.Globalization.CultureInfo c) => value switch
    {
        BrandStudio.Core.Processing.JobStatus.Validated => "",
        BrandStudio.Core.Processing.JobStatus.CompletedWithWarnings or BrandStudio.Core.Processing.JobStatus.PendingManualValidation => "",
        BrandStudio.Core.Processing.JobStatus.Failed => "",
        BrandStudio.Core.Processing.JobStatus.Cancelled => "",
        _ => "",
    };
    public object ConvertBack(object? value, Type t, object? p, System.Globalization.CultureInfo c) => System.Windows.Data.Binding.DoNothing;
}
