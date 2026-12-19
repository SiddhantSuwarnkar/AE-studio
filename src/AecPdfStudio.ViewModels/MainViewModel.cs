using System.Collections.ObjectModel;
using AecPdfStudio.Core.Annotations;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// Main shell ViewModel coordinating document tabs, PDFium rendering, annotation tools,
/// Dynamic Properties toolbar, Layers, Tool Chest, Markups List, and Search.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IDocumentService _documentService;
    private readonly IPdfEngineService _pdfEngine;
    private readonly IPdfPersistenceService _persistence;
    private readonly IFileDialogService _fileDialogService;
    private readonly ISaveFileDialogService _saveFileDialogService;
    private readonly IPasswordPromptService _passwordPrompt;
    private readonly IUserNotificationService _notifications;
    private readonly IWorkspaceLogService _log;
    private readonly IPdfPrintService? _printService;

    private List<AnnotationModel> _clipboard = [];
    private AnnotationStyle? _formatPainterStyle;

    public MainViewModel(
        IDocumentService documentService,
        IPdfEngineService pdfEngine,
        IPdfPersistenceService persistence,
        IToolChestService toolChestService,
        IFileDialogService fileDialogService,
        ISaveFileDialogService saveFileDialogService,
        IPasswordPromptService passwordPrompt,
        IUserNotificationService notifications,
        IWorkspaceLogService log,
        IPdfPrintService? printService = null)
    {
        _documentService = documentService;
        _pdfEngine = pdfEngine;
        _persistence = persistence;
        _fileDialogService = fileDialogService;
        _saveFileDialogService = saveFileDialogService;
        _passwordPrompt = passwordPrompt;
        _notifications = notifications;
        _log = log;
        _printService = printService;

        MarkupsList = new MarkupsListViewModel(persistence, saveFileDialogService, notifications);
        ToolChest = new ToolChestViewModel(toolChestService, saveFileDialogService);
        SearchPanel = new SearchPanelViewModel();

        LeftPanels =
        [
            new ThumbnailsPanelViewModel(),
            new BookmarksPanelViewModel(),
            new ToolChestPanelViewModel(),
            new LayersPanelViewModel(),
            new MeasurementsPanelViewModel(),
            new SearchPanelHostViewModel()
        ];

        _activeLeftPanel = LeftPanels[0];

        MarkupsList.MarkupActivated += item =>
        {
            NavigateToPage(item.PageNumber);
            NavigateToMarkupRequested?.Invoke(item);
            SyncDynamicPropertiesFromSelection();
        };

        ToolChest.PresetActivated += OnToolChestPresetActivated;
        SearchPanel.ResultSelected += res => NavigateToPage(res.PageNumber);
    }

    public ObservableCollection<DocumentTabViewModel> OpenTabs { get; } = [];
    public IReadOnlyList<WorkspacePanelViewModel> LeftPanels { get; }
    public PropertiesPanelViewModel PropertiesPanel { get; } = new();
    public MarkupsListViewModel MarkupsList { get; }
    public ToolChestViewModel ToolChest { get; }
    public SearchPanelViewModel SearchPanel { get; }

    public IReadOnlyList<string> FontFamilyOptions { get; } = ["Segoe UI", "Arial", "Calibri", "Consolas", "Times New Roman"];
    public IReadOnlyList<double> FontSizeOptions { get; } = [8, 9, 10, 11, 12, 14, 16, 18, 20, 24, 28, 36, 48];
    public IReadOnlyList<double> LineWidthOptions { get; } = [0.5, 1, 1.5, 2, 3, 4, 6, 8, 12];
    public IReadOnlyList<string> ColorPalette { get; } = ["#E53935", "#1E88E5", "#43A047", "#FDD835", "#FB8C00", "#8E24AA", "#1B1F24", "#FFFFFF", "#00000000"];
    public IReadOnlyList<LineStyleKind> LineStyleOptions { get; } = [LineStyleKind.Solid, LineStyleKind.Dashed, LineStyleKind.Dotted];
    public IReadOnlyList<LineEndingKind> LineEndingOptions { get; } = [LineEndingKind.None, LineEndingKind.ClosedArrow, LineEndingKind.OpenArrow, LineEndingKind.Diamond, LineEndingKind.Circle, LineEndingKind.Butt];
    public IReadOnlyList<string> StatusOptions { get; } = ["None", "Accepted", "Rejected", "Cancelled", "Completed"];

    public event Action<int>? ScrollToPageRequested;
    public event Action<AnnotationItemViewModel>? NavigateToMarkupRequested;
    public event Func<(double Width, double Height)>? ViewportSizeRequested;
    public event Action? OverlayInvalidated;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOpenDocument))]
    [NotifyPropertyChangedFor(nameof(StatusPageText))]
    [NotifyPropertyChangedFor(nameof(StatusZoomText))]
    [NotifyPropertyChangedFor(nameof(StatusDimensionsText))]
    [NotifyPropertyChangedFor(nameof(StatusDocumentInfo))]
    [NotifyPropertyChangedFor(nameof(SelectedAnnotation))]
    [NotifyCanExecuteChangedFor(nameof(CloseActiveTabCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveDocumentCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveDocumentAsCommand))]
    [NotifyCanExecuteChangedFor(nameof(FlattenDocumentCommand))]
    [NotifyCanExecuteChangedFor(nameof(PrintDocumentCommand))]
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
    [NotifyCanExecuteChangedFor(nameof(UndoCommand))]
    [NotifyCanExecuteChangedFor(nameof(RedoCommand))]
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
    [NotifyPropertyChangedFor(nameof(IsTextToolbarVisible))]
    [NotifyPropertyChangedFor(nameof(IsShapeToolbarVisible))]
    [NotifyPropertyChangedFor(nameof(IsFormatPainterActive))]
    private string _activeCursorTool = "Select";

    [ObservableProperty]
    private AnnotationStyle _activeStyle = new();

    [ObservableProperty]
    private AnnotationSubtype? _activeToolSubtype;

    [ObservableProperty]
    private ToolChestPresetModel? _activePreset;

    [ObservableProperty]
    private string _statusMessage = "Ready — Open a PDF via File > Open or Ctrl+O";

    [ObservableProperty]
    private double _calibrationPdfDistance;

    [ObservableProperty]
    private double _calibrationWorldDistance;

    [ObservableProperty]
    private MeasurementUnit _calibrationUnit = MeasurementUnit.Feet;

    [ObservableProperty]
    private int _measurementPrecision = 2;

    [ObservableProperty]
    private bool _measurementSeparateYScale;

    [ObservableProperty]
    private double _measurementScaleX = 1;

    [ObservableProperty]
    private double _measurementScaleY = 1;

    [ObservableProperty]
    private string _measurementPreset = "Custom";

    [ObservableProperty]
    private string _measurementSubject = string.Empty;

    [ObservableProperty]
    private string _measurementLabel = string.Empty;

    [ObservableProperty]
    private bool _isCalibratingMeasurement;

    [RelayCommand]
    private void StartPageCalibration()
    {
        if (SelectedTab is null)
        {
            StatusMessage = "Open a PDF before calibrating.";
            return;
        }
        if (CalibrationWorldDistance <= 0)
        {
            StatusMessage = "Enter a known real-world distance before selecting two points.";
            return;
        }
        IsCalibratingMeasurement = true;
        StatusMessage = "Select the first calibration point.";
    }

    public IReadOnlyList<MeasurementUnit> MeasurementUnits { get; } =
        Enum.GetValues<MeasurementUnit>();

    [RelayCommand]
    private void ApplyPageMeasurementCalibration()
    {
        if (SelectedTab is null)
        {
            StatusMessage = "Open a PDF before setting page calibration.";
            return;
        }
        if (CalibrationPdfDistance <= 0 || CalibrationWorldDistance <= 0)
        {
            StatusMessage = "Calibration requires positive PDF and real-world distances.";
            return;
        }
        var pageIndex = SelectedTab.CurrentPage - 1;
        var existing = SelectedTab.PageMeasurementCalibrations.FirstOrDefault(c => c.PageIndex == pageIndex);
        if (existing is null)
        {
            SelectedTab.PageMeasurementCalibrations.Add(new PageMeasurementCalibration
            {
                PageIndex = pageIndex,
                ReferencePdfDistance = CalibrationPdfDistance,
                KnownWorldDistance = CalibrationWorldDistance,
                Unit = CalibrationUnit,
                Precision = MeasurementPrecision
            });
        }
        else
        {
            existing.ReferencePdfDistance = CalibrationPdfDistance;
            existing.KnownWorldDistance = CalibrationWorldDistance;
            existing.Unit = CalibrationUnit;
            existing.Precision = MeasurementPrecision;
        }
        SelectedTab.IsModified = true;
        StatusMessage = $"Page {SelectedTab.CurrentPage} calibrated.";
    }

    public PageMeasurementCalibration? GetPageMeasurementCalibration(int pageIndex)
        => SelectedTab?.PageMeasurementCalibrations.FirstOrDefault(c => c.PageIndex == pageIndex);

    public bool HasOpenDocument => SelectedTab is not null;
    public AnnotationItemViewModel? SelectedAnnotation => SelectedTab?.SelectedAnnotations.FirstOrDefault();
    public bool IsFormatPainterActive => ActiveCursorTool == "FormatPainter";

    public bool IsTextToolbarVisible
    {
        get
        {
            if (SelectedAnnotation is not null)
                return AnnotationModel.IsTextBoxLike(SelectedAnnotation.Subtype);
            return ActiveToolSubtype is not null && AnnotationModel.IsTextBoxLike(ActiveToolSubtype.Value);
        }
    }

    public bool IsShapeToolbarVisible
    {
        get
        {
            if (SelectedAnnotation is not null)
                return !AnnotationModel.IsTextBoxLike(SelectedAnnotation.Subtype);
            return ActiveToolSubtype is not null && !AnnotationModel.IsTextBoxLike(ActiveToolSubtype.Value);
        }
    }

    public string StatusPageText => SelectedTab?.PageStatusText ?? "No Document";
    public string StatusZoomText => SelectedTab?.ZoomText ?? "—";
    public string StatusDimensionsText => SelectedTab?.CurrentPageDimensionsText ?? "—";
    public string StatusDocumentInfo => SelectedTab is null
        ? "No PDF loaded"
        : $"{SelectedTab.FileName}  |  {SelectedTab.FileSizeDisplay}  |  {SelectedTab.RotationText}";

    public Task InitializeAsync() => ToolChest.LoadAsync();

    partial void OnSelectedTabChanged(DocumentTabViewModel? oldValue, DocumentTabViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnSelectedTabPropertyChanged;
            oldValue.AnnotationsChanged -= OnSelectedTabAnnotationsChanged;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnSelectedTabPropertyChanged;
            newValue.AnnotationsChanged += OnSelectedTabAnnotationsChanged;
        }

        MarkupsList.AttachDocument(newValue);
        SearchPanel.AttachDocument(newValue);
        SyncDynamicPropertiesFromSelection();
        OverlayInvalidated?.Invoke();
    }

    private void OnSelectedTabPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        OnPropertyChanged(nameof(StatusPageText));
        OnPropertyChanged(nameof(StatusZoomText));
        OnPropertyChanged(nameof(StatusDimensionsText));
        OnPropertyChanged(nameof(StatusDocumentInfo));
    }

    private void OnSelectedTabAnnotationsChanged()
    {
        OnPropertyChanged(nameof(SelectedAnnotation));
        OnPropertyChanged(nameof(IsTextToolbarVisible));
        OnPropertyChanged(nameof(IsShapeToolbarVisible));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        SyncDynamicPropertiesFromSelection();
        MarkupsList.SyncSelectionFromCanvas(SelectedAnnotation);
        MarkupsList.RefreshFilter();
        OverlayInvalidated?.Invoke();
    }

    public void SyncDynamicPropertiesFromSelection()
    {
        if (SelectedAnnotation is not null)
        {
            ActiveStyle = SelectedAnnotation.Model.Style.Clone();
        }
        OnPropertyChanged(nameof(SelectedAnnotation));
        OnPropertyChanged(nameof(IsTextToolbarVisible));
        OnPropertyChanged(nameof(IsShapeToolbarVisible));
    }

    public void ApplyActiveStyleToSelection()
    {
        if (SelectedTab is null || SelectedTab.SelectedAnnotations.Count == 0) return;

        foreach (var item in SelectedTab.SelectedAnnotations)
        {
            if (SelectedTab.IsAnnotationEffectivelyLocked(item)) continue;
            var oldStyle = item.Model.Style.Clone();
            item.Model.IsAppearanceDirty = true;
            SelectedTab.UndoRedo.Execute(new UpdateAnnotationStyleCommand(item.Model, oldStyle, ActiveStyle.Clone()));
            item.NotifyAllChanged();
        }

        _ = SelectedTab.SuppressAndInvalidatePagesAsync(SelectedTab.SelectedAnnotations);
        MarkupsList.RefreshFilter();
        OverlayInvalidated?.Invoke();
    }

    public void CommitTextPropertyEdit(AnnotationTextField field, string oldValue, string newValue)
    {
        var annotation = SelectedAnnotation;
        if (SelectedTab is null || annotation is null || string.Equals(oldValue, newValue, StringComparison.Ordinal)) return;
        SelectedTab.UndoRedo.Execute(new UpdateAnnotationTextCommand(annotation.Model, field, oldValue, newValue));
        annotation.NotifyAllChanged();
        SelectedTab.IsModified = true;
        MarkupsList.RefreshFilter();
        OverlayInvalidated?.Invoke();
    }

    private void OnToolChestPresetActivated(ToolChestPresetModel preset)
    {
        if (ToolChest.IsPropertiesMode && SelectedTab is not null && SelectedTab.SelectedAnnotations.Count > 0)
        {
            ActiveStyle = preset.Style.Clone();
            ApplyActiveStyleToSelection();
            StatusMessage = $"Applied preset '{preset.Name}' properties to selection.";
            return;
        }

        ActivePreset = preset;
        ActiveToolSubtype = preset.Subtype;
        ActiveCursorTool = preset.Subtype.ToString();
        ActiveStyle = preset.Style.Clone();
        OnPropertyChanged(nameof(IsTextToolbarVisible));
        OnPropertyChanged(nameof(IsShapeToolbarVisible));
        StatusMessage = $"Tool Chest preset active: {preset.Name} ({preset.Subtype})";
    }

    public void HandleCanvasClickForFormatPainter(AnnotationItemViewModel target)
    {
        if (_formatPainterStyle is null || SelectedTab is null || SelectedTab.IsAnnotationEffectivelyLocked(target)) return;
        var oldStyle = target.Model.Style.Clone();
        target.Model.IsAppearanceDirty = true;
        SelectedTab.UndoRedo.Execute(new UpdateAnnotationStyleCommand(target.Model, oldStyle, _formatPainterStyle.Clone()));
        target.NotifyAllChanged();
        _ = SelectedTab.SuppressAndInvalidatePagesAsync([target]);
        _formatPainterStyle = null;
        SetCursorTool("Select");
        StatusMessage = $"Format Painter applied to {target.Subject}.";
        OverlayInvalidated?.Invoke();
    }

    [RelayCommand]
    private void ToggleFormatPainter()
    {
        if (SelectedAnnotation is null)
        {
            StatusMessage = "Select a markup first to copy its style with Format Painter.";
            return;
        }
        _formatPainterStyle = SelectedAnnotation.Model.Style.Clone();
        ActiveToolSubtype = null;
        ActiveCursorTool = "FormatPainter";
        StatusMessage = "Format Painter active — click another markup to apply style.";
    }

    [RelayCommand]
    private void SelectAnnotationTool(AnnotationSubtype subtype)
    {
        ActivePreset = null;
        ActiveToolSubtype = subtype;
        ActiveCursorTool = subtype.ToString();

        // Set sensible defaults for Highlight vs Shapes vs Text
        if (subtype == AnnotationSubtype.Highlight)
        {
            ActiveStyle = new AnnotationStyle { StrokeColorHex = "#FDD835", FillColorHex = "#FDD835", Opacity = 0.45, LineWidth = 1.0 };
        }
        else if (subtype == AnnotationSubtype.Arrow)
        {
            ActiveStyle = new AnnotationStyle { StrokeColorHex = "#E53935", FillColorHex = "#00000000", Opacity = 1.0, LineWidth = 2.0, EndEnding = LineEndingKind.ClosedArrow };
        }
        else if (AnnotationModel.IsTextBoxLike(subtype))
        {
            ActiveStyle = new AnnotationStyle
            {
                StrokeColorHex = subtype == AnnotationSubtype.Typewriter ? "#00000000" : "#1E88E5",
                FillColorHex = subtype == AnnotationSubtype.Note ? "#FFF59D" : (subtype == AnnotationSubtype.Typewriter ? "#00000000" : "#FFFFFF"),
                TextColorHex = "#1B1F24",
                FontSize = 12.0,
                LineWidth = 1.5
            };
        }
        else
        {
            ActiveStyle = new AnnotationStyle { StrokeColorHex = "#E53935", FillColorHex = "#00000000", Opacity = 1.0, LineWidth = 2.0 };
        }

        OnPropertyChanged(nameof(IsTextToolbarVisible));
        OnPropertyChanged(nameof(IsShapeToolbarVisible));
        StatusMessage = $"Markup Tool: {subtype}";
    }

    [RelayCommand]
    private async Task OpenDocumentAsync()
    {
        var path = _fileDialogService.ShowOpenPdfDialog();
        if (!string.IsNullOrWhiteSpace(path))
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
                    StatusMessage = $"Opened '{tabVm.FileName}' ({tabVm.TotalPages} pages, {tabVm.Annotations.Count} markups, {tabVm.Layers.Count} layers)";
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

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private async Task SaveDocumentAsync()
    {
        if (SelectedTab is null) return;
        await SaveToPathAsync(SelectedTab.FilePath);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private async Task SaveDocumentAsAsync()
    {
        if (SelectedTab is null) return;
        var path = _saveFileDialogService.ShowSaveFileDialog(SelectedTab.FileName, "PDF Documents (*.pdf)|*.pdf", "Save PDF As");
        if (string.IsNullOrWhiteSpace(path)) return;
        await SaveToPathAsync(path);
    }

    private async Task SaveToPathAsync(string targetPath)
    {
        if (SelectedTab is null) return;
        try
        {
            StatusMessage = $"Saving '{Path.GetFileName(targetPath)}'...";
            var annots = SelectedTab.Annotations.Select(a => a.Model).ToList();
            var layers = SelectedTab.Layers.Select(l => l.Model).ToList();
            await _documentService.SaveDocumentAsync(SelectedTab.FilePath, targetPath, annots, layers, SelectedTab.PageMeasurementCalibrations);
            SelectedTab.FilePath = targetPath;
            SelectedTab.IsModified = false;
            StatusMessage = $"Saved '{Path.GetFileName(targetPath)}' ({annots.Count} markups, {layers.Count} layers).";
        }
        catch (Exception ex)
        {
            _log.Error("Save failed.", ex);
            _notifications.ShowError("Save Failed", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private async Task FlattenDocumentAsync()
    {
        if (SelectedTab is null) return;
        var path = _saveFileDialogService.ShowSaveFileDialog(
            $"{Path.GetFileNameWithoutExtension(SelectedTab.FileName)}_flattened.pdf",
            "PDF Documents (*.pdf)|*.pdf",
            "Export Flattened PDF");
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            var tempSrc = Path.Combine(Path.GetTempPath(), $"flat_src_{Guid.NewGuid():N}.pdf");
            try
            {
                var exportBytes = await _persistence.BuildLayerFilteredPdfBytesAsync(
                    SelectedTab.FilePath,
                    password: null,
                    [.. SelectedTab.Annotations.Select(a => a.Model)],
                    [.. SelectedTab.Layers.Select(l => l.Model)],
                    forPrint: false,
                    forExport: true);
                await File.WriteAllBytesAsync(tempSrc, exportBytes);
                await _pdfEngine.FlattenDocumentAsync(tempSrc, path);
            }
            finally
            {
                if (File.Exists(tempSrc)) File.Delete(tempSrc);
            }
            StatusMessage = $"Flattened PDF exported to '{Path.GetFileName(path)}'.";
        }
        catch (Exception ex)
        {
            _log.Error("Flatten failed.", ex);
            _notifications.ShowError("Flatten Failed", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private async Task PrintDocumentAsync()
    {
        if (SelectedTab is null || _printService is null) return;
        try
        {
            var printed = await _printService.PrintDocumentAsync(
                SelectedTab.FilePath,
                SelectedTab.FileName,
                [.. SelectedTab.Annotations.Select(a => a.Model)],
                [.. SelectedTab.Layers.Select(l => l.Model)]);
            if (printed)
                StatusMessage = $"Sent '{SelectedTab.FileName}' to printer.";
        }
        catch (Exception ex)
        {
            _log.Error("Print failed.", ex);
            _notifications.ShowError("Print Failed", ex.Message);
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
            SelectedTab = OpenTabs.Count == 0 ? null : OpenTabs[Math.Min(index, OpenTabs.Count - 1)];
        }

        tab.Dispose();
        StatusMessage = SelectedTab is null ? "All documents closed" : $"Active document: {SelectedTab.FileName}";
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void CloseActiveTab() => CloseTab(SelectedTab);

    private bool CanUndo() => SelectedTab?.UndoRedo.CanUndo == true;
    private bool CanRedo() => SelectedTab?.UndoRedo.CanRedo == true;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo() => SelectedTab?.Undo();

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo() => SelectedTab?.Redo();

    [RelayCommand]
    private void CopySelected()
    {
        if (SelectedTab is null || SelectedTab.SelectedAnnotations.Count == 0) return;
        _clipboard = SelectedTab.SelectedAnnotations.Select(a => a.Model.Clone(newId: true)).ToList();
        StatusMessage = $"Copied {_clipboard.Count} markup(s).";
    }

    [RelayCommand]
    private void Paste() => PasteInternal(offset: 18);

    [RelayCommand]
    private void PasteInPlace() => PasteInternal(offset: 0);

    private void PasteInternal(double offset)
    {
        if (SelectedTab is null || _clipboard.Count == 0) return;
        var targetPage = SelectedTab.CurrentPage - 1;
        foreach (var item in _clipboard)
        {
            var copy = item.Clone(newId: true, targetPageIndex: targetPage, offsetX: offset, offsetY: -offset);
            SelectedTab.AddAnnotation(copy);
        }
        StatusMessage = $"Pasted {_clipboard.Count} markup(s).";
    }

    [RelayCommand]
    private void DeleteSelected() => SelectedTab?.DeleteSelectedAnnotations();

    [RelayCommand]
    private void GroupSelected() => SelectedTab?.GroupSelected();

    [RelayCommand]
    private void UngroupSelected() => SelectedTab?.UngroupSelected();

    [RelayCommand]
    private void ToggleLockSelected() => SelectedTab?.ToggleLockSelected();

    [RelayCommand]
    private async Task AddSelectedToToolChestAsync()
    {
        if (SelectedAnnotation is null) return;
        await ToolChest.AddMarkupAsPresetAsync(SelectedAnnotation.Model);
        StatusMessage = $"Added '{SelectedAnnotation.Subject}' to Tool Chest.";
    }

    [RelayCommand]
    private void CreateLayer()
    {
        if (SelectedTab is null) return;
        var name = _saveFileDialogService.PromptForText("New Layer", "Enter PDF layer (OCG) name:", $"Layer {SelectedTab.Layers.Count + 1}");
        if (string.IsNullOrWhiteSpace(name)) return;
        SelectedTab.AddLayer(name.Trim());
        StatusMessage = $"Created layer '{name.Trim()}'.";
    }

    [RelayCommand]
    private void RenameLayer(LayerItemViewModel? layer)
    {
        if (SelectedTab is null || layer is null) return;
        var name = _saveFileDialogService.PromptForText("Rename Layer", "Enter new layer name:", layer.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        SelectedTab.RenameLayer(layer, name.Trim());
    }

    [RelayCommand]
    private void DeleteLayer(LayerItemViewModel? layer)
    {
        if (SelectedTab is null || layer is null) return;
        SelectedTab.DeleteLayer(layer);
    }

    [RelayCommand]
    private void AssignSelectedToLayer(LayerItemViewModel? layer)
    {
        SelectedTab?.AssignSelectedToLayer(layer);
        StatusMessage = layer is null ? "Cleared layer assignment." : $"Assigned selection to layer '{layer.Name}'.";
    }

    [RelayCommand]
    private void SetActiveMarkupLayer(LayerItemViewModel? layer)
    {
        if (SelectedTab is null) return;
        SelectedTab.ActiveMarkupLayer = ReferenceEquals(SelectedTab.ActiveMarkupLayer, layer) ? null : layer;
        StatusMessage = SelectedTab.ActiveMarkupLayer is null
            ? "Active markup layer cleared (new markups are unlayered)."
            : $"Active markup layer: '{SelectedTab.ActiveMarkupLayer.Name}'.";
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void ZoomIn() { if (SelectedTab is not null) SetZoom(SelectedTab.ZoomPercent * 1.25); }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void ZoomOut() { if (SelectedTab is not null) SetZoom(SelectedTab.ZoomPercent / 1.25); }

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
        var wDip = (swap ? page.Info.HeightPoints : page.Info.WidthPoints) * PdfCoordinateTransform.PointsToDip;
        var hDip = (swap ? page.Info.WidthPoints : page.Info.HeightPoints) * PdfCoordinateTransform.PointsToDip;
        SetZoom(Math.Min((vw - 48) / wDip, (vh - 48) / hDip) * 100.0);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void FitWidth()
    {
        if (SelectedTab is null || ViewportSizeRequested is null) return;
        var (vw, _) = ViewportSizeRequested.Invoke();
        if (vw <= 40) return;
        var page = SelectedTab.Pages[Math.Clamp(SelectedTab.CurrentPage - 1, 0, SelectedTab.Pages.Count - 1)];
        var swap = (SelectedTab.RotationDegrees % 180) != 0;
        var wDip = (swap ? page.Info.HeightPoints : page.Info.WidthPoints) * PdfCoordinateTransform.PointsToDip;
        SetZoom(((vw - 48) / wDip) * 100.0);
    }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void FirstPage() => NavigateToPage(1);

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void PreviousPage() { if (SelectedTab is not null) NavigateToPage(SelectedTab.CurrentPage - 1); }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void NextPage() { if (SelectedTab is not null) NavigateToPage(SelectedTab.CurrentPage + 1); }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void LastPage() { if (SelectedTab is not null) NavigateToPage(SelectedTab.TotalPages); }

    [RelayCommand(CanExecute = nameof(HasOpenDocument))]
    private void GoToPage(string? pageText)
    {
        if (SelectedTab is null) return;
        if (int.TryParse(pageText ?? SelectedTab.PageNumberInput, out var page))
            NavigateToPage(page);
        else
            SelectedTab.PageNumberInput = SelectedTab.CurrentPage.ToString();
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
        ActiveToolSubtype = null;
        ActivePreset = null;
        ActiveCursorTool = toolName;
        StatusMessage = $"Active tool: {toolName}";
    }

    [RelayCommand]
    private void SelectLeftPanel(WorkspacePanelKind kind)
    {
        var match = LeftPanels.FirstOrDefault(p => p.Kind == kind);
        if (match is null) return;

        if (IsLeftPanelVisible && ReferenceEquals(ActiveLeftPanel, match))
            IsLeftPanelVisible = false;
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
        StatusMessage = $"[{featureName}] is scheduled for Stage 4–5 and is not yet available in Milestone 2.";
        _log.Info($"Placeholder command invoked: {featureName}");
    }

    public void Dispose()
    {
        foreach (var tab in OpenTabs) tab.Dispose();
        OpenTabs.Clear();
    }
}
