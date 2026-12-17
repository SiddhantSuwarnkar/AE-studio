using System.Collections.ObjectModel;
using AecPdfStudio.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// ViewModel for the bottom Markups List panel: synchronization, search, filtering, grouping, sorting, and CSV/PDF export.
/// </summary>
public sealed partial class MarkupsListViewModel : ObservableObject
{
    private readonly IPdfPersistenceService _persistence;
    private readonly ISaveFileDialogService _saveDialog;
    private readonly IUserNotificationService _notifications;
    private DocumentTabViewModel? _activeTab;

    public MarkupsListViewModel(
        IPdfPersistenceService persistence,
        ISaveFileDialogService saveDialog,
        IUserNotificationService notifications)
    {
        _persistence = persistence;
        _saveDialog = saveDialog;
        _notifications = notifications;
    }

    public ObservableCollection<AnnotationItemViewModel> FilteredItems { get; } = [];
    public ObservableCollection<string> CustomColumnNames { get; } = ["Discipline", "CostCode"];

    public IReadOnlyList<string> GroupByOptions { get; } = ["None", "Subject", "Author", "Status", "Layer", "Page"];
    public IReadOnlyList<string> StatusOptions { get; } = ["All", "None", "Accepted", "Rejected", "Cancelled", "Completed"];

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _selectedStatusFilter = "All";

    [ObservableProperty]
    private string _selectedGroupBy = "None";

    [ObservableProperty]
    private AnnotationItemViewModel? _selectedRow;

    public event Action<AnnotationItemViewModel>? MarkupActivated;

    public void AttachDocument(DocumentTabViewModel? tab)
    {
        if (_activeTab is not null)
        {
            _activeTab.Annotations.CollectionChanged -= OnSourceCollectionChanged;
        }

        _activeTab = tab;
        if (_activeTab is not null)
        {
            _activeTab.Annotations.CollectionChanged += OnSourceCollectionChanged;
        }

        RefreshFilter();
    }

    private void OnSourceCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        => RefreshFilter();

    partial void OnSearchTextChanged(string value) => RefreshFilter();
    partial void OnSelectedStatusFilterChanged(string value) => RefreshFilter();
    partial void OnSelectedGroupByChanged(string value) => RefreshFilter();

    partial void OnSelectedRowChanged(AnnotationItemViewModel? value)
    {
        if (value is not null && _activeTab is not null)
        {
            _activeTab.SelectSingleAnnotation(value);
            MarkupActivated?.Invoke(value);
        }
    }

    public void RefreshFilter()
    {
        FilteredItems.Clear();
        if (_activeTab is null) return;

        IEnumerable<AnnotationItemViewModel> query = _activeTab.Annotations;

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var term = SearchText.Trim();
            query = query.Where(a =>
                a.Subject.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.Contents.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.Author.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.LayerName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.Status.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.Equals(SelectedStatusFilter, "All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(a => string.Equals(a.Status, SelectedStatusFilter, StringComparison.OrdinalIgnoreCase));
        }

        query = SelectedGroupBy switch
        {
            "Subject" => query.OrderBy(a => a.Subject).ThenBy(a => a.PageIndex),
            "Author" => query.OrderBy(a => a.Author).ThenBy(a => a.PageIndex),
            "Status" => query.OrderBy(a => a.Status).ThenBy(a => a.PageIndex),
            "Layer" => query.OrderBy(a => a.LayerName).ThenBy(a => a.PageIndex),
            "Page" => query.OrderBy(a => a.PageIndex).ThenBy(a => a.Subject),
            _ => query
        };

        foreach (var item in query)
        {
            FilteredItems.Add(item);
        }
    }

    [RelayCommand]
    private void AddCustomColumn()
    {
        var name = _saveDialog.PromptForText("Add Custom Column", "Enter custom column name:");
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!CustomColumnNames.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            CustomColumnNames.Add(name.Trim());
        }
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        if (_activeTab is null) return;
        var path = _saveDialog.ShowSaveFileDialog($"{Path.GetFileNameWithoutExtension(_activeTab.FileName)}_markups.csv", "CSV Files (*.csv)|*.csv", "Export Markups to CSV");
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            await _persistence.ExportMarkupsCsvAsync(path, [.. FilteredItems.Select(i => i.Model)]);
        }
        catch (Exception ex)
        {
            _notifications.ShowError("CSV Export Failed", ex.Message);
        }
    }

    [RelayCommand]
    private async Task ExportPdfSummaryAsync()
    {
        if (_activeTab is null) return;
        var path = _saveDialog.ShowSaveFileDialog($"{Path.GetFileNameWithoutExtension(_activeTab.FileName)}_summary.pdf", "PDF Files (*.pdf)|*.pdf", "Export PDF Markup Summary");
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            await _persistence.ExportMarkupSummaryPdfAsync(path, _activeTab.FileName, [.. FilteredItems.Select(i => i.Model)]);
        }
        catch (Exception ex)
        {
            _notifications.ShowError("PDF Summary Export Failed", ex.Message);
        }
    }
}
