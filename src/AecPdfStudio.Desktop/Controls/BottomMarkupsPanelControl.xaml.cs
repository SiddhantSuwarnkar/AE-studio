using System.Windows;
using System.Windows.Controls;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop.Controls;

public partial class BottomMarkupsPanelControl : UserControl
{
    public BottomMarkupsPanelControl()
    {
        InitializeComponent();
    }

    private void ColumnsButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn) return;
        var menu = new ContextMenu();
        foreach (var col in MarkupsGrid.Columns)
        {
            var header = col.Header?.ToString() ?? "Column";
            var item = new MenuItem
            {
                Header = header,
                IsCheckable = true,
                IsChecked = col.Visibility == Visibility.Visible
            };
            item.Click += (_, _) =>
            {
                col.Visibility = item.IsChecked ? Visibility.Visible : Visibility.Collapsed;
            };
            menu.Items.Add(item);
        }
        menu.PlacementTarget = btn;
        menu.IsOpen = true;
    }

    private void ZoomToMarkup_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MarkupsListViewModel vm && vm.SelectedRow is not null)
        {
            var row = vm.SelectedRow;
            vm.SelectedRow = null;
            vm.SelectedRow = row;
        }
    }
}
