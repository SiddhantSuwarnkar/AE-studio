using System.Collections.ObjectModel;
using AecPdfStudio.Core.Annotations;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AecPdfStudio.ViewModels;

public enum BottomPanelSection
{
    Markups,
    Model3D,
    JavaScript
}

/// <summary>
/// ViewModel for the bottom Markups List, 3D Model Tree, and JavaScript inspection panels.
/// </summary>
public sealed partial class MarkupsListViewModel : ObservableObject
{
    private readonly IPdfPersistenceService _persistence;
    private readonly ISaveFileDialogService _saveDialog;
    private readonly IUserNotificationService _notifications;
    private DocumentTabViewModel? _activeTab;
    private bool _suppressSelectionSync;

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
    public ObservableCollection<string> CustomColumnNames { get; } = [];
    public ObservableCollection<string> AuthorOptions { get; } = ["All"];
    public ObservableCollection<string> SubjectOptions { get; } = ["All"];
    public ObservableCollection<string> LayerOptions { get; } = ["All"];
    public ObservableCollection<Pdf3DNodeModel> ThreeDNodes { get; } = [];
    public ObservableCollection<PdfJavaScriptEntry> JavaScriptEntries { get; } = [];

    public IReadOnlyList<string> GroupByOptions { get; } = ["None", "Subject", "Author", "Date", "Status", "Color", "Layer", "Space"];
    public IReadOnlyList<string> StatusOptions { get; } = ["All", "None", "Accepted", "Rejected", "Cancelled", "Completed"];
    public ObservableCollection<string> TypeOptions { get; } = ["All"];
    public ObservableCollection<string> PageOptions { get; } = ["All"];

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    private string _selectedStatusFilter = "All";

    [ObservableProperty]
    private string _selectedAuthorFilter = "All";

    [ObservableProperty]
    private string _selectedSubjectFilter = "All";

    [ObservableProperty]
    private string _selectedLayerFilter = "All";

    [ObservableProperty]
    private string _selectedTypeFilter = "All";

    [ObservableProperty]
    private string _selectedPageFilter = "All";

    [ObservableProperty]
    private string _selectedGroupBy = "Subject";

    [ObservableProperty]
    private bool _isFilterPanelVisible;

