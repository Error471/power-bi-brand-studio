using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using BrandStudio.Core.ColorEngine;

namespace BrandStudio.App.Controls;

/// <summary>Color del informe con su función (principal, secundario…) y su uso, mostrado en el selector.</summary>
public sealed record ReportColorInfo(string Hex, string Role, string Detail, string? Tooltip = null);

/// <summary>
/// Selector visual de color: área saturación/brillo, barra de tono, entrada HEX/RGB, variantes y colores sugeridos.
/// </summary>
public sealed class ColorPickerDialog : Window
{
    private static readonly List<string> Recent = [];
    private readonly ColorValue _original;
    private double _h, _s, _v;
    private readonly Image _svImage = new() { Width = 260, Height = 190, Stretch = Stretch.Fill };
    private readonly WriteableBitmap _svBitmap = new(130, 95, 96, 96, PixelFormats.Bgra32, null);
    private readonly Ellipse _svCursor = new() { Width = 14, Height = 14, Stroke = Brushes.White, StrokeThickness = 2, IsHitTestVisible = false };
    private readonly Canvas _svCanvas = new() { Width = 260, Height = 190, ClipToBounds = true, Cursor = Cursors.Cross };
    private readonly Rectangle _hueCursor = new() { Width = 22, Height = 4, Stroke = Brushes.White, StrokeThickness = 1.5, Fill = Brushes.Transparent, RadiusX = 2, RadiusY = 2, IsHitTestVisible = false };
    private readonly Canvas _hueCanvas = new() { Width = 18, Height = 190, Cursor = Cursors.Hand };
    private readonly TextBox _hex = new() { Width = 104 };
    private readonly TextBox _r = NumberBox(), _g = NumberBox(), _b = NumberBox();

    private static TextBox NumberBox() => new() { Width = 62, Padding = new Thickness(4, 7, 4, 7), TextAlignment = TextAlignment.Center, MaxLength = 3 };
    private readonly Border _newPreview = new() { Width = 44, Height = 26, CornerRadius = new CornerRadius(0, 7, 7, 0) };
    private readonly WrapPanel _variants = new() { Margin = new Thickness(0, 6, 0, 0) };
    private bool _updating;

    public ColorValue Result { get; private set; }

