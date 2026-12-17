using AecPdfStudio.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AecPdfStudio.ViewModels;

/// <summary>
/// ViewModel representing an open PDF document tab and its Stage 1 viewport state.
/// </summary>
public sealed partial class DocumentTabViewModel : ObservableObject
{
    public DocumentTabModel Model { get; }

    public DocumentTabViewModel(DocumentTabModel model)
    {
        Model = model;
        _currentPage = model.CurrentPage;
        _totalPages = model.TotalPages;
        _zoomPercent = model.ZoomPercent;
        _rotationDegrees = model.RotationDegrees;
    }

    public Guid Id => Model.Id;
    public string FileName => Model.FileName;
    public string FilePath => Model.FilePath;
    public long FileSizeBytes => Model.FileSizeBytes;

    public string FileSizeDisplay => FileSizeBytes switch
    {
        < 1024 => $"{FileSizeBytes} B",
        < 1024 * 1024 => $"{FileSizeBytes / 1024.0:F1} KB",
        _ => $"{FileSizeBytes / (1024.0 * 1024.0):F2} MB"
    };

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageStatusText))]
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

    public string PageStatusText => $"Page {CurrentPage} of {TotalPages}";
    public string ZoomText => $"{ZoomPercent:F0}%";
    public string RotationText => $"{RotationDegrees}°";

    partial void OnCurrentPageChanged(int value) => Model.CurrentPage = value;
    partial void OnTotalPagesChanged(int value) => Model.TotalPages = value;
    partial void OnZoomPercentChanged(double value) => Model.ZoomPercent = value;
    partial void OnRotationDegreesChanged(int value) => Model.RotationDegrees = value;
}
