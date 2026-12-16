using System.Windows;
using System.Windows.Input;
using BrandStudio.App.ViewModels;
using BrandStudio.Core.PowerBI.Pbip;

namespace BrandStudio.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        StateChanged += (_, _) => UpdateMaximized();
        DragEnter += OnDragEnter;
        DragOver += OnDragEnter;
        DragLeave += (_, _) => DropOverlay.Visibility = Visibility.Collapsed;
        Drop += OnDrop;
        UpdateMaximized();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not ShellViewModel s) return;
            Sidebar.Width = s.IsNavCollapsed ? CollapsedNavWidth : ExpandedNavWidth;
            s.PropertyChanged += (_, a) => { if (a.PropertyName == nameof(ShellViewModel.IsNavCollapsed)) AnimateSidebar(s.IsNavCollapsed); };
        };
    }

    private const double ExpandedNavWidth = 240, CollapsedNavWidth = 68;

    /// <summary>
    /// Contrae o expande el menú lateral. La animación parte del ancho actual (si se pulsa a mitad, se invierte sin saltos)
    /// y es críticamente amortiguada: 280 ms con salida suave, sin rebote. Sin animaciones del sistema, cambia al instante.
    /// </summary>
    private void AnimateSidebar(bool collapsed)
    {
        var to = collapsed ? CollapsedNavWidth : ExpandedNavWidth;
        if (!SystemParameters.ClientAreaAnimation) { Sidebar.BeginAnimation(WidthProperty, null); Sidebar.Width = to; return; }
        var from = Sidebar.ActualWidth; // valor presentado: si había otra animación en curso, se continúa desde aquí
        var anim = new System.Windows.Media.Animation.DoubleAnimation(from, to, TimeSpan.FromMilliseconds(280))
        {
            EasingFunction = new System.Windows.Media.Animation.QuinticEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
            FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop,
        };
        anim.Completed += (_, _) => Sidebar.Width = to;
        Sidebar.Width = to; // valor base final (se ve al terminar la animación)
        Sidebar.BeginAnimation(WidthProperty, anim, System.Windows.Media.Animation.HandoffBehavior.SnapshotAndReplace);
    }

    private ShellViewModel Shell => (ShellViewModel)DataContext;

    private void UpdateMaximized()
    {
        // Con WindowChrome, la ventana maximizada excede el área de trabajo: se compensa el borde
        Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        MaxButton.Content = WindowState == WindowState.Maximized ? "" : "";
        System.Windows.Automation.AutomationProperties.SetName(MaxButton, WindowState == WindowState.Maximized ? "Restaurar" : "Maximizar");
    }

    private void OnMinimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void OnMaximize(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (Shell.Current != null && !Shell.Current.CanLeave()) e.Cancel = true;
        base.OnClosing(e);
    }

    /// <summary>Navegación lateral: responde a clic, teclado (flechas/espacio) y automatización por igual.</summary>
    private void OnNavChecked(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.RadioButton { Tag: PageKey key } && Shell.CurrentKey != key) Shell.NavigateTo(key, null);
    }

    private void OnDesktopStatusClick(object sender, MouseButtonEventArgs e) => Shell.NavigateTo(PageKey.Diagnostics, null);

    /// <summary>Informes contenidos en lo arrastrado: archivos .pbix/.pbip y proyectos PBIP dentro de carpetas.</summary>
    public static List<string> CollectReports(IEnumerable<string> paths)
    {
        var list = new List<string>();
        foreach (var p in paths)
        {
            if (File.Exists(p) && (p.EndsWith(".pbix", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".pbip", StringComparison.OrdinalIgnoreCase))) list.Add(p);
            else if (Directory.Exists(p))
            {
                list.AddRange(PbipProject.FindProjects(p));
                list.AddRange(Directory.EnumerateFiles(p, "*.pbix", SearchOption.TopDirectoryOnly));
            }
        }
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    private void OnDragEnter(object sender, DragEventArgs e)
    {
        var ok = e.Data.GetDataPresent(DataFormats.FileDrop);
        e.Effects = ok ? DragDropEffects.Copy : DragDropEffects.None;
        DropOverlay.Visibility = ok ? Visibility.Visible : Visibility.Collapsed;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        DropOverlay.Visibility = Visibility.Collapsed;
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
        var reports = CollectReports(files);
        if (reports.Count == 0)
        {
            Shell.Notify("No se encontraron informes .pbix ni proyectos .pbip en lo que ha soltado.", ToastKind.Warning);
            return;
        }
        // Se personaliza un informe cada vez: con varios, se abre el primero
        if (reports.Count > 1) Shell.Notify($"Se ha abierto «{Path.GetFileName(reports[0])}». Los informes se personalizan de uno en uno.", ToastKind.Info);
        Shell.NavigateTo(PageKey.NewReport, reports[0]);
    }
}