    private ColorPickerDialog(ColorValue initial, IEnumerable<string>? suggestions, IEnumerable<ReportColorInfo>? reportColors)
    {
        _original = initial;
        Result = initial;
        Title = "Seleccionar color";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = (FontFamily)Application.Current.Resources["F.Text"];
        (_h, _s, _v) = ToHsv(initial);

        _svImage.Source = _svBitmap;
        _svCanvas.Children.Add(_svImage);
        _svCanvas.Children.Add(_svCursor);
        var svHost = new Border { CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = _svCanvas, BorderBrush = Res<Brush>("B.Border"), BorderThickness = new Thickness(1) };
        // e.Handled: el clic no debe llegar a la ventana, que lo interpretaría como inicio de arrastre (DragMove le quitaría
        // la captura del ratón al selector y el color saltaría a una posición errónea)
        _svCanvas.MouseLeftButtonDown += (_, e) => { _svCanvas.CaptureMouse(); PickSv(e.GetPosition(_svCanvas)); e.Handled = true; };
        _svCanvas.MouseMove += (_, e) => { if (_svCanvas.IsMouseCaptured) PickSv(e.GetPosition(_svCanvas)); };
        _svCanvas.MouseLeftButtonUp += (_, e) => { _svCanvas.ReleaseMouseCapture(); e.Handled = true; };

        var hueGrad = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        for (var i = 0; i <= 6; i++) hueGrad.GradientStops.Add(new GradientStop(HsvToColor(i * 60 % 360, 1, 1), i / 6.0));
        _hueCanvas.Children.Add(new Border { Width = 18, Height = 190, CornerRadius = new CornerRadius(6), Background = hueGrad });
        _hueCanvas.Children.Add(_hueCursor);
        Canvas.SetLeft(_hueCursor, -2);
        _hueCanvas.MouseLeftButtonDown += (_, e) => { _hueCanvas.CaptureMouse(); PickHue(e.GetPosition(_hueCanvas).Y); e.Handled = true; };
        _hueCanvas.MouseMove += (_, e) => { if (_hueCanvas.IsMouseCaptured) PickHue(e.GetPosition(_hueCanvas).Y); };
        _hueCanvas.MouseLeftButtonUp += (_, e) => { _hueCanvas.ReleaseMouseCapture(); e.Handled = true; };

        var pickers = new StackPanel { Orientation = Orientation.Horizontal };
        pickers.Children.Add(svHost);
        pickers.Children.Add(new Border { Margin = new Thickness(12, 0, 0, 0), Child = _hueCanvas });

        // Entrada numérica
        _hex.TextChanged += (_, _) => { if (!_updating && ColorValue.TryParse(_hex.Text.Trim(), out var c)) SetColor(c, fromText: true); };
        foreach (var tb in new[] { _r, _g, _b })
            tb.TextChanged += (_, _) =>
            {
                if (_updating) return;
                if (byte.TryParse(_r.Text, out var r) && byte.TryParse(_g.Text, out var g) && byte.TryParse(_b.Text, out var b)) SetColor(new ColorValue(r, g, b), fromText: true);
            };
        System.Windows.Automation.AutomationProperties.SetName(_hex, "Código HEX");
        System.Windows.Automation.AutomationProperties.SetName(_r, "Rojo");
        System.Windows.Automation.AutomationProperties.SetName(_g, "Verde");
        System.Windows.Automation.AutomationProperties.SetName(_b, "Azul");

        var inputs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
        inputs.Children.Add(Labeled("HEX", _hex));
        inputs.Children.Add(Labeled("R", _r, 10));
        inputs.Children.Add(Labeled("G", _g, 6));
        inputs.Children.Add(Labeled("B", _b, 6));

        // Vista previa actual/nuevo en la cabecera (no cabe junto a los campos HEX/RGB)
        var preview = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        preview.Children.Add(new Border { Width = 44, Height = 26, CornerRadius = new CornerRadius(7, 0, 0, 7), Background = Brush(initial), ToolTip = "Color actual" });
        _newPreview.ToolTip = "Color nuevo";
        preview.Children.Add(_newPreview);

        var root = new StackPanel { Width = 330 };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        DockPanel.SetDock(preview, Dock.Right);
        header.Children.Add(preview);
        header.Children.Add(new TextBlock { Text = "Seleccionar color", Style = Res<Style>("T.Subtitle"), VerticalAlignment = VerticalAlignment.Center });
        root.Children.Add(header);
        root.Children.Add(pickers);
        root.Children.Add(inputs);
        root.Children.Add(new TextBlock { Text = "Variantes", Style = Res<Style>("T.Caption"), Margin = new Thickness(0, 14, 0, 0) });
        root.Children.Add(_variants);
        var main = (reportColors ?? []).Where(r => ColorValue.TryParse(r.Hex, out _)).Take(8).ToList();
        if (main.Count > 0)
        {
            root.Children.Add(new TextBlock { Text = "Colores principales del informe", Style = Res<Style>("T.Caption"), Margin = new Thickness(0, 12, 0, 0) });
            var list = new UniformGrid { Columns = 2, Margin = new Thickness(0, 6, 0, 0) };
            foreach (var r in main) list.Children.Add(ReportColorButton(r));
            root.Children.Add(list);
        }
        var sugg = (suggestions ?? []).Concat(Recent).Distinct(StringComparer.OrdinalIgnoreCase).Take(16).ToList();
        if (sugg.Count > 0)
        {
            root.Children.Add(new TextBlock { Text = "Sugeridos y recientes", Style = Res<Style>("T.Caption"), Margin = new Thickness(0, 10, 0, 0) });
            var wp = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            foreach (var s in sugg) if (ColorValue.TryParse(s, out var c)) wp.Children.Add(SwatchButton(c));
            root.Children.Add(wp);
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
        var cancel = new Button { Content = "Cancelar", IsCancel = true, MinWidth = 90 };
        var ok = new Button { Content = "Aplicar", IsDefault = true, MinWidth = 90, Margin = new Thickness(8, 0, 0, 0), Style = Res<Style>("Btn.Primary") };
        ok.Click += (_, _) =>
        {
            Recent.Remove(Result.Hex);
            Recent.Insert(0, Result.Hex);
            if (Recent.Count > 8) Recent.RemoveAt(8);
            DialogResult = true;
        };
        buttons.Children.Add(cancel);
        buttons.Children.Add(ok);
        root.Children.Add(buttons);

        Content = new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(14), Padding = new Thickness(22), Margin = new Thickness(24),
            BorderBrush = Res<Brush>("B.Border"), BorderThickness = new Thickness(1), Effect = Res<System.Windows.Media.Effects.Effect>("E.Raised"), Child = root,
        };
        // Arrastrar la ventana solo desde zonas libres (nunca desde el área de color ni la barra de tono)
        MouseLeftButtonDown += (_, e) =>
        {
            if (e.Handled || e.OriginalSource is not (Border or StackPanel or TextBlock or DockPanel)) return;
            if (e.OriginalSource is DependencyObject d && (IsWithin(d, _svCanvas) || IsWithin(d, _hueCanvas))) return;
            try { DragMove(); } catch (InvalidOperationException) { }
        };
        Loaded += (_, _) => { RenderSv(); Sync(fromText: false); _hex.Focus(); _hex.SelectAll(); };
    }

