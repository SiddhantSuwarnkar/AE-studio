using System.Windows;
using System.Windows.Controls;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop.Controls;

public partial class ThumbnailsPanelControl : UserControl
{
    public ThumbnailsPanelControl()
    {
        InitializeComponent();
    }

    private void OnThumbnailItemLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm &&
            vm.SelectedTab is not null &&
            sender is FrameworkElement fe &&
            fe.DataContext is ThumbnailItemViewModel thumb)
        {
            _ = vm.SelectedTab.RenderThumbnailIfNeededAsync(thumb.PageIndex);
        }
    }

    private void OnThumbnailSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MainViewModel vm &&
            ThumbnailList.SelectedItem is ThumbnailItemViewModel thumb)
        {
            vm.NavigateToPage(thumb.PageNumber);
        }
    }
}
