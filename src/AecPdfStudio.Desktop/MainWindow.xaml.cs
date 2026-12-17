using System.Windows;
using System.Windows.Controls;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }

    private void OnExitClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void DynamicStyle_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        if (DataContext is MainViewModel vm && vm.SelectedAnnotation is not null)
        {
            vm.ApplyActiveStyleToSelection();
        }
    }

    private void DynamicStyle_Click(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (DataContext is MainViewModel vm && vm.SelectedAnnotation is not null)
        {
            vm.ApplyActiveStyleToSelection();
        }
    }

    private void DynamicOpacity_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        if (DataContext is MainViewModel vm && vm.SelectedAnnotation is not null)
        {
            vm.ApplyActiveStyleToSelection();
        }
    }
}