    private static T Res<T>(string key) => (T)Application.Current.Resources[key];

    private static bool IsWithin(DependencyObject d, DependencyObject ancestor)
    {
        for (var cur = d; cur != null; cur = cur is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(cur) : LogicalTreeHelper.GetParent(cur))
            if (ReferenceEquals(cur, ancestor)) return true;
        return false;
    }

    private static FrameworkElement Labeled(string label, FrameworkElement input, double left = 0)
    {
        var sp = new StackPanel { Margin = new Thickness(left, 0, 0, 0) };
        sp.Children.Add(new TextBlock { Text = label, Style = Res<Style>("T.Caption"), Margin = new Thickness(2, 0, 0, 4) });
        sp.Children.Add(input);
        return sp;
    }

    private Button ReportColorButton(ReportColorInfo info)
    {
        var c = ColorValue.Parse(info.Hex);
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(new Border { Width = 22, Height = 22, CornerRadius = new CornerRadius(6), Background = Brush(c), BorderBrush = new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center });
        var txt = new StackPanel { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        txt.Children.Add(new TextBlock { Text = info.Role, FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = Res<Brush>("B.Text") });
        txt.Children.Add(new TextBlock { Text = info.Detail, FontSize = 10.5, Foreground = Res<Brush>("B.TextSecondary"), TextTrimming = TextTrimming.CharacterEllipsis });
        sp.Children.Add(txt);
        var b = new Button
        {
            Content = sp, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(6, 4, 6, 4), MinHeight = 0, HorizontalContentAlignment = HorizontalAlignment.Left,
            ToolTip = info.Tooltip ?? $"{info.Role} · {info.Detail}", Cursor = Cursors.Hand,
        };
        b.SetResourceReference(StyleProperty, "Btn.Subtle");
        System.Windows.Automation.AutomationProperties.SetName(b, $"{info.Role} {info.Detail}");
        b.Click += (_, _) => SetColor(c, fromText: false);
        return b;
    }

    private Button SwatchButton(ColorValue c)
    {
        var b = new Button
        {
            Width = 26, Height = 26, Margin = new Thickness(0, 0, 6, 6), Padding = new Thickness(0), MinHeight = 0, ToolTip = c.Hex, Background = Brush(c),
            BorderBrush = new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), Cursor = Cursors.Hand,
        };
        b.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(
            "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Button'><Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='6'/></ControlTemplate>");
        System.Windows.Automation.AutomationProperties.SetName(b, "Color " + c.Hex);
        b.Click += (_, _) => SetColor(c, fromText: false);
        return b;
    }

