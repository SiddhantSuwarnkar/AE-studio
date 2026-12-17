using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

/// <summary>
/// Opens and validates PDF document metadata for Stage 1 document tab management.
/// </summary>
public interface IDocumentService
{
    Task<DocumentTabModel> OpenDocumentAsync(string filePath, CancellationToken cancellationToken = default);
}
