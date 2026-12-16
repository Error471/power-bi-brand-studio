using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace BrandStudio.App.Controls;

/// <summary>
/// Microinteracciones discretas, inspiradas en componentes de React Bits y adaptadas a WPF:
/// <list type="bullet">
/// <item><see cref="CountToProperty"/>: contador que sube hasta el valor («Count Up»), 900 ms con salida suave.</item>
/// <item><see cref="EnterProperty"/>: al cambiar el contenido de un ContentControl, entra con un fundido y un
/// desplazamiento de 8 px («Fade Content» / «Animated Content»), 220 ms.</item>
/// </list>
/// Si Windows tiene desactivadas las animaciones (Accesibilidad › Efectos visuales), se muestran sin movimiento.
/// </summary>
public static class Motion
{
    private static bool Enabled => SystemParameters.ClientAreaAnimation;

    // ----- Contador -----
    public static readonly DependencyProperty CountToProperty = DependencyProperty.RegisterAttached("CountTo", typeof(double), typeof(Motion),
        new PropertyMetadata(double.NaN, OnCountToChanged));
    public static double GetCountTo(DependencyObject o) => (double)o.GetValue(CountToProperty);
    public static void SetCountTo(DependencyObject o, double v) => o.SetValue(CountToProperty, v);

    private static readonly DependencyProperty CountValueProperty = DependencyProperty.RegisterAttached("CountValue", typeof(double), typeof(Motion),
        new PropertyMetadata(0.0, (d, e) => { if (d is TextBlock tb) tb.Text = ((double)e.NewValue).ToString("N0", CultureInfo.CurrentCulture); }));

