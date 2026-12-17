using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// Represents a page thumbnail preview item in the left Thumbnails panel.
/// </summary>
public sealed partial class ThumbnailItemViewModel : ObservableObject
{
    public ThumbnailItemViewModel(PdfPageInfo info)
    {
        Info = info;
    }

    public PdfPageInfo Info { get; }
    public int PageIndex => Info.PageIndex;
    public int PageNumber => Info.PageIndex + 1;
    public string DimensionsDisplay => Info.DimensionsDisplay;

    [ObservableProperty]
    private bool _isSelected;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private RenderedPageBitmap? _thumbnailBitmap;
}
