using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

/// <summary>
/// Coordinates PDFium session opening and PDFsharp annotation/layer persistence.
/// </summary>
public sealed class DocumentService : IDocumentService
{
    private readonly IPdfEngineService _pdfEngine;
    private readonly IPdfPersistenceService _persistence;
    private readonly IWorkspaceLogService _log;

    public DocumentService(
        IPdfEngineService pdfEngine,
        IPdfPersistenceService persistence,
        IWorkspaceLogService log)
    {
        _pdfEngine = pdfEngine;
        _persistence = persistence;
        _log = log;
    }

    public async Task<DocumentTabModel> OpenDocumentAsync(
        string filePath,
        string? password = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("File path cannot be empty.", nameof(filePath));

        if (!File.Exists(filePath))
            throw new FileNotFoundException("The selected PDF file could not be found.", filePath);

        var fileInfo = new FileInfo(filePath);
        var session = await _pdfEngine.OpenDocumentAsync(filePath, password, cancellationToken);

        PdfLoadedReviewData reviewData;
        try
        {
            reviewData = await _persistence.LoadReviewDataAsync(filePath, password, cancellationToken);
        }
        catch (Exception ex)
        {
            _log.Warning($"Could not parse existing annotations/layers from '{fileInfo.Name}': {ex.Message}");
            reviewData = new PdfLoadedReviewData([], []);
        }

        _log.Info($"Opened PDF '{fileInfo.FullName}' ({fileInfo.Length} bytes, {session.PageCount} pages, {reviewData.Annotations.Count} annotations, {reviewData.Layers.Count} layers).");

        return new DocumentTabModel
        {
            FileName = fileInfo.Name,
            FilePath = fileInfo.FullName,
            FileSizeBytes = fileInfo.Length,
            CurrentPage = 1,
            TotalPages = session.PageCount,
            ZoomPercent = 100.0,
            Pages = session.Pages,
            PageLabels = reviewData.PageLabels ?? [],
            Annotations = reviewData.Annotations,
            Layers = reviewData.Layers,
            ThreeDNodes = reviewData.ThreeDNodes ?? [],
            JavaScriptEntries = reviewData.JavaScriptEntries ?? [],
            CustomColumnNames = reviewData.CustomColumnNames ?? [],
            Relationships = reviewData.Relationships ?? [],
            PageMeasurementCalibrations = (reviewData.PageMeasurementCalibrations ?? []).ToList(),
            Title = session.Title,
            Author = session.Author,
            Subject = session.Subject,
            Creator = session.Creator,
            Session = session
        };
    }

    public async Task SaveDocumentAsync(
        string sourcePath,
        string targetPath,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        CancellationToken cancellationToken = default)
        => await SaveDocumentAsync(sourcePath, targetPath, annotations, layers, [], cancellationToken);

    public async Task SaveDocumentAsync(
        string sourcePath,
        string targetPath,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        IReadOnlyList<PageMeasurementCalibration> pageCalibrations,
        CancellationToken cancellationToken = default)
    {
        await _persistence.SaveReviewDataAsync(sourcePath, targetPath, annotations, layers, pageCalibrations, cancellationToken);
        _log.Info($"Saved PDF '{targetPath}' with {annotations.Count} annotations and {layers.Count} layers.");
    }
}