    [ObservableProperty]
    private AnnotationItemViewModel? _selectedRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMarkupsSectionVisible))]
    [NotifyPropertyChangedFor(nameof(Is3DSectionVisible))]
    [NotifyPropertyChangedFor(nameof(IsJavaScriptSectionVisible))]
    private BottomPanelSection _activeSection = BottomPanelSection.Markups;

    public bool IsMarkupsSectionVisible => ActiveSection == BottomPanelSection.Markups;
    public bool Is3DSectionVisible => ActiveSection == BottomPanelSection.Model3D;
    public bool IsJavaScriptSectionVisible => ActiveSection == BottomPanelSection.JavaScript;
    public bool Has3DContent => ThreeDNodes.Count > 0;
    public bool HasNo3DContent => ThreeDNodes.Count == 0;
    public bool HasJavaScriptContent => JavaScriptEntries.Count > 0;
    public bool HasNoJavaScriptContent => JavaScriptEntries.Count == 0;

    public event Action<AnnotationItemViewModel>? MarkupActivated;
    public event Action? GroupingChanged;

    public void AttachDocument(DocumentTabViewModel? tab)
    {
        if (_activeTab is not null)
        {
            _activeTab.Annotations.CollectionChanged -= OnSourceCollectionChanged;
        }

        _activeTab = tab;
        ThreeDNodes.Clear();
        JavaScriptEntries.Clear();

        if (_activeTab is not null)
        {
            _activeTab.Annotations.CollectionChanged += OnSourceCollectionChanged;
            foreach (var n in _activeTab.ThreeDNodes) ThreeDNodes.Add(n);
            foreach (var js in _activeTab.JavaScriptEntries) JavaScriptEntries.Add(js);
        }

        CustomColumnNames.Clear();
        if (_activeTab is not null)
        {
            foreach (var key in _activeTab.CustomColumnNames)
            {
                if (!CustomColumnNames.Contains(key, StringComparer.OrdinalIgnoreCase))
                    CustomColumnNames.Add(key);
            }
            foreach (var key in _activeTab.Annotations.SelectMany(a => a.Model.CustomColumns.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!CustomColumnNames.Contains(key, StringComparer.OrdinalIgnoreCase))
                    CustomColumnNames.Add(key);
            }
        }

        OnPropertyChanged(nameof(Has3DContent));
        OnPropertyChanged(nameof(HasNo3DContent));
        OnPropertyChanged(nameof(HasJavaScriptContent));
        OnPropertyChanged(nameof(HasNoJavaScriptContent));
        RefreshFilterOptions();
        RefreshFilter();
    }

    private void OnSourceCollectionChanged(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        RefreshFilterOptions();
        RefreshFilter();
    }

    partial void OnSearchTextChanged(string value) => RefreshFilter();
    partial void OnSelectedStatusFilterChanged(string value) => RefreshFilter();
    partial void OnSelectedAuthorFilterChanged(string value) => RefreshFilter();
    partial void OnSelectedSubjectFilterChanged(string value) => RefreshFilter();
    partial void OnSelectedTypeFilterChanged(string value) => RefreshFilter();
    partial void OnSelectedPageFilterChanged(string value) => RefreshFilter();
    partial void OnSelectedLayerFilterChanged(string value) => RefreshFilter();
    partial void OnSelectedGroupByChanged(string value)
    {
        RefreshFilter();
        GroupingChanged?.Invoke();
    }

    partial void OnSelectedRowChanged(AnnotationItemViewModel? value)
    {
        if (_suppressSelectionSync) return;
        if (value is not null && _activeTab is not null)
        {
            _activeTab.SelectSingleAnnotation(value);
            MarkupActivated?.Invoke(value);
        }
    }

    public void SyncSelectionFromCanvas(AnnotationItemViewModel? item)
    {
        if (ReferenceEquals(SelectedRow, item)) return;
        _suppressSelectionSync = true;
        try
        {
            SelectedRow = item;
        }
        finally
        {
            _suppressSelectionSync = false;
        }
    }

    public void ActivateMarkup(AnnotationItemViewModel item)
    {
        MarkupActivated?.Invoke(item);
    }

    private void RefreshFilterOptions()
    {
        SelectedAuthorFilter = UpdateOptionList(AuthorOptions, _activeTab?.Annotations.Select(a => a.Author) ?? [], SelectedAuthorFilter);
        SelectedSubjectFilter = UpdateOptionList(SubjectOptions, _activeTab?.Annotations.Select(a => a.Subject) ?? [], SelectedSubjectFilter);
        SelectedLayerFilter = UpdateOptionList(LayerOptions, _activeTab?.Annotations.Select(a => a.LayerName) ?? [], SelectedLayerFilter);
        SelectedTypeFilter = UpdateOptionList(TypeOptions, _activeTab?.Annotations.Select(a => a.TypeDisplayName) ?? [], SelectedTypeFilter);
        SelectedPageFilter = UpdateOptionList(PageOptions, _activeTab?.Annotations.Select(a => a.PageLabel) ?? [], SelectedPageFilter);
    }

    private static string UpdateOptionList(ObservableCollection<string> target, IEnumerable<string> values, string currentSelection)
    {
        var distinct = values.Where(v => !string.IsNullOrWhiteSpace(v)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(v => v).ToList();
        target.Clear();
        target.Add("All");
        foreach (var v in distinct) target.Add(v);

        if (string.IsNullOrWhiteSpace(currentSelection) || !target.Contains(currentSelection, StringComparer.OrdinalIgnoreCase))
            return "All";
        return currentSelection;
    }

    public void RefreshFilter()
    {
        var prevSelected = SelectedRow;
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
                a.Status.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                a.Space.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(SelectedStatusFilter) && !string.Equals(SelectedStatusFilter, "All", StringComparison.OrdinalIgnoreCase))
            query = query.Where(a => string.Equals(a.Status, SelectedStatusFilter, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(SelectedAuthorFilter) && !string.Equals(SelectedAuthorFilter, "All", StringComparison.OrdinalIgnoreCase))
            query = query.Where(a => string.Equals(a.Author, SelectedAuthorFilter, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(SelectedSubjectFilter) && !string.Equals(SelectedSubjectFilter, "All", StringComparison.OrdinalIgnoreCase))
            query = query.Where(a => string.Equals(a.Subject, SelectedSubjectFilter, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(SelectedLayerFilter) && !string.Equals(SelectedLayerFilter, "All", StringComparison.OrdinalIgnoreCase))
            query = query.Where(a => string.Equals(a.LayerName, SelectedLayerFilter, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(SelectedTypeFilter) && !string.Equals(SelectedTypeFilter, "All", StringComparison.OrdinalIgnoreCase))
            query = query.Where(a => string.Equals(a.TypeDisplayName, SelectedTypeFilter, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(SelectedPageFilter) && !string.Equals(SelectedPageFilter, "All", StringComparison.OrdinalIgnoreCase))
            query = query.Where(a => string.Equals(a.PageLabel, SelectedPageFilter, StringComparison.OrdinalIgnoreCase));

        query = SelectedGroupBy switch
        {
            "Subject" => query.OrderBy(a => a.Subject).ThenBy(a => a.PageIndex).ThenBy(a => a.Id),
            "Author" => query.OrderBy(a => a.Author).ThenBy(a => a.PageIndex).ThenBy(a => a.Id),
            "Date" => query.OrderBy(a => a.DateGroupKey).ThenBy(a => a.PageIndex).ThenBy(a => a.Id),
            "Status" => query.OrderBy(a => a.Status).ThenBy(a => a.PageIndex).ThenBy(a => a.Id),
            "Color" => query.OrderBy(a => a.ColorHex).ThenBy(a => a.PageIndex).ThenBy(a => a.Id),
            "Layer" => query.OrderBy(a => a.LayerName).ThenBy(a => a.PageIndex).ThenBy(a => a.Id),
            "Space" => query.OrderBy(a => a.SpaceDisplay).ThenBy(a => a.PageIndex).ThenBy(a => a.Id),
            _ => query.OrderBy(a => a.PageIndex).ThenBy(a => a.Id)
        };

        foreach (var item in query)
        {
            FilteredItems.Add(item);
        }

        if (prevSelected is not null && FilteredItems.Contains(prevSelected))
            SyncSelectionFromCanvas(prevSelected);
    }

    public void CommitTextEdit(AnnotationItemViewModel item, AnnotationTextField field, string oldValue, string newValue)
    {
        if (_activeTab is null || string.Equals(oldValue, newValue, StringComparison.Ordinal)) return;
        _activeTab.UndoRedo.Execute(new UpdateAnnotationTextCommand(item.Model, field, oldValue, newValue));
        item.NotifyAllChanged();
        _activeTab.IsModified = true;
        RefreshFilter();
    }

    public static string? GetGroupPropertyName(string groupBy) => groupBy switch
    {
        "Subject" => nameof(AnnotationItemViewModel.Subject),
        "Author" => nameof(AnnotationItemViewModel.Author),
        "Date" => nameof(AnnotationItemViewModel.DateGroupKey),
        "Status" => nameof(AnnotationItemViewModel.Status),
        "Color" => nameof(AnnotationItemViewModel.ColorHex),
        "Layer" => nameof(AnnotationItemViewModel.LayerName),
        "Space" => nameof(AnnotationItemViewModel.SpaceDisplay),
        _ => null
    };

    [RelayCommand]
    private void SelectSection(BottomPanelSection section) => ActiveSection = section;

    [RelayCommand]
    private void ToggleFilterPanel() => IsFilterPanelVisible = !IsFilterPanelVisible;

    [RelayCommand]
    private void ClearFilters()
    {
        SearchText = string.Empty;
        SelectedStatusFilter = "All";
        SelectedAuthorFilter = "All";
        SelectedSubjectFilter = "All";
        SelectedLayerFilter = "All";
        SelectedTypeFilter = "All";
        SelectedPageFilter = "All";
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

    public IReadOnlyList<AnnotationModel> GetExportableAnnotations()
    {
        if (_activeTab is null) return [];
        var blockedLayerIds = _activeTab.Layers
            .Where(l => !l.AllowExport)
            .Select(l => l.Id)
            .ToHashSet(StringComparer.Ordinal);

        return FilteredItems
            .Select(i => i.Model)
            .Where(m => string.IsNullOrEmpty(m.LayerId) || !blockedLayerIds.Contains(m.LayerId))
            .ToList();
    }

    [RelayCommand]
    private async Task ExportCsvAsync()
    {
        if (_activeTab is null) return;
        var path = _saveDialog.ShowSaveFileDialog($"{Path.GetFileNameWithoutExtension(_activeTab.FileName)}_markups.csv", "CSV Files (*.csv)|*.csv", "Export Markups to CSV");
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            await _persistence.ExportMarkupsCsvAsync(path, GetExportableAnnotations());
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
            await _persistence.ExportMarkupSummaryPdfAsync(path, _activeTab.FileName, GetExportableAnnotations());
        }
        catch (Exception ex)
        {
            _notifications.ShowError("PDF Summary Export Failed", ex.Message);
        }
    }
}
