using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class DocumentServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly TestLogService _log = new();

    public DocumentServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task OpenDocumentAsync_ValidPdf_ReturnsSessionMetadata()
    {
        var path = Path.Combine(_tempDir, "valid.pdf");
        await File.WriteAllTextAsync(path, "%PDF-1.4\n%%EOF");
        var service = new DocumentService(new StubPdfEngineService(pageCount: 3), new StubPersistenceService(), _log);

        using var model = await service.OpenDocumentAsync(path);

        model.FileName.ShouldBe("valid.pdf");
        model.FilePath.ShouldBe(path);
        model.FileSizeBytes.ShouldBeGreaterThan(0);
        model.CurrentPage.ShouldBe(1);
        model.TotalPages.ShouldBe(3);
        model.ZoomPercent.ShouldBe(100.0);
    }

    [Fact]
    public async Task OpenDocumentAsync_MissingFile_ThrowsFileNotFoundException()
    {
        var service = new DocumentService(new StubPdfEngineService(1), new StubPersistenceService(), _log);
        await Should.ThrowAsync<FileNotFoundException>(() => service.OpenDocumentAsync(Path.Combine(_tempDir, "missing.pdf")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class StubPdfEngineService(int pageCount) : IPdfEngineService
    {
        public Task<IPdfDocumentSession> OpenDocumentAsync(string filePath, string? password = null, CancellationToken cancellationToken = default)
        {
            var pages = Enumerable.Range(0, pageCount).Select(i => new PdfPageInfo(i, 612, 792)).ToList();
            return Task.FromResult<IPdfDocumentSession>(new StubSession(filePath, pages));
        }
        public Task<IPdfDocumentSession> OpenMemoryDocumentAsync(byte[] pdfBytes, string? password = null, CancellationToken cancellationToken = default)
            => OpenDocumentAsync("memory.pdf", password, cancellationToken);
        public Task FlattenDocumentAsync(string sourcePath, string targetPath, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public void Dispose() { }
    }

    private sealed class StubSession(string filePath, IReadOnlyList<PdfPageInfo> pages) : IPdfDocumentSession
    {
        public string FilePath => filePath;
        public int PageCount => pages.Count;
        public IReadOnlyList<PdfPageInfo> Pages => pages;
        public string? Title => "Test";
        public string? Author => "UnitTest";
        public string? Subject => null;
        public string? Creator => null;
        public Task<RenderedPageBitmap> RenderPageAsync(int pageIndex, int widthPx, int heightPx, int rotationSteps, CancellationToken cancellationToken = default, bool renderAnnotations = true)
            => Task.FromResult(new RenderedPageBitmap(widthPx, heightPx, widthPx * 4, new byte[widthPx * heightPx * 4]));
        public Task<IReadOnlyList<TextSearchResult>> SearchTextAsync(string query, bool matchCase = false, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<TextSearchResult>>([]);
        public Task<IReadOnlyList<PdfRect>> GetTextQuadsInRectAsync(int pageIndex, PdfRect selectionRectPdf, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<PdfRect>>([]);
        public Task ApplyLayerVisibilityAsync(IReadOnlyList<PdfLayerModel> layers, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task SuppressAnnotationInRenderAsync(int pageIndex, string annotationId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task SetAnnotationHiddenInRenderAsync(int pageIndex, string annotationId, bool hidden, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task SetAnnotationsHiddenInRenderBatchAsync(IReadOnlyDictionary<(int PageIndex, string AnnotationId), bool> hiddenStates, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public void Dispose() { }
    }

    private sealed class StubPersistenceService : IPdfPersistenceService
    {
        public Task<PdfLoadedReviewData> LoadReviewDataAsync(string filePath, string? password = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new PdfLoadedReviewData([], []));
        public Task SaveReviewDataAsync(string sourcePath, string targetPath, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task ExportMarkupsCsvAsync(string csvPath, IReadOnlyList<AnnotationModel> annotations, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task ExportMarkupSummaryPdfAsync(string pdfPath, string documentName, IReadOnlyList<AnnotationModel> annotations, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task<byte[]> BuildLayerFilteredPdfBytesAsync(string sourcePath, string? password, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, bool forPrint, bool forExport, CancellationToken ct = default)
            => Task.FromResult(Array.Empty<byte>());
    }

    private sealed class TestLogService : IWorkspaceLogService
    {
        public void Info(string message) { }
        public void Warning(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }
}
