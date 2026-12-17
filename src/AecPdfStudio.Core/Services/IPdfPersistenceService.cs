using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

public sealed record PdfLoadedReviewData(
    List<AnnotationModel> Annotations,
    List<PdfLayerModel> Layers);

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

    Task ExportMarkupsCsvAsync(string targetCsvPath, IReadOnlyList<AnnotationModel> annotations, CancellationToken ct = default);

    Task ExportMarkupSummaryPdfAsync(string targetPdfPath, string documentName, IReadOnlyList<AnnotationModel> annotations, CancellationToken ct = default);
}
