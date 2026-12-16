using System.Windows;
using System.Windows.Controls;
using BrandStudio.App.ViewModels;

namespace BrandStudio.App.Views.Wizard;

public partial class ResultView : UserControl
{
    public ResultView() => InitializeComponent();

    private void OnExport(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || DataContext is not WizardViewModel vm) return;
        var menu = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (label, fmt) in new[] { ("HTML", "html"), ("JSON", "json"), ("CSV", "csv"), ("Texto (TXT)", "txt") })
            menu.Items.Add(new MenuItem { Header = label, Command = vm.ExportReportCommand, CommandParameter = fmt });
        menu.IsOpen = true;
    }
}