    private static void OnCountToChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb || e.NewValue is not double target || double.IsNaN(target)) return;
        // Ancho reservado para el valor final: el número no desplaza lo que tiene al lado mientras cuenta
        Typography.SetNumeralAlignment(tb, FontNumeralAlignment.Tabular);
        if (!Enabled) { tb.BeginAnimation(CountValueProperty, null); tb.Text = target.ToString("N0", CultureInfo.CurrentCulture); return; }
        var from = e.OldValue is double old && !double.IsNaN(old) ? old : 0;
        tb.Text = from.ToString("N0", CultureInfo.CurrentCulture); // también cuando el valor final coincide con el inicial
        tb.BeginAnimation(CountValueProperty, new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(900))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        });
    }

    // ----- Entrada escalonada («Animated Content» con hijos escalonados) -----
    /// <summary>
    /// Los hijos del panel entran uno tras otro cada vez que se muestra: fundido, 12 px de subida y escala 0,985 → 1
    /// («materializarse»), 380 ms con salida suave y 55 ms de desfase entre hijos.
    /// </summary>
    public static readonly DependencyProperty StaggerProperty = DependencyProperty.RegisterAttached("Stagger", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is not Panel p) return;
            if ((bool)e.NewValue) p.Loaded += OnStaggerLoaded; else p.Loaded -= OnStaggerLoaded;
        }));
    public static bool GetStagger(DependencyObject o) => (bool)o.GetValue(StaggerProperty);
    public static void SetStagger(DependencyObject o, bool v) => o.SetValue(StaggerProperty, v);

    private static void OnStaggerLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Panel p || !Enabled) return;
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var i = 0;
        foreach (UIElement child in p.Children)
        {
            if (child.Visibility != Visibility.Visible) continue;
            var begin = TimeSpan.FromMilliseconds(55 * i++);
            var duration = TimeSpan.FromMilliseconds(380);
            var t = Transforms(child);
            child.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { BeginTime = begin, EasingFunction = ease, FillBehavior = FillBehavior.HoldEnd });
            t.Shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, duration) { BeginTime = begin, EasingFunction = ease });
            t.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.985, 1, duration) { BeginTime = begin, EasingFunction = ease });
            t.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.985, 1, duration) { BeginTime = begin, EasingFunction = ease });
        }
    }

    // ----- Aparición de un elemento («materializarse») -----
    /// <summary>
    /// El elemento aparece al cargarse: fundido, escala 0,94 → 1 y un desplazamiento opcional (<see cref="AppearFromProperty"/>,
    /// en píxeles: X,Y), 320 ms sin rebote. Para notificaciones e iconos de resultado.
    /// </summary>
    public static readonly DependencyProperty AppearProperty = DependencyProperty.RegisterAttached("Appear", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is FrameworkElement fe && (bool)e.NewValue) fe.Loaded += OnAppearLoaded;
        }));
    public static bool GetAppear(DependencyObject o) => (bool)o.GetValue(AppearProperty);
    public static void SetAppear(DependencyObject o, bool v) => o.SetValue(AppearProperty, v);

    public static readonly DependencyProperty AppearFromProperty = DependencyProperty.RegisterAttached("AppearFrom", typeof(Point), typeof(Motion), new PropertyMetadata(new Point(0, 8)));
    public static Point GetAppearFrom(DependencyObject o) => (Point)o.GetValue(AppearFromProperty);
    public static void SetAppearFrom(DependencyObject o, Point v) => o.SetValue(AppearFromProperty, v);

    private static void OnAppearLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement fe || !Enabled) return;
        var from = GetAppearFrom(fe);
        var ease = new QuinticEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(320);
        var t = Transforms(fe);
        fe.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
        t.Shift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(from.X, 0, duration) { EasingFunction = ease });
        t.Shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(from.Y, 0, duration) { EasingFunction = ease });
        t.Scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, duration) { EasingFunction = ease });
        t.Scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, duration) { EasingFunction = ease });
    }

    // ----- Elevación al pasar el ratón -----
    /// <summary>
    /// Tarjeta interactiva: al pasar el ratón sube 3 px y gana una sombra suave (180 ms); al salir vuelve desde donde esté.
    /// </summary>
    public static readonly DependencyProperty LiftProperty = DependencyProperty.RegisterAttached("Lift", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, (d, e) =>
        {
            if (d is not FrameworkElement fe || !(bool)e.NewValue) return;
            var shadow = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 26, ShadowDepth = 6, Direction = 270, Opacity = 0, Color = Color.FromRgb(0x0F, 0x17, 0x2A) };
            fe.Effect = shadow;
            fe.MouseEnter += (_, _) => Lift(fe, shadow, true);
            fe.MouseLeave += (_, _) => Lift(fe, shadow, false);
        }));
    public static bool GetLift(DependencyObject o) => (bool)o.GetValue(LiftProperty);
    public static void SetLift(DependencyObject o, bool v) => o.SetValue(LiftProperty, v);

    private static void Lift(FrameworkElement fe, System.Windows.Media.Effects.DropShadowEffect shadow, bool up)
    {
        var duration = TimeSpan.FromMilliseconds(Enabled ? 180 : 0);
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        // Sin «From»: parte del valor presentado, así que entrar y salir rápido no produce saltos
        Transforms(fe).Shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(up ? -3 : 0, duration) { EasingFunction = ease });
        shadow.BeginAnimation(System.Windows.Media.Effects.DropShadowEffect.OpacityProperty, new DoubleAnimation(up ? 0.12 : 0, duration) { EasingFunction = ease });
    }

    private sealed record MotionTransforms(TranslateTransform Shift, ScaleTransform Scale);
    private static readonly DependencyProperty TransformsProperty = DependencyProperty.RegisterAttached("Transforms", typeof(MotionTransforms), typeof(Motion));

    /// <summary>Desplazamiento y escala compartidos por las animaciones del elemento (centrados).</summary>
    private static MotionTransforms Transforms(UIElement el)
    {
        if (el.GetValue(TransformsProperty) is MotionTransforms t) return t;
        t = new MotionTransforms(new TranslateTransform(), new ScaleTransform(1, 1));
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        el.RenderTransform = new TransformGroup { Children = { t.Scale, t.Shift } };
        el.SetValue(TransformsProperty, t);
        return t;
    }

    // ----- Entrada de contenido -----
    public static readonly DependencyProperty EnterProperty = DependencyProperty.RegisterAttached("Enter", typeof(bool), typeof(Motion),
        new PropertyMetadata(false, OnEnterChanged));
    public static bool GetEnter(DependencyObject o) => (bool)o.GetValue(EnterProperty);
    public static void SetEnter(DependencyObject o, bool v) => o.SetValue(EnterProperty, v);

    // Cambia el contenido (páginas) o la plantilla (pasos del asistente, que comparten el mismo modelo)
    private static readonly System.ComponentModel.DependencyPropertyDescriptor[] Watched =
    [
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ContentControl.ContentProperty, typeof(ContentControl)),
        System.ComponentModel.DependencyPropertyDescriptor.FromProperty(ContentControl.ContentTemplateProperty, typeof(ContentControl)),
    ];

    private static void OnEnterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ContentControl cc) return;
        foreach (var w in Watched)
            if ((bool)e.NewValue) w.AddValueChanged(cc, OnContentChanged);
            else w.RemoveValueChanged(cc, OnContentChanged);
    }

    private static void OnContentChanged(object? sender, EventArgs e)
    {
        if (sender is not ContentControl cc || !Enabled) return;
        var shift = new TranslateTransform(0, 8);
        cc.RenderTransform = shift;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var duration = TimeSpan.FromMilliseconds(220);
        cc.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = ease });
        shift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, duration) { EasingFunction = ease });
    }
}
