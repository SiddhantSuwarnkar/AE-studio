using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

/// <summary>
/// Opens PDF documents via the modular IPdfEngineService and populates DocumentTabModel metadata.
/// </summary>
public sealed class DocumentService : IDocumentService
{
    private readonly IPdfEngineService _pdfEngine;
    private readonly IWorkspaceLogService _log;

    public DocumentService(IPdfEngineService pdfEngine, IWorkspaceLogService log)
    {
        _pdfEngine = pdfEngine;
        _log = log;
    }

    public async Task<DocumentTabModel> OpenDocumentAsync(
        string filePath,
        string? password = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("File path cannot be empty.", nameof(filePath));
        }

        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException("The selected PDF file could not be found.", filePath);
        }

        var fileInfo = new FileInfo(filePath);
        var session = await _pdfEngine.OpenDocumentAsync(filePath, password, cancellationToken);

        _log.Info($"Opened PDF '{fileInfo.FullName}' ({fileInfo.Length} bytes, {session.PageCount} pages).");

        return new DocumentTabModel
        {
            FileName = fileInfo.Name,
            FilePath = fileInfo.FullName,
            FileSizeBytes = fileInfo.Length,
            CurrentPage = 1,
            TotalPages = session.PageCount,
            ZoomPercent = 100.0,
            Pages = session.Pages,
            Title = session.Title,
            Author = session.Author,
            Subject = session.Subject,
            Creator = session.Creator,
            Session = session
        };
    }
}
