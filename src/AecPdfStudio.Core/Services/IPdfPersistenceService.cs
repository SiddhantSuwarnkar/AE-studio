using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

public sealed record PdfLoadedReviewData(
    List<AnnotationModel> Annotations,
    List<PdfLayerModel> Layers,
    IReadOnlyList<string>? PageLabels = null,
    List<Pdf3DNodeModel>? ThreeDNodes = null,
    List<PdfJavaScriptEntry>? JavaScriptEntries = null,
    IReadOnlyList<string>? CustomColumnNames = null,
    IReadOnlyList<AnnotationRelationshipModel>? Relationships = null,
    IReadOnlyList<PageMeasurementCalibration>? PageMeasurementCalibrations = null);

/// <summary>
/// Reads and writes genuine ISO 32000 PDF annotations (/Annots + /AP) and Optional Content Groups (/OCProperties),
/// and exports Markup Summaries (CSV & PDF).
/// </summary>
public interface IPdfPersistenceService
{
    Task<PdfLoadedReviewData> LoadReviewDataAsync(string filePath, string? password = null, CancellationToken ct = default);

    Task SaveReviewDataAsync(
        string sourcePath,
        string targetPath,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        CancellationToken ct = default);

    Task SaveReviewDataAsync(
        string sourcePath,
        string targetPath,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        IReadOnlyList<PageMeasurementCalibration> pageCalibrations,
        CancellationToken ct = default)
        => SaveReviewDataAsync(sourcePath, targetPath, annotations, layers, ct);

    Task ExportMarkupsCsvAsync(string targetCsvPath, IReadOnlyList<AnnotationModel> annotations, CancellationToken ct = default);

    Task ExportMarkupSummaryPdfAsync(string targetPdfPath, string documentName, IReadOnlyList<AnnotationModel> annotations, CancellationToken ct = default);

    Task<byte[]> BuildLayerFilteredPdfBytesAsync(
        string sourcePath,
        string? password,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        bool forPrint,
        bool forExport,
        CancellationToken ct = default);
}
