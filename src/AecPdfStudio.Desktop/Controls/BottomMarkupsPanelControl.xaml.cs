using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using AecPdfStudio.Core.Annotations;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop.Controls;

public partial class BottomMarkupsPanelControl : UserControl
{
    private MarkupsListViewModel? _vm;
    private ICollectionView? _collectionView;
    private readonly Dictionary<(string AnnotationId, string Column), string> _editOriginals = [];

    public BottomMarkupsPanelControl()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.GroupingChanged -= ApplyGrouping;
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.CustomColumnNames.CollectionChanged -= OnCustomColumnsChanged;
        }

        _vm = DataContext as MarkupsListViewModel;
        if (_vm is not null)
        {
            _collectionView = CollectionViewSource.GetDefaultView(_vm.FilteredItems);
            MarkupsGrid.ItemsSource = _collectionView;
            _vm.GroupingChanged += ApplyGrouping;
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.CustomColumnNames.CollectionChanged += OnCustomColumnsChanged;
            SyncCustomColumns();
            ApplyGrouping();
        }
    }

    private void OnCustomColumnsChanged(object? sender, NotifyCollectionChangedEventArgs e)
        => SyncCustomColumns();

    private void SyncCustomColumns()
    {
        if (_vm is null) return;
        const int baseColumnCount = 10;
        while (MarkupsGrid.Columns.Count > baseColumnCount)
            MarkupsGrid.Columns.RemoveAt(MarkupsGrid.Columns.Count - 1);

        foreach (var colName in _vm.CustomColumnNames)
        {
            var col = new DataGridTextColumn
            {
                Header = colName,
                Binding = new Binding($"Model.CustomColumns[{colName}]")
                {
                    FallbackValue = string.Empty,
                    TargetNullValue = string.Empty,
                    UpdateSourceTrigger = UpdateSourceTrigger.LostFocus
                },
                Width = 100
            };
            MarkupsGrid.Columns.Add(col);
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MarkupsListViewModel.SelectedRow) && _vm?.SelectedRow is not null)
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_vm?.SelectedRow is not { } row) return;
                SetAllGroupsExpanded(true);
                MarkupsGrid.ScrollIntoView(row);
            });
        }
    }

    private void ApplyGrouping()
    {
        if (_vm is null || _collectionView is null) return;
        using (_collectionView.DeferRefresh())
        {
            _collectionView.GroupDescriptions.Clear();
            var prop = MarkupsListViewModel.GetGroupPropertyName(_vm.SelectedGroupBy);
            if (!string.IsNullOrEmpty(prop))
            {
                _collectionView.GroupDescriptions.Add(new PropertyGroupDescription(prop));
            }
        }
    }

    private void ExpandAllGroups_Click(object sender, RoutedEventArgs e) => SetAllGroupsExpanded(true);
    private void CollapseAllGroups_Click(object sender, RoutedEventArgs e) => SetAllGroupsExpanded(false);

    private void SetAllGroupsExpanded(bool expanded)
    {
        foreach (var expander in FindVisualChildren<Expander>(MarkupsGrid))
        {
            expander.IsExpanded = expanded;
        }
    }

    private static IEnumerable<T> FindVisualChildren<T>(DependencyObject root) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T typed) yield return typed;
            foreach (var sub in FindVisualChildren<T>(child))
                yield return sub;
        }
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

    private void MarkupsGrid_BeginningEdit(object sender, DataGridBeginningEditEventArgs e)
    {
        if (e.Row.Item is AnnotationItemViewModel item && item.IsEffectivelyLocked)
        {
            e.Cancel = true;
            return;
        }

        if (e.Row.Item is not AnnotationItemViewModel editedItem) return;
        var column = e.Column.Header?.ToString() ?? string.Empty;
        var original = column switch
        {
            "Subject" => editedItem.Subject,
            "Comments" => editedItem.Contents,
            "Author" => editedItem.Author,
            "Status" => editedItem.Status,
            _ => string.Empty
        };
        _editOriginals[(editedItem.Id, column)] = original;
    }

    private void MarkupsGrid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        if (e.EditAction == DataGridEditAction.Commit &&
            e.Row.Item is AnnotationItemViewModel item &&
            DataContext is MarkupsListViewModel vm)
        {
            var column = e.Column.Header?.ToString() ?? string.Empty;
            var key = (item.Id, column);
            if (_editOriginals.Remove(key, out var original))
            {
                var field = column switch
                {
                    "Subject" => AnnotationTextField.Subject,
                    "Comments" => AnnotationTextField.Contents,
                    "Author" => AnnotationTextField.Author,
                    "Status" => AnnotationTextField.Status,
                    _ => (AnnotationTextField?)null
                };
                if (field is not null)
                {
                    var newValue = e.EditingElement switch
                    {
                        TextBox textBox => textBox.Text,
                        ComboBox comboBox => comboBox.SelectedItem?.ToString() ?? comboBox.Text,
                        _ => column switch
                        {
                            "Subject" => item.Subject,
                            "Comments" => item.Contents,
                            "Author" => item.Author,
                            "Status" => item.Status,
                            _ => string.Empty
                        }
                    };
                    vm.CommitTextEdit(item, field.Value, original, newValue);
                }
            }
            Dispatcher.BeginInvoke(() => _collectionView?.Refresh());
        }
    }

    private void MarkupsGrid_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (DataContext is MarkupsListViewModel vm && vm.SelectedRow is not null)
        {
            vm.ActivateMarkup(vm.SelectedRow);
        }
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
