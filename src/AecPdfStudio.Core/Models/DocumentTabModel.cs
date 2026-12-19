namespace AecPdfStudio.Core.Models;

using AecPdfStudio.Core.Services;

/// <summary>
/// Represents metadata, PDFium session, and viewport state for an open PDF document tab.
/// </summary>
public sealed class DocumentTabModel : IDisposable
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string FileName { get; init; }
    public required string FilePath { get; init; }
    public long FileSizeBytes { get; init; }
    public DateTimeOffset OpenedUtc { get; init; } = DateTimeOffset.UtcNow;
    public int CurrentPage { get; set; } = 1;
    public int TotalPages { get; set; } = 1;
    public double ZoomPercent { get; set; } = 100.0;
    public int RotationDegrees { get; set; }
    public bool IsModified { get; set; }

    public IReadOnlyList<PdfPageInfo> Pages { get; init; } = [];
    public IReadOnlyList<string> PageLabels { get; init; } = [];
    public List<AnnotationModel> Annotations { get; init; } = [];
    public List<PdfLayerModel> Layers { get; init; } = [];
    public List<Pdf3DNodeModel> ThreeDNodes { get; init; } = [];
    public List<PdfJavaScriptEntry> JavaScriptEntries { get; init; } = [];
    public IReadOnlyList<string> CustomColumnNames { get; init; } = [];
    public IReadOnlyList<AnnotationRelationshipModel> Relationships { get; init; } = [];
    public List<PageMeasurementCalibration> PageMeasurementCalibrations { get; init; } = [];
    public string? Title { get; init; }
    public string? Author { get; init; }
    public string? Subject { get; init; }
    public string? Creator { get; init; }
    public IPdfDocumentSession? Session { get; init; }

    public void Dispose() => Session?.Dispose();
}
