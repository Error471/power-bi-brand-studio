using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace BrandStudio.App.Views;

public enum MessageKind { Info, Question, Error, Danger, Warning }

/// <summary>Cuadro de mensaje con el estilo de la aplicación (sustituye a MessageBox).</summary>
public sealed class MessageDialog : Window
{
    private MessageDialog(string title, string message, string accept, string? cancel, MessageKind kind)
    {
        Title = title;
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = (FontFamily)Application.Current.Resources["F.Text"];

        var (glyph, brush, soft) = kind switch
        {
            MessageKind.Error or MessageKind.Danger => ("", "B.Error", "B.ErrorSoft"),
            MessageKind.Warning => ("", "B.Warning", "B.WarningSoft"),
            MessageKind.Question => ("", "B.AccentText", "B.AccentSoft"),
            _ => ("", "B.Info", "B.InfoSoft"),
        };
        var icon = new Border
        {
            Width = 40, Height = 40, CornerRadius = new CornerRadius(20), Background = (Brush)Application.Current.Resources[soft],
            Child = new TextBlock { Text = glyph, Style = (Style)Application.Current.Resources["T.Icon"], FontSize = 18, Foreground = (Brush)Application.Current.Resources[brush] },
            VerticalAlignment = VerticalAlignment.Top,
        };
        var text = new StackPanel { Margin = new Thickness(16, 0, 0, 0), MaxWidth = 440 };
        text.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["T.Subtitle"], TextWrapping = TextWrapping.Wrap });
        text.Children.Add(new TextBlock { Text = message, Style = (Style)Application.Current.Resources["T.Secondary"], Margin = new Thickness(0, 6, 0, 0) });
        var top = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        top.Children.Add(icon);
        top.Children.Add(text);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        if (cancel != null)
        {
            var c = new Button { Content = cancel, IsCancel = true, MinWidth = 96 };
            c.Click += (_, _) => { DialogResult = false; };
            buttons.Children.Add(c);
        }
        var a = new Button
        {
            Content = accept, IsDefault = true, MinWidth = 96, Margin = new Thickness(8, 0, 0, 0),
            Style = (Style)Application.Current.Resources[kind == MessageKind.Danger ? "Btn.Danger" : "Btn.Primary"],
        };
        a.Click += (_, _) => { DialogResult = true; };
        if (cancel is null) a.IsCancel = true;
        buttons.Children.Add(a);

        var root = new StackPanel();
        root.Children.Add(top);
        root.Children.Add(buttons);
        Content = new Border
        {
            Background = Brushes.White, CornerRadius = new CornerRadius(14), Padding = new Thickness(24, 22, 24, 20), Margin = new Thickness(24),
            BorderBrush = (Brush)Application.Current.Resources["B.Border"], BorderThickness = new Thickness(1),
            Effect = (System.Windows.Media.Effects.Effect)Application.Current.Resources["E.Raised"], Child = root, MinWidth = 380,
        };
        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Loaded += (_, _) => a.Focus();
    }

    public static bool Show(Window? owner, string title, string message, string accept, string? cancel, MessageKind kind)
    {
        var d = new MessageDialog(title, message, accept, cancel, kind);
        if (owner != null && owner.IsLoaded) d.Owner = owner;
        else d.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return d.ShowDialog() == true;
    }
}
