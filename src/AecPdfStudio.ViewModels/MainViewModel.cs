using System.Collections.ObjectModel;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// Main shell ViewModel coordinating document tabs, PDFium rendering, navigation, zoom/pan, and dockable panels.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IDocumentService _documentService;
    private readonly IFileDialogService _fileDialogService;
    private readonly IPasswordPromptService _passwordPrompt;
    private readonly IUserNotificationService _notifications;
    private readonly IWorkspaceLogService _log;

    public MainViewModel(
        IDocumentService documentService,
        IFileDialogService fileDialogService,
        IPasswordPromptService passwordPrompt,
        IUserNotificationService notifications,
        IWorkspaceLogService log)
    {
        _documentService = documentService;
        _fileDialogService = fileDialogService;
        _passwordPrompt = passwordPrompt;
        _notifications = notifications;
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

    public event Action<int>? ScrollToPageRequested;
    public event Func<(double Width, double Height)>? ViewportSizeRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenDocument))]
    [NotifyPropertyChangedFor(nameof(StatusPageText))]
    [NotifyPropertyChangedFor(nameof(StatusZoomText))]
    [NotifyPropertyChangedFor(nameof(StatusDimensionsText))]
    [NotifyPropertyChangedFor(nameof(StatusDocumentInfo))]
    [NotifyCanExecuteChangedFor(nameof(CloseActiveTabCommand))]
    [NotifyCanExecuteChangedFor(nameof(ZoomInCommand))]
    [NotifyCanExecuteChangedFor(nameof(ZoomOutCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResetZoomCommand))]
    [NotifyCanExecuteChangedFor(nameof(FitPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(FitWidthCommand))]
    [NotifyCanExecuteChangedFor(nameof(FirstPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(PreviousPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(NextPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(LastPageCommand))]
    [NotifyCanExecuteChangedFor(nameof(GoToPageCommand))]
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
    private bool _isDocumentLoading;

    [ObservableProperty]
    private string _activeCursorTool = "Select";

    [ObservableProperty]
    private string _statusMessage = "Ready — Open a PDF via File > Open or Ctrl+O";

    public bool HasOpenDocument => SelectedTab is not null;
    public string StatusPageText => SelectedTab?.PageStatusText ?? "No Document";
    public string StatusZoomText => SelectedTab?.ZoomText ?? "—";
    public string StatusDimensionsText => SelectedTab?.CurrentPageDimensionsText ?? "—";
    public string StatusDocumentInfo => SelectedTab is null
        ? "No PDF loaded"
        : $"{SelectedTab.FileName}  |  {SelectedTab.FileSizeDisplay}  |  {SelectedTab.RotationText}";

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
        OnPropertyChanged(nameof(StatusDimensionsText));
        OnPropertyChanged(nameof(StatusDocumentInfo));
    }

    [RelayCommand]
    private async Task OpenDocumentAsync()
    {
        var path = _fileDialogService.ShowOpenPdfDialog();
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await OpenFilePathAsync(path);
    }

    public async Task OpenFilePathAsync(string filePath)
    {
        var existing = OpenTabs.FirstOrDefault(t =>
            string.Equals(t.FilePath, filePath, StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
        {
            SelectedTab = existing;
            StatusMessage = $"Switched to tab: {existing.FileName}";
            return;
        }

        IsDocumentLoading = true;
        StatusMessage = $"Loading '{Path.GetFileName(filePath)}'...";

        try
        {
            string? password = null;
            var isRetry = false;

            while (true)
            {
                try
                {
                    var model = await _documentService.OpenDocumentAsync(filePath, password);
                    var tabVm = new DocumentTabViewModel(model);
                    OpenTabs.Add(tabVm);
                    SelectedTab = tabVm;
                    StatusMessage = $"Opened '{tabVm.FileName}' ({tabVm.TotalPages} {(tabVm.TotalPages == 1 ? "page" : "pages")})";
                    return;
                }
                catch (PdfOpenException ex) when (ex.ErrorKind is PdfErrorKind.PasswordRequired or PdfErrorKind.IncorrectPassword)
                {
                    password = _passwordPrompt.PromptForPassword(Path.GetFileName(filePath), isRetry);
                    if (password is null)
                    {
                        StatusMessage = "Password entry cancelled.";
                        return;
                    }
                    isRetry = true;
                }
            }
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to open PDF '{filePath}'.", ex);
            StatusMessage = $"Error opening file: {ex.Message}";
            _notifications.ShowError("Unable to Open PDF", ex.Message);
        }
        finally
        {
            IsDocumentLoading = false;
        }
    }

    [RelayCommand]
    private void CloseTab(DocumentTabViewModel? tab)
    {
        if (tab is null) return;

        var index = OpenTabs.IndexOf(tab);
        if (index < 0) return;

        OpenTabs.RemoveAt(index);
        if (ReferenceEquals(SelectedTab, tab))
        {
            SelectedTab = OpenTabs.Count == 0
                ? null
                : OpenTabs[Math.Min(index, OpenTabs.Count - 1)];
        }

        tab.Dispose();
        _log.Info($"Closed and disposed tab '{tab.FileName}'.");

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
        SetZoom(SelectedTab.ZoomPercent * 1.25);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void ZoomOut()
    {
        if (SelectedTab is null) return;
        SetZoom(SelectedTab.ZoomPercent / 1.25);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void ResetZoom() => SetZoom(100.0);

    public void SetZoom(double newZoomPercent)
    {
        if (SelectedTab is null) return;
        SelectedTab.CancelPendingRenders();
        SelectedTab.ZoomPercent = Math.Clamp(Math.Round(newZoomPercent, 1), 10.0, 800.0);
        StatusMessage = $"Zoom: {SelectedTab.ZoomText}";
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void FitPage()
    {
        if (SelectedTab is null || ViewportSizeRequested is null) return;
        var (vw, vh) = ViewportSizeRequested.Invoke();
        if (vw <= 40 || vh <= 40) return;

        var page = SelectedTab.Pages[Math.Clamp(SelectedTab.CurrentPage - 1, 0, SelectedTab.Pages.Count - 1)];
        var swap = (SelectedTab.RotationDegrees % 180) != 0;
        var wDip = (swap ? page.Info.HeightPoints : page.Info.WidthPoints) * (96.0 / 72.0);
        var hDip = (swap ? page.Info.WidthPoints : page.Info.HeightPoints) * (96.0 / 72.0);

        var scale = Math.Min((vw - 48) / wDip, (vh - 48) / hDip);
        SetZoom(scale * 100.0);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void FitWidth()
    {
        if (SelectedTab is null || ViewportSizeRequested is null) return;
        var (vw, _) = ViewportSizeRequested.Invoke();
        if (vw <= 40) return;

        var page = SelectedTab.Pages[Math.Clamp(SelectedTab.CurrentPage - 1, 0, SelectedTab.Pages.Count - 1)];
        var swap = (SelectedTab.RotationDegrees % 180) != 0;
        var wDip = (swap ? page.Info.HeightPoints : page.Info.WidthPoints) * (96.0 / 72.0);

        var scale = (vw - 48) / wDip;
        SetZoom(scale * 100.0);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void FirstPage() => NavigateToPage(1);

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void PreviousPage()
    {
        if (SelectedTab is null) return;
        NavigateToPage(SelectedTab.CurrentPage - 1);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void NextPage()
    {
        if (SelectedTab is null) return;
        NavigateToPage(SelectedTab.CurrentPage + 1);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void LastPage()
    {
        if (SelectedTab is null) return;
        NavigateToPage(SelectedTab.TotalPages);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void GoToPage(string? pageText)
    {
        if (SelectedTab is null) return;
        if (int.TryParse(pageText ?? SelectedTab.PageNumberInput, out var page))
        {
            NavigateToPage(page);
        }
        else
        {
            SelectedTab.PageNumberInput = SelectedTab.CurrentPage.ToString();
        }
    }

    public void NavigateToPage(int pageNumber)
    {
        if (SelectedTab is null) return;
        var clamped = Math.Clamp(pageNumber, 1, SelectedTab.TotalPages);
        SelectedTab.CurrentPage = clamped;
        StatusMessage = SelectedTab.PageStatusText;
        ScrollToPageRequested?.Invoke(clamped - 1);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void RotateClockwise()
    {
        if (SelectedTab is null) return;
        SelectedTab.CancelPendingRenders();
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
        StatusMessage = $"[{featureName}] is a Stage 3+ placeholder and is not implemented in Stage 2.";
        _log.Info($"Placeholder command invoked: {featureName}");
    }

    public void Dispose()
    {
        foreach (var tab in OpenTabs)
        {
            tab.Dispose();
        }
        OpenTabs.Clear();
    }
}
