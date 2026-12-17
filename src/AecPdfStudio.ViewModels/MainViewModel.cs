using System.Collections.ObjectModel;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// Main shell ViewModel coordinating document tabs, dockable panels, navigation, and Stage 1 commands.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    private readonly IDocumentService _documentService;
    private readonly IFileDialogService _fileDialogService;
    private readonly IWorkspaceLogService _log;

    public MainViewModel(
        IDocumentService documentService,
        IFileDialogService fileDialogService,
        IWorkspaceLogService log)
    {
        _documentService = documentService;
        _fileDialogService = fileDialogService;
        _log = log;

        LeftPanels =
        [
            new ThumbnailsPanelViewModel(),
            new BookmarksPanelViewModel(),
            new ToolChestPanelViewModel(),
            new LayersPanelViewModel(),
            new MeasurementsPanelViewModel()
        ];

        _activeLeftPanel = LeftPanels[0];
    }

    public ObservableCollection<DocumentTabViewModel> OpenTabs { get; } = [];
    public IReadOnlyList<WorkspacePanelViewModel> LeftPanels { get; }
    public PropertiesPanelViewModel PropertiesPanel { get; } = new();
    public MarkupsListPanelViewModel MarkupsListPanel { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenDocument))]
    [NotifyPropertyChangedFor(nameof(StatusPageText))]
    [NotifyPropertyChangedFor(nameof(StatusZoomText))]
    [NotifyPropertyChangedFor(nameof(StatusDocumentInfo))]
    [NotifyCanExecuteChangedFor(nameof(CloseActiveTabCommand))]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand))]
    [NotifyCanExecuteChangedFor(nameof(ZoomOutCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResetZoomCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(RotateClockwiseCommand))]
    private DocumentTabViewModel? _selectedTab;

    [ObservableProperty]
    private WorkspacePanelViewModel _activeLeftPanel;

    [ObservableProperty]
    private bool _isLeftPanelVisible = true;

    [ObservableProperty]
    private bool _isRightPanelVisible = true;

    [ObservableProperty]
    private bool _isBottomPanelVisible = true;

    [ObservableProperty]
    private string _activeCursorTool = "Select";

    [ObservableProperty]
    private string _statusMessage = "Ready — Stage 1 Shell (Open a PDF via File > Open or Ctrl+O)";

    public bool HasOpenDocument => SelectedTab is not null;
    public string StatusPageText => SelectedTab?.PageStatusText ?? "No Document";
    public string StatusZoomText => SelectedTab?.ZoomText ?? "—";
    public string StatusDocumentInfo => SelectedTab is null
        ? "No PDF loaded"
        : $"{SelectedTab.FileName}  |  {SelectedTab.FileSizeDisplay}  |  Rotation {SelectedTab.RotationText}";

    partial void OnSelectedTabChanged(DocumentTabViewModel? oldValue, DocumentTabViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnSelectedTabPropertyChanged;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnSelectedTabPropertyChanged;
        }
    }

    private void OnSelectedTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(StatusPageText));
        OnPropertyChanged(nameof(StatusZoomText));
        OnPropertyChanged(nameof(StatusDocumentInfo));
    }

    [RelayCommand]
    private async Task OpenDocumentAsync()
    {
        try
        {
            var path = _fileDialogService.ShowOpenPdfDialog();
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            await OpenFilePathAsync(path);
        }
        catch (Exception ex)
        {
            _log.Error("Failed to open PDF document.", ex);
            StatusMessage = $"Error opening file: {ex.Message}";
        }
    }

    public async Task OpenFilePathAsync(string filePath)
    {
        var existing = OpenTabs.FirstOrDefault(t =>
            string.Equals(t.FilePath, filePath, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            SelectedTab = existing;
            StatusMessage = $"Switched to already-open tab: {existing.FileName}";
            return;
        }

        var model = await _documentService.OpenDocumentAsync(filePath);
        var tabVm = new DocumentTabViewModel(model);
        OpenTabs.Add(tabVm);
        SelectedTab = tabVm;
        StatusMessage = $"Opened '{tabVm.FileName}' (Stage 1 metadata placeholder — rendering in Stage 2)";
    }

    [RelayCommand]
    private void CloseTab(DocumentTabViewModel? tab)
    {
        if (tab is null)
        {
            return;
        }

        var index = OpenTabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        OpenTabs.RemoveAt(index);
        _log.Info($"Closed tab '{tab.FileName}'.");

        if (ReferenceEquals(SelectedTab, tab))
        {
            SelectedTab = OpenTabs.Count == 0
                ? null
                : OpenTabs[Math.Min(index, OpenTabs.Count - 1)];
        }

        StatusMessage = SelectedTab is null
            ? "All documents closed"
            : $"Active document: {SelectedTab.FileName}";
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void CloseActiveTab() => CloseTab(SelectedTab);

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void ZoomIn()
    {
        if (SelectedTab is null) return;
        SelectedTab.ZoomPercent = Math.Min(800.0, Math.Round(SelectedTab.ZoomPercent * 1.25));
        StatusMessage = $"Zoom set to {SelectedTab.ZoomText}";
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void ZoomOut()
    {
        if (SelectedTab is null) return;
        SelectedTab.ZoomPercent = Math.Max(10.0, Math.Round(SelectedTab.ZoomPercent / 1.25));
        StatusMessage = $"Zoom set to {SelectedTab.ZoomText}";
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void ResetZoom()
    {
        if (SelectedTab is null) return;
        SelectedTab.ZoomPercent = 100.0;
        StatusMessage = "Zoom reset to 100%";
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void PreviousPage()
    {
        if (SelectedTab is null) return;
        if (SelectedTab.CurrentPage > 1)
        {
            SelectedTab.CurrentPage--;
        }
        StatusMessage = SelectedTab.PageStatusText;
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void NextPage()
    {
        if (SelectedTab is null) return;
        if (SelectedTab.CurrentPage < SelectedTab.TotalPages)
        {
            SelectedTab.CurrentPage++;
        }
        StatusMessage = SelectedTab.PageStatusText;
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void RotateClockwise()
    {
        if (SelectedTab is null) return;
        SelectedTab.RotationDegrees = (SelectedTab.RotationDegrees + 90) % 360;
        StatusMessage = $"Page rotation: {SelectedTab.RotationText}";
    }

    [RelayCommand]
    private void SetCursorTool(string toolName)
    {
        ActiveCursorTool = toolName;
        StatusMessage = $"Active tool: {toolName}";
    }

    [RelayCommand]
    private void SelectLeftPanel(WorkspacePanelKind kind)
    {
        var match = LeftPanels.FirstOrDefault(p => p.Kind == kind);
        if (match is null) return;

        if (IsLeftPanelVisible && ReferenceEquals(ActiveLeftPanel, match))
        {
            IsLeftPanelVisible = false;
        }
        else
        {
            ActiveLeftPanel = match;
            IsLeftPanelVisible = true;
        }
    }

    [RelayCommand]
    private void ToggleLeftPanel() => IsLeftPanelVisible = !IsLeftPanelVisible;

    [RelayCommand]
    private void ToggleRightPanel() => IsRightPanelVisible = !IsRightPanelVisible;

    [RelayCommand]
    private void ToggleBottomPanel() => IsBottomPanelVisible = !IsBottomPanelVisible;

    [RelayCommand]
    private void ShowPlaceholderNotice(string featureName)
    {
        StatusMessage = $"[{featureName}] is a Stage 2+ placeholder and is not implemented in Stage 1.";
        _log.Info($"Placeholder command invoked: {featureName}");
    }
}
