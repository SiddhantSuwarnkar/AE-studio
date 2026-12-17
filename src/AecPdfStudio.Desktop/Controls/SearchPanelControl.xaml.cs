using System.Windows.Controls;
using AecPdfStudio.Core.Models;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop.Controls;

public partial class SearchPanelControl : UserControl
{
    public SearchPanelControl()
    {
        InitializeComponent();
    }

    private void OnResultSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MainViewModel vm &&
            sender is ListBox lb &&
            lb.SelectedItem is TextSearchResult res)
        {
            vm.SearchPanel.SelectResultCommand.Execute(res);
        }
    }
}
