using System.Windows;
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
}
