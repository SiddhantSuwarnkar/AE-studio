using System.Collections.ObjectModel;
using AecPdfStudio.Core.Annotations;
using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// ViewModel representing an open PDF document tab, its pages, thumbnails, annotations, OCG layers, and Undo/Redo state.
/// </summary>
public sealed partial class DocumentTabViewModel : ObservableObject, IDisposable
{
    private CancellationTokenSource _renderCts = new();
    private CancellationTokenSource _thumbnailCts = new();
    private readonly HashSet<(int PageIndex, string Id)> _suppressedPdfAnnots = [];
    private bool _disposed;

    public DocumentTabModel Model { get; }
    public UndoRedoManager UndoRedo { get; } = new();

    public DocumentTabViewModel(DocumentTabModel model)
    {
        Model = model;
        _currentPage = model.CurrentPage;
        _totalPages = model.TotalPages;
        _zoomPercent = model.ZoomPercent;
        _rotationDegrees = model.RotationDegrees;
        _isModified = model.IsModified;

        var pageInfos = model.Pages.Count > 0
            ? model.Pages
            : [new PdfPageInfo(0, 612, 792)];

        foreach (var info in pageInfos)
        {
            var pageVm = new PageViewItemViewModel(info);
            pageVm.UpdateDisplaySize(_zoomPercent, _rotationDegrees);
            Pages.Add(pageVm);

            Thumbnails.Add(new ThumbnailItemViewModel(info)
            {
                IsSelected = info.PageIndex == 0
            });
        }

        foreach (var layer in model.Layers)
        {
            AddLayerViewModel(layer);
        }

        foreach (var annot in model.Annotations)
        {
            Annotations.Add(CreateAnnotationVm(annot));
        }

        foreach (var node in model.ThreeDNodes)
            ThreeDNodes.Add(node);
        foreach (var js in model.JavaScriptEntries)
            JavaScriptEntries.Add(js);

        SyncLayerLockFlags();

        UndoRedo.StateChanged += () =>
        {
            IsModified = true;
            AnnotationsChanged?.Invoke();
        };
    }

    public Guid Id => Model.Id;
    public string FileName => Model.FileName;
    public string FilePath { get => _filePath ?? Model.FilePath; set => _filePath = value; }
    private string? _filePath;
    public long FileSizeBytes => Model.FileSizeBytes;
    public string? Title => Model.Title;
    public string? Author => Model.Author;
    public string? Subject => Model.Subject;
    public string? Creator => Model.Creator;

    public ObservableCollection<PageViewItemViewModel> Pages { get; } = [];
    public ObservableCollection<ThumbnailItemViewModel> Thumbnails { get; } = [];
    public ObservableCollection<AnnotationItemViewModel> Annotations { get; } = [];
    public ObservableCollection<AnnotationItemViewModel> SelectedAnnotations { get; } = [];
    public ObservableCollection<LayerItemViewModel> Layers { get; } = [];
    public ObservableCollection<Pdf3DNodeModel> ThreeDNodes { get; } = [];
    public ObservableCollection<PdfJavaScriptEntry> JavaScriptEntries { get; } = [];
    public IReadOnlyList<string> CustomColumnNames => Model.CustomColumnNames;
    public IReadOnlyList<AnnotationRelationshipModel> Relationships => Model.Relationships;
    public List<PageMeasurementCalibration> PageMeasurementCalibrations => Model.PageMeasurementCalibrations;

    private string GetPageLabel(int pageIndex)
        => pageIndex >= 0 && pageIndex < Model.PageLabels.Count && !string.IsNullOrWhiteSpace(Model.PageLabels[pageIndex])
            ? Model.PageLabels[pageIndex]
            : (pageIndex + 1).ToString();

    private AnnotationItemViewModel CreateAnnotationVm(AnnotationModel m)
    {
        var vm = new AnnotationItemViewModel(m, GetPageLabel(m.PageIndex));
        vm.PropertyEdited += (item, appearanceDirty) =>
        {
            IsModified = true;
            if (appearanceDirty && item.Model.HasPdfAppearance)
                _ = SuppressAndInvalidatePagesAsync([item]);
            AnnotationsChanged?.Invoke();
        };
        return vm;
    }

