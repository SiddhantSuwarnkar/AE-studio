using System.Collections.ObjectModel;
using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// ViewModel representing an open PDF document tab, its pages, thumbnails, and viewport state.
/// </summary>
public sealed partial class DocumentTabViewModel : ObservableObject, IDisposable
{
    private CancellationTokenSource _renderCts = new();
    private CancellationTokenSource _thumbnailCts = new();
    private bool _disposed;

    public DocumentTabModel Model { get; }

    public DocumentTabViewModel(DocumentTabModel model)
    {
        Model = model;
        _currentPage = model.CurrentPage;
        _totalPages = model.TotalPages;
        _zoomPercent = model.ZoomPercent;
        _rotationDegrees = model.RotationDegrees;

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
    }

    public Guid Id => Model.Id;
    public string FileName => Model.FileName;
    public string FilePath => Model.FilePath;
    public long FileSizeBytes => Model.FileSizeBytes;
    public string? Title => Model.Title;
    public string? Author => Model.Author;
    public string? Subject => Model.Subject;
    public string? Creator => Model.Creator;

    public ObservableCollection<PageViewItemViewModel> Pages { get; } = [];
    public ObservableCollection<ThumbnailItemViewModel> Thumbnails { get; } = [];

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
    private bool _isRendering;

    [ObservableProperty]
    private string _pageNumberInput = "1";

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

            var bmp = await Model.Session.RenderPageAsync(pageIndex, pxW, pxH, rotSteps, token);
            if (!token.IsCancellationRequested && !_disposed)
            {
                pageVm.RenderedBitmap = bmp;
                pageVm.RenderedZoom = targetZoom;
                pageVm.RenderedRotation = targetRot;
            }
        }
        catch (OperationCanceledException)
        {
            // Expected when user zooms/pans rapidly.
        }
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

            var bmp = await Model.Session.RenderPageAsync(pageIndex, wPx, hPx, 0, token);
            if (!token.IsCancellationRequested && !_disposed)
            {
                thumb.ThumbnailBitmap = bmp;
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on document close.
        }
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
