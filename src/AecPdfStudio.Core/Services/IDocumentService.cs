using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

public interface IDocumentService
{
    Task<DocumentTabModel> OpenDocumentAsync(
        string filePath,
        string? password = null,
        CancellationToken cancellationToken = default);

    Task SaveDocumentAsync(
        string sourcePath,
        string targetPath,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        CancellationToken cancellationToken = default);
}