    public event Action? AnnotationsChanged;

    [ObservableProperty]
    private LayerItemViewModel? _activeMarkupLayer;

    [ObservableProperty]
    private int _layerRenderVersion;

    partial void OnActiveMarkupLayerChanged(LayerItemViewModel? oldValue, LayerItemViewModel? newValue)
    {
        if (oldValue is not null) oldValue.IsActiveMarkupLayer = false;
        if (newValue is not null) newValue.IsActiveMarkupLayer = true;
    }

    public bool IsAnnotationEffectivelyLocked(AnnotationItemViewModel item)
        => item.IsLocked || (!string.IsNullOrEmpty(item.LayerId) && Layers.Any(l => l.Id == item.LayerId && l.IsLocked));

    private void SyncLayerLockFlags()
    {
        var lockedIds = Layers.Where(l => l.IsLocked).Select(l => l.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var a in Annotations)
        {
            a.IsLayerLocked = !string.IsNullOrEmpty(a.LayerId) && lockedIds.Contains(a.LayerId);
        }
    }

    public string FileSizeDisplay => FileSizeBytes switch
    {
        < 1024 => $"{FileSizeBytes} B",
        < 1024 * 1024 => $"{FileSizeBytes / 1024.0:F1} KB",
        _ => $"{FileSizeBytes / (1024.0 * 1024.0):F2} MB"
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageStatusText))]
    [NotifyPropertyChangedFor(nameof(CurrentPageDimensionsText))]
    private int _currentPage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageStatusText))]
    private int _totalPages;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ZoomText))]
    private double _zoomPercent;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RotationText))]
    private int _rotationDegrees;

    [ObservableProperty]
    private bool _isModified;

    [ObservableProperty]
    private bool _isRendering;

    [ObservableProperty]
    private string _pageNumberInput = "1";

    public string TabHeaderText => IsModified ? $"{FileName}*" : FileName;
    public string PageStatusText => $"Page {CurrentPage} of {TotalPages}";
    public string ZoomText => $"{ZoomPercent:F0}%";
    public string RotationText => $"{RotationDegrees}°";

    public string CurrentPageDimensionsText
    {
        get
        {
            var idx = Math.Clamp(CurrentPage - 1, 0, Pages.Count - 1);
            return Pages.Count > 0 ? Pages[idx].Info.DimensionsDisplay : "—";
        }
    }

    partial void OnIsModifiedChanged(bool value)
    {
        Model.IsModified = value;
        OnPropertyChanged(nameof(TabHeaderText));
    }

    partial void OnCurrentPageChanged(int value)
    {
        Model.CurrentPage = value;
        PageNumberInput = value.ToString();
        for (var i = 0; i < Thumbnails.Count; i++)
        {
            Thumbnails[i].IsSelected = i == value - 1;
        }
    }

    partial void OnTotalPagesChanged(int value) => Model.TotalPages = value;

    partial void OnZoomPercentChanged(double value)
    {
        Model.ZoomPercent = value;
        UpdateAllPageDisplaySizes();
    }

    partial void OnRotationDegreesChanged(int value)
    {
        Model.RotationDegrees = value;
        UpdateAllPageDisplaySizes();
    }

    public void UpdateAllPageDisplaySizes()
    {
        foreach (var page in Pages)
        {
            page.UpdateDisplaySize(ZoomPercent, RotationDegrees);
        }
    }

    public void AddAnnotation(AnnotationModel model)
    {
        var backing = Model.Annotations;
        var cmd = new AddAnnotationCommand(backing, model);
        UndoRedo.Execute(cmd);
        var vm = CreateAnnotationVm(model);
        Annotations.Add(vm);
        SyncLayerLockFlags();
        SelectSingleAnnotation(vm);
        AnnotationsChanged?.Invoke();
    }

    public void DeleteSelectedAnnotations()
    {
        var unlocked = SelectedAnnotations.Where(a => !IsAnnotationEffectivelyLocked(a)).ToList();
        if (unlocked.Count == 0) return;

        var hadPdfAp = unlocked.Where(a => a.Model.HasPdfAppearance).ToList();
        var models = unlocked.Select(a => a.Model).ToList();
        UndoRedo.Execute(new RemoveAnnotationsCommand(Model.Annotations, models));

        foreach (var item in unlocked)
        {
            item.Model.IsAppearanceDirty = true;
            Annotations.Remove(item);
            SelectedAnnotations.Remove(item);
        }

        if (hadPdfAp.Count > 0 && Model.Session is not null)
        {
            _ = SuppressAndInvalidatePagesAsync(hadPdfAp);
        }
        AnnotationsChanged?.Invoke();
    }

    public async Task SuppressAndInvalidatePagesAsync(IEnumerable<AnnotationItemViewModel> items)
    {
        if (_disposed || Model.Session is null) return;
        var pages = new HashSet<int>();
        foreach (var item in items)
        {
            if (item.Model.HasPdfAppearance)
            {
                _suppressedPdfAnnots.Add((item.PageIndex, item.Id));
                await Model.Session.SuppressAnnotationInRenderAsync(item.PageIndex, item.Id);
                pages.Add(item.PageIndex);
            }
        }
        foreach (var p in pages)
        {
            if (p >= 0 && p < Pages.Count)
            {
                Pages[p].RenderedBitmap = null;
                Pages[p].RenderedZoom = 0;
            }
        }
        if (pages.Count > 0) LayerRenderVersion++;
    }

    public void SyncAnnotationsFromModel()
    {
        var existingById = Annotations.ToDictionary(a => a.Id);
        Annotations.Clear();
        foreach (var m in Model.Annotations)
        {
            Annotations.Add(existingById.TryGetValue(m.Id, out var vm) ? vm : CreateAnnotationVm(m));
        }

        foreach (var vm in Annotations) vm.NotifyAllChanged();
        SyncLayerLockFlags();
        SelectedAnnotations.Clear();
        foreach (var vm in Annotations.Where(a => a.IsSelected))
        {
            SelectedAnnotations.Add(vm);
        }
        AnnotationsChanged?.Invoke();
    }

    public void SelectSingleAnnotation(AnnotationItemViewModel? item, bool includeGroup = true)
    {
        foreach (var a in Annotations) a.IsSelected = false;
        SelectedAnnotations.Clear();

        if (item is null)
        {
            AnnotationsChanged?.Invoke();
            return;
        }

        if (includeGroup && !string.IsNullOrEmpty(item.GroupId))
        {
            foreach (var member in Annotations.Where(a => a.GroupId == item.GroupId))
            {
                member.IsSelected = true;
                SelectedAnnotations.Add(member);
            }
        }
        else
        {
            item.IsSelected = true;
            SelectedAnnotations.Add(item);
        }

        AnnotationsChanged?.Invoke();
    }

    public void ToggleAnnotationSelection(AnnotationItemViewModel item)
    {
        if (item.IsSelected)
        {
            item.IsSelected = false;
            SelectedAnnotations.Remove(item);
        }
        else
        {
            item.IsSelected = true;
            SelectedAnnotations.Add(item);
        }
        AnnotationsChanged?.Invoke();
    }

    public void ClearSelection() => SelectSingleAnnotation(null);

    public void GroupSelected()
    {
        if (SelectedAnnotations.Count < 2) return;
        if (SelectedAnnotations.Any(IsAnnotationEffectivelyLocked)) return;
        var gid = Guid.NewGuid().ToString("N");
        UndoRedo.Execute(new GroupAnnotationsCommand([.. SelectedAnnotations.Select(a => a.Model)], gid));
        foreach (var a in SelectedAnnotations) a.NotifyAllChanged();
        AnnotationsChanged?.Invoke();
    }

    public void UngroupSelected()
    {
        if (SelectedAnnotations.Count == 0) return;
        if (SelectedAnnotations.Any(IsAnnotationEffectivelyLocked)) return;
        UndoRedo.Execute(new UngroupAnnotationsCommand([.. SelectedAnnotations.Select(a => a.Model)]));
        foreach (var a in SelectedAnnotations) a.NotifyAllChanged();
        AnnotationsChanged?.Invoke();
    }

    public void ToggleLockSelected()
    {
        if (SelectedAnnotations.Count == 0) return;
        var editable = SelectedAnnotations.Where(a => !a.IsLayerLocked).ToList();
        if (editable.Count == 0) return;
        var newLock = !editable.All(a => a.IsLocked);
        foreach (var a in editable) a.IsLocked = newLock;
        IsModified = true;
        AnnotationsChanged?.Invoke();
    }

    public void Undo()
    {
        if (!UndoRedo.CanUndo) return;
        UndoRedo.Undo();
        SyncAnnotationsFromModel();
    }

    public void Redo()
    {
        if (!UndoRedo.CanRedo) return;
        UndoRedo.Redo();
        SyncAnnotationsFromModel();
    }

    public LayerItemViewModel AddLayer(string name)
    {
        var layer = new PdfLayerModel { Name = name };
        Model.Layers.Add(layer);
        var vm = AddLayerViewModel(layer);
        IsModified = true;
        return vm;
    }

    public void RenameLayer(LayerItemViewModel layer, string newName)
    {
        layer.Name = newName;
        foreach (var a in Annotations.Where(a => a.LayerId == layer.Id))
        {
            a.Model.LayerName = newName;
            a.NotifyAllChanged();
        }
        IsModified = true;
        AnnotationsChanged?.Invoke();
    }

    public void DeleteLayer(LayerItemViewModel layer)
    {
        if (ReferenceEquals(ActiveMarkupLayer, layer)) ActiveMarkupLayer = null;
        Model.Layers.Remove(layer.Model);
        Layers.Remove(layer);
        foreach (var a in Annotations.Where(a => a.LayerId == layer.Id))
        {
            a.Model.LayerId = null;
            a.Model.LayerName = string.Empty;
            a.IsVisible = true;
            a.NotifyAllChanged();
        }
        SyncLayerLockFlags();
        IsModified = true;
        _ = RefreshPdfLayerVisibilityAsync();
        AnnotationsChanged?.Invoke();
    }

    public void AssignSelectedToLayer(LayerItemViewModel? layer)
    {
        foreach (var a in SelectedAnnotations)
        {
            if (IsAnnotationEffectivelyLocked(a)) continue;
            a.Model.LayerId = layer?.Id;
            a.Model.LayerName = layer?.Name ?? string.Empty;
            a.IsVisible = layer?.IsVisible ?? true;
            a.NotifyAllChanged();
        }
        SyncLayerLockFlags();
        IsModified = true;
        AnnotationsChanged?.Invoke();
    }

    private LayerItemViewModel AddLayerViewModel(PdfLayerModel model)
    {
        var vm = new LayerItemViewModel(model);
        vm.VisibilityChanged += OnLayerVisibilityChanged;
        vm.LockChanged += OnLayerLockChanged;
        vm.PrintOrExportChanged += _ => IsModified = true;
        Layers.Add(vm);
        return vm;
    }

    private void OnLayerLockChanged(LayerItemViewModel layer)
    {
        SyncLayerLockFlags();
        IsModified = true;
        AnnotationsChanged?.Invoke();
    }

    private void OnLayerVisibilityChanged(LayerItemViewModel layer)
    {
        foreach (var a in Annotations.Where(a => a.LayerId == layer.Id))
        {
            a.IsVisible = layer.IsVisible;
        }
        IsModified = true;
        AnnotationsChanged?.Invoke();
        _ = RefreshPdfLayerVisibilityAsync();
    }

    public async Task RefreshPdfLayerVisibilityAsync()
    {
        if (_disposed || Model.Session is null) return;
        CancelPendingRenders();
        await Model.Session.ApplyLayerVisibilityAsync(Model.Layers);

        // PDFium evaluates /OC on page content streams, but does not evaluate /OC on /Annots.
        // Sync FPDF_ANNOT_FLAG_HIDDEN in a single batch for every annotation with a native /AP stream.
        var hiddenLayerIds = Model.Layers.Where(l => !l.IsVisible).Select(l => l.Id).ToHashSet(StringComparer.Ordinal);
        var batch = new Dictionary<(int PageIndex, string AnnotationId), bool>();
        foreach (var annot in Annotations)
        {
            if (!annot.Model.HasPdfAppearance) continue;
            var shouldHide = _suppressedPdfAnnots.Contains((annot.PageIndex, annot.Id)) ||
                             (!string.IsNullOrEmpty(annot.LayerId) && hiddenLayerIds.Contains(annot.LayerId));
            batch[(annot.PageIndex, annot.Id)] = shouldHide;
        }
        foreach (var key in _suppressedPdfAnnots)
        {
            batch[key] = true;
        }
        await Model.Session.SetAnnotationsHiddenInRenderBatchAsync(batch);

        foreach (var page in Pages)
        {
            page.RenderedBitmap = null;
            page.RenderedZoom = 0;
        }
        foreach (var thumb in Thumbnails)
        {
            thumb.ThumbnailBitmap = null;
        }
        LayerRenderVersion++;
    }

    public void CancelPendingRenders()
    {
        var old = Interlocked.Exchange(ref _renderCts, new CancellationTokenSource());
        old.Cancel();
        old.Dispose();
    }

    public async Task RenderPageIfNeededAsync(int pageIndex, double dpiScale = 1.0)
    {
        if (_disposed || Model.Session is null) return;
        if (pageIndex < 0 || pageIndex >= Pages.Count) return;

        var pageVm = Pages[pageIndex];
        var targetZoom = ZoomPercent;
        var targetRot = RotationDegrees;

        if (pageVm.RenderedBitmap is not null &&
            Math.Abs(pageVm.RenderedZoom - targetZoom) < 0.01 &&
            pageVm.RenderedRotation == targetRot)
        {
            return;
        }

        var token = _renderCts.Token;
        pageVm.IsLoading = true;
        IsRendering = true;

        try
        {
            var pxW = Math.Clamp((int)Math.Round(pageVm.DisplayWidth * dpiScale), 1, 8192);
            var pxH = Math.Clamp((int)Math.Round(pageVm.DisplayHeight * dpiScale), 1, 8192);
            var rotSteps = ((targetRot / 90) % 4 + 4) % 4;

            var bmp = await Model.Session.RenderPageAsync(pageIndex, pxW, pxH, rotSteps, token, renderAnnotations: true);
            if (!token.IsCancellationRequested && !_disposed)
            {
                pageVm.RenderedBitmap = bmp;
                pageVm.RenderedZoom = targetZoom;
                pageVm.RenderedRotation = targetRot;
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            pageVm.IsLoading = false;
            IsRendering = Pages.Any(p => p.IsLoading);
        }
    }

    public void EvictDistantPageBitmaps(int centerPageIndex, int keepRadius = 2)
    {
        for (var i = 0; i < Pages.Count; i++)
        {
            if (Math.Abs(i - centerPageIndex) > keepRadius && Pages[i].RenderedBitmap is not null)
            {
                Pages[i].RenderedBitmap = null;
                Pages[i].RenderedZoom = 0;
            }
        }
    }

    public async Task RenderThumbnailIfNeededAsync(int pageIndex)
    {
        if (_disposed || Model.Session is null) return;
        if (pageIndex < 0 || pageIndex >= Thumbnails.Count) return;

        var thumb = Thumbnails[pageIndex];
        if (thumb.ThumbnailBitmap is not null || thumb.IsLoading) return;

        var token = _thumbnailCts.Token;
        thumb.IsLoading = true;
        try
        {
            const int maxSide = 140;
            var wPt = thumb.Info.WidthPoints;
            var hPt = thumb.Info.HeightPoints;
            var scale = Math.Min(maxSide / wPt, maxSide / hPt);
            var wPx = Math.Max(1, (int)Math.Round(wPt * scale));
            var hPx = Math.Max(1, (int)Math.Round(hPt * scale));

            var bmp = await Model.Session.RenderPageAsync(pageIndex, wPx, hPx, 0, token, renderAnnotations: true);
            if (!token.IsCancellationRequested && !_disposed)
            {
                thumb.ThumbnailBitmap = bmp;
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            thumb.IsLoading = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        _renderCts.Cancel();
        _renderCts.Dispose();
        _thumbnailCts.Cancel();
        _thumbnailCts.Dispose();
        Model.Dispose();
    }
}