    private void PickSv(Point p)
    {
        _s = Math.Clamp(p.X / _svCanvas.Width, 0, 1);
        _v = 1 - Math.Clamp(p.Y / _svCanvas.Height, 0, 1);
        Result = FromHsv(_h, _s, _v);
        Sync(false);
    }

    private void PickHue(double y)
    {
        _h = Math.Clamp(y / _hueCanvas.Height, 0, 0.9999) * 360;
        Result = FromHsv(_h, _s, _v);
        RenderSv();
        Sync(false);
    }

    private void SetColor(ColorValue c, bool fromText)
    {
        Result = c;
        (_h, _s, _v) = ToHsv(c);
        RenderSv();
        Sync(fromText);
    }

    private void Sync(bool fromText)
    {
        _updating = true;
        if (!fromText)
        {
            _hex.Text = Result.Hex;
            _r.Text = Result.R.ToString();
            _g.Text = Result.G.ToString();
            _b.Text = Result.B.ToString();
        }
        _newPreview.Background = Brush(Result);
        Canvas.SetLeft(_svCursor, _s * _svCanvas.Width - 7);
        Canvas.SetTop(_svCursor, (1 - _v) * _svCanvas.Height - 7);
        _svCursor.Stroke = _v > 0.6 && _s < 0.4 ? Brushes.Black : Brushes.White;
        Canvas.SetTop(_hueCursor, _h / 360 * _hueCanvas.Height - 2);
        _variants.Children.Clear();
        foreach (var v in PaletteTools.Variants(Result, 3, 3)) _variants.Children.Add(SwatchButton(v));
        _updating = false;
    }

    private void RenderSv()
    {
        int w = _svBitmap.PixelWidth, h = _svBitmap.PixelHeight;
        var px = new byte[w * h * 4];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var c = HsvToColor(_h, x / (double)(w - 1), 1 - y / (double)(h - 1));
                var i = (y * w + x) * 4;
                px[i] = c.B; px[i + 1] = c.G; px[i + 2] = c.R; px[i + 3] = 255;
            }
        _svBitmap.WritePixels(new Int32Rect(0, 0, w, h), px, w * 4, 0);
    }

    private static SolidColorBrush Brush(ColorValue c) => new(Color.FromArgb(255, c.R, c.G, c.B));

    private static ColorValue FromHsv(double h, double s, double v)
    {
        var c = HsvToColor(h, s, v);
        return new ColorValue(c.R, c.G, c.B);
    }

    private static Color HsvToColor(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs(h / 60 % 2 - 1));
        var m = v - c;
        var (r, g, b) = (h % 360) switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x),
        };
        return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
    }

    private static (double h, double s, double v) ToHsv(ColorValue c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var d = max - min;
        double h = 0;
        if (d > 0)
        {
            if (max == r) h = 60 * ((g - b) / d % 6);
            else if (max == g) h = 60 * ((b - r) / d + 2);
            else h = 60 * ((r - g) / d + 4);
        }
        if (h < 0) h += 360;
        return (h, max == 0 ? 0 : d / max, max);
    }

    /// <summary>Muestra el selector. Devuelve el HEX elegido o null si se cancela.</summary>
    public static string? Pick(string? initialHex, IEnumerable<string>? suggestions = null, IEnumerable<ReportColorInfo>? reportColors = null)
    {
        var init = initialHex != null && ColorValue.TryParse(initialHex, out var c) ? c : new ColorValue(0xEA, 0xB3, 0x08);
        var owner = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? Application.Current.MainWindow;
        var d = new ColorPickerDialog(init, suggestions, reportColors);
        if (owner is { IsLoaded: true }) d.Owner = owner; else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return d.ShowDialog() == true ? d.Result.Hex : null;
    }
}

