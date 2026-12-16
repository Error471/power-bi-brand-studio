using System.Collections.Specialized;
using System.Windows.Controls;

namespace BrandStudio.App.Views.Wizard;

public partial class ProcessingView : UserControl
{
    public ProcessingView()
    {
        InitializeComponent();
        // Desplaza el registro al último evento
        ((INotifyCollectionChanged)Log.Items).CollectionChanged += (_, _) =>
        {
            if (Log.Items.Count > 0) Log.ScrollIntoView(Log.Items[^1]);
        };
    }
}
