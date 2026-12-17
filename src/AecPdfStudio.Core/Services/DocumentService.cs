using System.Text;
using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

/// <summary>
/// Stage 1 document service: validates PDF file header/metadata on disk without invoking PDFium rendering yet.
/// </summary>
public sealed class DocumentService : IDocumentService
{
    private readonly IWorkspaceLogService _log;

    public DocumentService(IWorkspaceLogService log)
    {
        _log = log;
    }

    public async Task<DocumentTabModel> OpenDocumentAsync(string filePath, CancellationToken cancellationToken = default)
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

        // Verify %PDF- header asynchronously without loading the entire file into memory.
        var headerBuffer = new byte[5];
        await using (var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 4096, useAsync: true))
        {
            var bytesRead = await stream.ReadAsync(headerBuffer.AsMemory(0, 5), cancellationToken);
            var header = Encoding.ASCII.GetString(headerBuffer, 0, bytesRead);
            if (!header.StartsWith("%PDF-", StringComparison.Ordinal))
            {
                throw new InvalidDataException($"File '{fileInfo.Name}' does not have a valid %PDF- header.");
            }
        }

        _log.Info($"Opened PDF metadata for '{fileInfo.FullName}' ({fileInfo.Length} bytes).");

        return new DocumentTabModel
        {
            FileName = fileInfo.Name,
            FilePath = fileInfo.FullName,
            FileSizeBytes = fileInfo.Length,
            CurrentPage = 1,
            TotalPages = 1, // Placeholder until Stage 2 PDFium page count integration
            ZoomPercent = 100.0
        };
    }
}
