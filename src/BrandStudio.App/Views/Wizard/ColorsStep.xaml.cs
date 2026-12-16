using System.Windows;
using System.Windows.Controls;
using BrandStudio.App.ViewModels;

namespace BrandStudio.App.Views.Wizard;

public partial class ColorsStep : UserControl
{
    public ColorsStep() => InitializeComponent();

    private WizardViewModel Vm => (WizardViewModel)DataContext;

    private List<ColorRow> Selection()
    {
        var rows = ColorsGrid.SelectedItems.OfType<ColorRow>().ToList();
        if (rows.Count == 0 && Vm.SelectedColor != null) rows.Add(Vm.SelectedColor);
        return rows;
    }

    /// <summary>Selecciona en la tabla el color principal pulsado y lo muestra.</summary>
    private void OnMainColorClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ColorRow row) return;
        if (Vm.ColorSearch.Length > 0) Vm.ColorSearch = "";
        if (Vm.OnlyChangedColors && !row.HasTarget) Vm.OnlyChangedColors = false;
        ColorsGrid.SelectedItems.Clear();
        ColorsGrid.SelectedItem = row;
        ColorsGrid.ScrollIntoView(row);
        ColorsGrid.Focus();
    }

    private void OnAssignSelected(object sender, RoutedEventArgs e) => Vm.SetTargetForMany(Selection());
    private void OnProtectSelected(object sender, RoutedEventArgs e) => Vm.SetProtectionForMany(Selection(), true);
    private void OnUnprotectSelected(object sender, RoutedEventArgs e) => Vm.SetProtectionForMany(Selection(), false);

    /// <summary>Diseño adaptable: en anchos reducidos se estrecha el panel lateral y se ocultan columnas secundarias.</summary>
    private void OnBodySizeChanged(object sender, SizeChangedEventArgs e)
    {
        var w = e.NewSize.Width;
        SideColumn.Width = new GridLength(w < 980 ? 280 : 320);
        var tableWidth = w - SideColumn.Width.Value - 16;
        var compact = tableWidth < 860;
        var veryCompact = tableWidth < 760;
        // El uso en visuales se mantiene siempre visible: indica qué colores son los principales del informe
        ColInherited.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        ColPages.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        ColParts.Visibility = veryCompact ? Visibility.Collapsed : Visibility.Visible;
        OnlyTargetBox.Content = veryCompact ? "Con destino" : "Solo con destino";
        // Herramientas en una segunda fila cuando no caben junto a la búsqueda
        Grid.SetRow(ColorTools, compact ? 1 : 0);
        Grid.SetColumn(ColorTools, compact ? 0 : 3);
        Grid.SetColumnSpan(ColorTools, compact ? 4 : 1);
        ColorTools.HorizontalAlignment = compact ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        ColorTools.Margin = compact ? new Thickness(-6, 8, 0, 0) : new Thickness(8, 0, 0, 0);
    }

    private void OnClearTarget(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is ColorRow r) r.Target = null;
    }
}
