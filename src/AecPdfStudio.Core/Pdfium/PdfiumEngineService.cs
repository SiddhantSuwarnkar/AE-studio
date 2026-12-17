using System.Runtime.InteropServices;
using System.Text;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;

namespace AecPdfStudio.Core.Pdfium;

/// <summary>
/// Thread-safe PDFium-backed PDF engine implementation.
/// </summary>
public sealed class PdfiumEngineService : IPdfEngineService
{
    private static readonly Lock LibraryLock = new();
    private static int _refCount;
    private bool _disposed;

    public PdfiumEngineService()
    {
        lock (LibraryLock)
        {
            if (_refCount == 0)
            {
                var config = new PdfiumNative.FPDF_LIBRARY_CONFIG { version = 2 };
                PdfiumNative.FPDF_InitLibraryWithConfig(ref config);
            }
            _refCount++;
        }
    }

    public Task<IPdfDocumentSession> OpenDocumentAsync(
        string filePath,
        string? password = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (string.IsNullOrWhiteSpace(filePath))
        {
            throw new ArgumentException("File path cannot be empty.", nameof(filePath));
        }

        if (!File.Exists(filePath))
        {
            throw new PdfOpenException(PdfErrorKind.FileNotFound, $"File not found: '{filePath}'.");
        }

        return Task.Run<IPdfDocumentSession>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var docHandle = PdfiumNative.FPDF_LoadDocument(filePath, password);
            if (docHandle == IntPtr.Zero)
            {
                var err = PdfiumNative.FPDF_GetLastError();
                throw MapPdfiumError(err, filePath, password is not null);
            }

            try
            {
                var pageCount = PdfiumNative.FPDF_GetPageCount(docHandle);
                if (pageCount <= 0)
                {
                    throw new PdfOpenException(PdfErrorKind.DamagedFile, $"PDF '{Path.GetFileName(filePath)}' contains no readable pages.");
                }

                var pages = new List<PdfPageInfo>(pageCount);
                for (var i = 0; i < pageCount; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var pageHandle = PdfiumNative.FPDF_LoadPage(docHandle, i);
                    if (pageHandle == IntPtr.Zero)
                    {
                        pages.Add(new PdfPageInfo(i, 612, 792));
                        continue;
                    }

                    try
                    {
                        var w = PdfiumNative.FPDF_GetPageWidthF(pageHandle);
                        var h = PdfiumNative.FPDF_GetPageHeightF(pageHandle);
                        pages.Add(new PdfPageInfo(i, w > 0 ? w : 612, h > 0 ? h : 792));
                    }
                    finally
                    {
                        PdfiumNative.FPDF_ClosePage(pageHandle);
                    }
                }

                return new PdfiumDocumentSession(
                    filePath,
                    docHandle,
                    pages,
                    ReadMetaText(docHandle, "Title"),
                    ReadMetaText(docHandle, "Author"),
                    ReadMetaText(docHandle, "Subject"),
                    ReadMetaText(docHandle, "Creator"));
            }
            catch
            {
                PdfiumNative.FPDF_CloseDocument(docHandle);
                throw;
            }
        }, cancellationToken);
    }

    private static PdfOpenException MapPdfiumError(uint errorCode, string filePath, bool passwordSupplied)
    {
        var name = Path.GetFileName(filePath);
        return errorCode switch
        {
            PdfiumNative.FPDF_ERR_FILE => new PdfOpenException(PdfErrorKind.FileNotFound, $"Could not open '{name}'."),
            PdfiumNative.FPDF_ERR_FORMAT => new PdfOpenException(PdfErrorKind.InvalidFormat, $"'{name}' is not a valid PDF or is damaged."),
            PdfiumNative.FPDF_ERR_PASSWORD => new PdfOpenException(
                passwordSupplied ? PdfErrorKind.IncorrectPassword : PdfErrorKind.PasswordRequired,
                passwordSupplied ? $"Incorrect password for '{name}'." : $"'{name}' is password-protected."),
            PdfiumNative.FPDF_ERR_SECURITY => new PdfOpenException(PdfErrorKind.UnsupportedSecurity, $"'{name}' uses an unsupported encryption scheme."),
            PdfiumNative.FPDF_ERR_PAGE => new PdfOpenException(PdfErrorKind.DamagedFile, $"'{name}' has a damaged page tree."),
            _ => new PdfOpenException(PdfErrorKind.Unknown, $"Failed to open '{name}' (PDFium error {errorCode}).")
        };
    }

    private static string? ReadMetaText(IntPtr docHandle, string tag)
    {
        var len = PdfiumNative.FPDF_GetMetaText(docHandle, tag, null, 0);
        if (len <= 2) return null;
        var buffer = new byte[len];
        var actual = PdfiumNative.FPDF_GetMetaText(docHandle, tag, buffer, len);
        if (actual <= 2) return null;
        var value = Encoding.Unicode.GetString(buffer, 0, (int)actual - 2).Trim('\0', ' ');
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        lock (LibraryLock)
        {
            _refCount--;
            if (_refCount <= 0)
            {
                _refCount = 0;
                PdfiumNative.FPDF_DestroyLibrary();
            }
        }
    }

    private sealed class PdfiumDocumentSession : IPdfDocumentSession
    {
        private readonly SemaphoreSlim _renderGate = new(1, 1);
        private IntPtr _docHandle;
        private int _disposedFlag;

        public PdfiumDocumentSession(
            string filePath,
            IntPtr docHandle,
            IReadOnlyList<PdfPageInfo> pages,
            string? title,
            string? author,
            string? subject,
            string? creator)
        {
            FilePath = filePath;
            _docHandle = docHandle;
            Pages = pages;
            Title = title;
            Author = author;
            Subject = subject;
            Creator = creator;
        }

        public string FilePath { get; }
        public int PageCount => Pages.Count;
        public IReadOnlyList<PdfPageInfo> Pages { get; }
        public string? Title { get; }
        public string? Author { get; }
        public string? Subject { get; }
        public string? Creator { get; }

        public async Task<RenderedPageBitmap> RenderPageAsync(
            int pageIndex,
            int widthPx,
            int heightPx,
            int rotationSteps,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);
            if (pageIndex < 0 || pageIndex >= PageCount)
            {
                throw new ArgumentOutOfRangeException(nameof(pageIndex));
            }

            widthPx = Math.Clamp(widthPx, 1, 8192);
            heightPx = Math.Clamp(heightPx, 1, 8192);
            var normalizedRotation = ((rotationSteps % 4) + 4) % 4;

            await _renderGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);

                return await Task.Run(() =>
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var pageHandle = PdfiumNative.FPDF_LoadPage(_docHandle, pageIndex);
                    if (pageHandle == IntPtr.Zero)
                    {
                        throw new InvalidOperationException($"Failed to load page {pageIndex + 1}.");
                    }

                    try
                    {
                        var stride = widthPx * 4;
                        var pixels = new byte[stride * heightPx];
                        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                        try
                        {
                            var bitmap = PdfiumNative.FPDFBitmap_CreateEx(
                                widthPx,
                                heightPx,
                                PdfiumNative.FPDFBitmap_BGRA,
                                pinned.AddrOfPinnedObject(),
                                stride);

                            if (bitmap == IntPtr.Zero)
                            {
                                throw new InvalidOperationException("Failed to allocate PDFium bitmap.");
                            }

                            try
                            {
                                PdfiumNative.FPDFBitmap_FillRect(bitmap, 0, 0, widthPx, heightPx, 0xFFFFFFFF);
                                PdfiumNative.FPDF_RenderPageBitmap(
                                    bitmap,
                                    pageHandle,
                                    0,
                                    0,
                                    widthPx,
                                    heightPx,
                                    normalizedRotation,
                                    PdfiumNative.FPDF_ANNOT | PdfiumNative.FPDF_LCD_TEXT);
                            }
                            finally
                            {
                                PdfiumNative.FPDFBitmap_Destroy(bitmap);
                            }
                        }
                        finally
                        {
                            pinned.Free();
                        }

                        return new RenderedPageBitmap(widthPx, heightPx, stride, pixels);
                    }
                    finally
                    {
                        PdfiumNative.FPDF_ClosePage(pageHandle);
                    }
                }, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _renderGate.Release();
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposedFlag, 1) != 0)
            {
                return;
            }

            _renderGate.Wait();
            try
            {
                if (_docHandle != IntPtr.Zero)
                {
                    PdfiumNative.FPDF_CloseDocument(_docHandle);
                    _docHandle = IntPtr.Zero;
                }
            }
            finally
            {
                _renderGate.Release();
                _renderGate.Dispose();
            }
        }
    }
}
