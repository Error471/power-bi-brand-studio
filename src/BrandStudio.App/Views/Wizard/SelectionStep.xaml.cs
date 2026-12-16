using System.Windows;
using System.Windows.Controls;
using BrandStudio.App.ViewModels;

namespace BrandStudio.App.Views.Wizard;

public partial class SelectionStep : UserControl
{
    public SelectionStep() => InitializeComponent();

    private void OnSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (DataContext is WizardViewModel vm) vm.SelectedNode = e.NewValue as TreeNode;
    }

    /// <summary>Un clic en un nodo parcial lo marca completo (el estado parcial solo lo calcula la aplicación).</summary>
    private void OnCheckClick(object sender, RoutedEventArgs e)
    {
        if (sender is CheckBox { DataContext: TreeNode n } cb && cb.IsChecked is null) n.IsChecked = true;
    }
}
