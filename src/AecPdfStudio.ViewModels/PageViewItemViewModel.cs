using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// Represents a single page slot in the document viewport with computed DIP dimensions and lazy bitmap.
/// </summary>
public sealed partial class PageViewItemViewModel : ObservableObject
{
    public PageViewItemViewModel(PdfPageInfo info)
    {
        Info = info;
    }

    public PdfPageInfo Info { get; }
    public int PageIndex => Info.PageIndex;
    public int PageNumber => Info.PageIndex + 1;

    [ObservableProperty]
    private double _displayWidth;

    [ObservableProperty]
    private double _displayHeight;

    [ObservableProperty]
    private RenderedPageBitmap? _renderedBitmap;

    [ObservableProperty]
    private bool _isLoading;

    public double RenderedZoom { get; set; }
    public int RenderedRotation { get; set; }

    public void UpdateDisplaySize(double zoomPercent, int rotationDegrees)
    {
        // PDF points are 1/72 inch; WPF DIPs are 1/96 inch -> scale factor 96/72 = 4/3.
        const double pointsToDip = 96.0 / 72.0;
        var scale = (zoomPercent / 100.0) * pointsToDip;
        var swap = (rotationDegrees % 180) != 0;
        var wPt = swap ? Info.HeightPoints : Info.WidthPoints;
        var hPt = swap ? Info.WidthPoints : Info.HeightPoints;

        DisplayWidth = Math.Max(1.0, Math.Round(wPt * scale));
        DisplayHeight = Math.Max(1.0, Math.Round(hPt * scale));
    }
}
