using System.Windows;
using System.Windows.Controls;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop.Controls;

public partial class PropertiesPanelControl : UserControl
{
    public PropertiesPanelControl()
    {
        InitializeComponent();
    }

    private void StyleControl_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (DataContext is MainViewModel vm && vm.SelectedAnnotation is not null)
        {
            vm.ApplyActiveStyleToSelection();
        }
    }

    private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        if (DataContext is MainViewModel vm && vm.SelectedAnnotation is not null)
        {
            vm.ApplyActiveStyleToSelection();
        }
    }

    private void LayerCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (DataContext is MainViewModel vm && LayerCombo.SelectedItem is LayerItemViewModel layer && vm.SelectedAnnotation is not null)
        {
            if (vm.AssignSelectedToLayerCommand.CanExecute(layer))
            {
                vm.AssignSelectedToLayerCommand.Execute(layer);
            }
        }
    }
}
