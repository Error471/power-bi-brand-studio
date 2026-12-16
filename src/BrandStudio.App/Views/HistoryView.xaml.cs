using System.Windows.Controls;
using System.Windows.Input;
using BrandStudio.App.ViewModels;

namespace BrandStudio.App.Views;

public partial class HistoryView : UserControl
{
    public HistoryView() => InitializeComponent();

    private HistoryViewModel? Vm => DataContext as HistoryViewModel;

    private void OnRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (Vm?.Selected != null && Vm.OpenReportCommand.CanExecute(null)) Vm.OpenReportCommand.Execute(null);
    }

    private void OnGridKeyDown(object sender, KeyEventArgs e)
    {
        if (Vm?.Selected is null) return;
        if (e.Key == Key.Delete) { Vm.DeleteCommand.Execute(null); e.Handled = true; }
        else if (e.Key == Key.Enter) { Vm.OpenReportCommand.Execute(null); e.Handled = true; }
    }
}
