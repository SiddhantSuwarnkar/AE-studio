using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

/// <summary>
/// Prints a PDF document while respecting per-layer AllowPrint OCG permissions.
/// </summary>
public interface IPdfPrintService
{
    Task<bool> PrintDocumentAsync(
        string sourcePath,
        string documentName,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        CancellationToken cancellationToken = default);
}
