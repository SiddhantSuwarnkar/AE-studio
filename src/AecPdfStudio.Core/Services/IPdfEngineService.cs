using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

/// <summary>
/// Represents an open PDF document handle managed by the underlying PDF engine.
/// </summary>
public interface IPdfDocumentSession : IDisposable
{
    string FilePath { get; }
    int PageCount { get; }
    IReadOnlyList<PdfPageInfo> Pages { get; }
    string? Title { get; }
    string? Author { get; }
    string? Subject { get; }
    string? Creator { get; }

    Task<RenderedPageBitmap> RenderPageAsync(
        int pageIndex,
        int widthPx,
        int heightPx,
        int rotationSteps,
        CancellationToken cancellationToken = default,
        bool renderAnnotations = false);

    Task<IReadOnlyList<TextSearchResult>> SearchTextAsync(
        string query,
        bool matchCase,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<PdfRect>> GetTextQuadsInRectAsync(
        int pageIndex,
        PdfRect selectionRectPdf,
        CancellationToken cancellationToken = default);

    Task ApplyLayerVisibilityAsync(
        IReadOnlyList<PdfLayerModel> layers,
        CancellationToken cancellationToken = default);

    Task SuppressAnnotationInRenderAsync(
        int pageIndex,
        string annotationId,
        CancellationToken cancellationToken = default);

    Task SetAnnotationHiddenInRenderAsync(
        int pageIndex,
        string annotationId,
        bool hidden,
        CancellationToken cancellationToken = default);

    Task SetAnnotationsHiddenInRenderBatchAsync(
        IReadOnlyDictionary<(int PageIndex, string AnnotationId), bool> hiddenStates,
        CancellationToken cancellationToken = default);
}

public interface IPdfEngineService : IDisposable
{
    Task<IPdfDocumentSession> OpenDocumentAsync(
        string filePath,
        string? password = null,
        CancellationToken cancellationToken = default);

    Task<IPdfDocumentSession> OpenMemoryDocumentAsync(
        byte[] pdfBytes,
        string? password = null,
        CancellationToken cancellationToken = default);

    Task FlattenDocumentAsync(
        string sourcePath,
        string targetPath,
        CancellationToken cancellationToken = default);
}
