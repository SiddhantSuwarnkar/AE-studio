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
    public async Task OpenDocumentAsync_ValidPdfHeader_ReturnsMetadataModel()
    {
        var path = Path.Combine(_tempDir, "valid.pdf");
        await File.WriteAllTextAsync(path, "%PDF-1.4\n%%EOF");
        var service = new DocumentService(_log);

        var model = await service.OpenDocumentAsync(path);

        model.FileName.ShouldBe("valid.pdf");
        model.FilePath.ShouldBe(path);
        model.FileSizeBytes.ShouldBeGreaterThan(0);
        model.CurrentPage.ShouldBe(1);
        model.ZoomPercent.ShouldBe(100.0);
    }

    [Fact]
    public async Task OpenDocumentAsync_InvalidHeader_ThrowsInvalidDataException()
    {
        var path = Path.Combine(_tempDir, "not_a_pdf.pdf");
        await File.WriteAllTextAsync(path, "HELLO WORLD");
        var service = new DocumentService(_log);

        await Should.ThrowAsync<InvalidDataException>(() => service.OpenDocumentAsync(path));
    }

    [Fact]
    public async Task OpenDocumentAsync_MissingFile_ThrowsFileNotFoundException()
    {
        var service = new DocumentService(_log);
        await Should.ThrowAsync<FileNotFoundException>(() => service.OpenDocumentAsync(Path.Combine(_tempDir, "missing.pdf")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    private sealed class TestLogService : IWorkspaceLogService
    {
        public void Info(string message) { }
        public void Warning(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }
}