/// <summary>Botón con muestra de color que abre el selector y expone el color HEX elegido (enlazable en dos sentidos).</summary>
public sealed class ColorSwatchButton : Button
{
    public static readonly DependencyProperty ColorProperty = DependencyProperty.Register(nameof(Color), typeof(string), typeof(ColorSwatchButton),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((ColorSwatchButton)d).UpdateVisual()));
    public static readonly DependencyProperty ShowHexProperty = DependencyProperty.Register(nameof(ShowHex), typeof(bool), typeof(ColorSwatchButton),
        new PropertyMetadata(true, (d, _) => ((ColorSwatchButton)d).UpdateVisual()));
    public static readonly DependencyProperty SuggestionsProperty = DependencyProperty.Register(nameof(Suggestions), typeof(IEnumerable<string>), typeof(ColorSwatchButton));
    public static readonly DependencyProperty ReportColorsProperty = DependencyProperty.Register(nameof(ReportColors), typeof(IEnumerable<ReportColorInfo>), typeof(ColorSwatchButton));

    public string? Color { get => (string?)GetValue(ColorProperty); set => SetValue(ColorProperty, value); }
    public bool ShowHex { get => (bool)GetValue(ShowHexProperty); set => SetValue(ShowHexProperty, value); }
    public IEnumerable<string>? Suggestions { get => (IEnumerable<string>?)GetValue(SuggestionsProperty); set => SetValue(SuggestionsProperty, value); }
    /// <summary>Colores principales del informe (función y uso) que el selector muestra como accesos directos.</summary>
    public IEnumerable<ReportColorInfo>? ReportColors { get => (IEnumerable<ReportColorInfo>?)GetValue(ReportColorsProperty); set => SetValue(ReportColorsProperty, value); }

    private readonly Border _swatch = new() { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), BorderBrush = new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 0, 0, 0)), BorderThickness = new Thickness(1) };
    private readonly TextBlock _text = new() { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5 };

    public ColorSwatchButton()
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(_swatch);
        sp.Children.Add(_text);
        Content = sp;
        Padding = new Thickness(8, 4, 10, 4);
        MinHeight = 30;
        HorizontalContentAlignment = HorizontalAlignment.Left;
        ToolTip = "Elegir color";
        SetResourceReference(StyleProperty, typeof(Button));
        UpdateVisual();
    }

    private void UpdateVisual()
    {
        var ok = Color != null && ColorValue.TryParse(Color, out var c);
        _swatch.Background = ok && ColorValue.TryParse(Color!, out var cv) ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(cv.A, cv.R, cv.G, cv.B)) : Brushes.Transparent;
        _text.Text = ok ? ColorValue.Parse(Color!).Hex : "Elegir…";
        _text.SetResourceReference(TextBlock.ForegroundProperty, ok ? "B.Text" : "B.TextTertiary");
        _text.FontFamily = ok ? new FontFamily("Cascadia Mono, Consolas") : new FontFamily("Segoe UI Variable Text, Segoe UI");
        _swatch.BorderBrush = ok ? new SolidColorBrush(System.Windows.Media.Color.FromArgb(40, 0, 0, 0)) : new SolidColorBrush(System.Windows.Media.Color.FromRgb(0xCB, 0xD5, 0xE1));
        _swatch.BorderThickness = new Thickness(1);
        _text.Visibility = ShowHex ? Visibility.Visible : Visibility.Collapsed;
        System.Windows.Automation.AutomationProperties.SetName(this, ok ? "Color " + _text.Text : "Elegir color");
        Padding = ShowHex ? new Thickness(8, 4, 10, 4) : new Thickness(5);
    }

    protected override void OnClick()
    {
        base.OnClick();
        var picked = ColorPickerDialog.Pick(Color, Suggestions, ReportColors);
        if (picked != null) Color = picked;
    }
}
