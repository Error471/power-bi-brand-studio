using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace BrandStudio.App.Controls;

/// <summary>
/// Icono de la interfaz. Recibe el mismo glifo que se usaba con Segoe Fluent Icons (propiedad <see cref="Text"/>) y, si
/// existe un equivalente de dooicons (<see cref="IconGeometries"/>), dibuja su trazo vectorial; si no, dibuja el glifo de
/// la fuente del sistema. Mantiene los nombres <c>Text</c>, <c>FontSize</c> y <c>Foreground</c> para que estilos y
/// disparadores existentes sigan funcionando.
/// </summary>
public sealed class Icon : FrameworkElement
{
    private static readonly Dictionary<char, Geometry> Cache = [];
    private static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(Icon),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontSizeProperty = TextElement.FontSizeProperty.AddOwner(typeof(Icon),
        new FrameworkPropertyMetadata(16.0, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty ForegroundProperty = TextElement.ForegroundProperty.AddOwner(typeof(Icon),
        new FrameworkPropertyMetadata(Brushes.Black, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty FontWeightProperty = TextElement.FontWeightProperty.AddOwner(typeof(Icon),
        new FrameworkPropertyMetadata(FontWeights.Normal, FrameworkPropertyMetadataOptions.Inherits | FrameworkPropertyMetadataOptions.AffectsRender));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public double FontSize { get => (double)GetValue(FontSizeProperty); set => SetValue(FontSizeProperty, value); }
    public Brush Foreground { get => (Brush)GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public FontWeight FontWeight { get => (FontWeight)GetValue(FontWeightProperty); set => SetValue(FontWeightProperty, value); }

    static Icon()
    {
        VerticalAlignmentProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(VerticalAlignment.Center));
        HorizontalAlignmentProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(HorizontalAlignment.Center));
        SnapsToDevicePixelsProperty.OverrideMetadata(typeof(Icon), new FrameworkPropertyMetadata(true));
    }

    /// <summary>Geometría de dooicons para el glifo, o null si no tiene equivalente.</summary>
    internal static Geometry? GeometryFor(string? glyph)
    {
        if (string.IsNullOrEmpty(glyph) || glyph.Length != 1) return null;
        var ch = glyph[0];
        lock (Cache)
        {
            if (Cache.TryGetValue(ch, out var g)) return g;
            if (!IconGeometries.ByGlyph.TryGetValue(ch, out var entry)) return null;
            g = Geometry.Parse(entry.Data);
            g.Freeze();
            return Cache[ch] = g;
        }
    }

    /// <summary>Lado del icono: los trazos de 24 px ocupan algo más que el glifo de la fuente al mismo tamaño.</summary>
    private double Side => Math.Round(FontSize * 1.2);

    private FormattedText Glyph() => new(Text ?? "", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
        new Typeface(IconFont, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), FontSize, Foreground, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override Size MeasureOverride(Size availableSize)
    {
        if (string.IsNullOrEmpty(Text)) return new Size(0, 0);
        if (GeometryFor(Text) != null) return new Size(Side, Side);
        var ft = Glyph();
        return new Size(ft.WidthIncludingTrailingWhitespace, ft.Height);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (string.IsNullOrEmpty(Text)) return;
        var geo = GeometryFor(Text);
        if (geo is null)
        {
            var ft = Glyph();
            dc.DrawText(ft, new Point((RenderSize.Width - ft.WidthIncludingTrailingWhitespace) / 2, (RenderSize.Height - ft.Height) / 2));
            return;
        }
        var side = Side;
        var scale = side / 24.0;
        // Trazo de 2 en la rejilla de 24 (algo más fino en tamaños pequeños; más grueso si se pide negrita)
        var thickness = (side <= 16 ? 2.1 : 1.85) * (FontWeight.ToOpenTypeWeight() >= 600 ? 1.2 : 1.0);
        var pen = new Pen(Foreground, thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        dc.PushTransform(new TranslateTransform(Math.Round((RenderSize.Width - side) / 2), Math.Round((RenderSize.Height - side) / 2)));
        dc.PushTransform(new ScaleTransform(scale, scale));
        dc.DrawGeometry(null, pen, geo);
        dc.Pop();
        dc.Pop();
    }
}
