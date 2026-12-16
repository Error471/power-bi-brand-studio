using System.Windows;
using System.Windows.Controls;

namespace BrandStudio.App.Views;

public partial class WizardView : UserControl
{
    public WizardView()
    {
        InitializeComponent();
        SizeChanged += OnSizeChanged;
    }

    /// <summary>En ventanas estrechas el indicador de pasos muestra solo el título del paso actual (el resto, como tooltip).</summary>
    private void OnSizeChanged(object sender, SizeChangedEventArgs e) => Stepper.Tag = e.NewSize.Width < 1060 ? "compact" : null;
}
