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

    public Task FlattenDocumentAsync(
        string sourcePath,
        string targetPath,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var docHandle = PdfiumNative.FPDF_LoadDocument(sourcePath, null);
            if (docHandle == IntPtr.Zero)
                throw MapPdfiumError(PdfiumNative.FPDF_GetLastError(), sourcePath, false);

            var tempPath = Path.Combine(
                Path.GetDirectoryName(targetPath) ?? Path.GetTempPath(),
                $".tmp_flat_{Guid.NewGuid():N}.pdf");

            try
            {
                var count = PdfiumNative.FPDF_GetPageCount(docHandle);
                for (var i = 0; i < count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var page = PdfiumNative.FPDF_LoadPage(docHandle, i);
                    if (page == IntPtr.Zero) continue;
                    try
                    {
                        PdfiumNative.FPDFPage_Flatten(page, 0); // FLAT_NORMALDISPLAY
                    }
                    finally
                    {
                        PdfiumNative.FPDF_ClosePage(page);
                    }
                }

                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    PdfiumNative.WriteBlockDelegate writer = (_, pData, size) =>
                    {
                        var buf = new byte[size];
                        Marshal.Copy(pData, buf, 0, (int)size);
                        fs.Write(buf, 0, (int)size);
                        return 1;
                    };
                    var fileWrite = new PdfiumNative.FPDF_FILEWRITE
                    {
                        version = 1,
                        WriteBlock = Marshal.GetFunctionPointerForDelegate(writer)
                    };
                    PdfiumNative.FPDF_SaveAsCopy(docHandle, ref fileWrite, 0);
                    GC.KeepAlive(writer);
                }

                File.Move(tempPath, targetPath, overwrite: true);
            }
            catch
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
                throw;
            }
            finally
            {
                PdfiumNative.FPDF_CloseDocument(docHandle);
            }
        }, cancellationToken);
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
            CancellationToken cancellationToken = default,
            bool renderAnnotations = false)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);
            if (pageIndex < 0 || pageIndex >= PageCount)
            {
                throw new ArgumentOutOfRangeException(nameof(pageIndex));
            }

            widthPx = Math.Clamp(widthPx, 1, 8192);
            heightPx = Math.Clamp(heightPx, 1, 8192);
            var normalizedRotation = ((rotationSteps % 4) + 4) % 4;
            var flags = PdfiumNative.FPDF_LCD_TEXT | (renderAnnotations ? PdfiumNative.FPDF_ANNOT : 0);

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
                                    flags);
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

        public async Task<IReadOnlyList<TextSearchResult>> SearchTextAsync(
            string query,
            bool matchCase,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);
            if (string.IsNullOrWhiteSpace(query)) return [];

            await _renderGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                return await Task.Run<IReadOnlyList<TextSearchResult>>(() =>
                {
                    var results = new List<TextSearchResult>();
                    uint findFlags = matchCase ? 1u : 0u;

                    for (var p = 0; p < PageCount; p++)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        var page = PdfiumNative.FPDF_LoadPage(_docHandle, p);
                        if (page == IntPtr.Zero) continue;

                        try
                        {
                            var textPage = PdfiumNative.FPDFText_LoadPage(page);
                            if (textPage == IntPtr.Zero) continue;

                            try
                            {
                                var findHandle = PdfiumNative.FPDFText_FindStart(textPage, query, findFlags, 0);
                                if (findHandle == IntPtr.Zero) continue;

                                try
                                {
                                    var totalChars = PdfiumNative.FPDFText_CountChars(textPage);
                                    while (PdfiumNative.FPDFText_FindNext(findHandle))
                                    {
                                        var idx = PdfiumNative.FPDFText_GetSchResultIndex(findHandle);
                                        var cnt = PdfiumNative.FPDFText_GetSchCount(findHandle);
                                        if (cnt <= 0) continue;

                                        double minL = double.MaxValue, minB = double.MaxValue, maxR = double.MinValue, maxT = double.MinValue;
                                        for (var c = idx; c < idx + cnt; c++)
                                        {
                                            if (PdfiumNative.FPDFText_GetCharBox(textPage, c, out var l, out var r, out var b, out var t) != 0)
                                            {
                                                minL = Math.Min(minL, l);
                                                minB = Math.Min(minB, b);
                                                maxR = Math.Max(maxR, r);
                                                maxT = Math.Max(maxT, t);
                                            }
                                        }

                                        var snipStart = Math.Max(0, idx - 15);
                                        var snipLen = Math.Min(totalChars - snipStart, cnt + 30);
                                        var buf = new ushort[snipLen + 1];
                                        var read = PdfiumNative.FPDFText_GetText(textPage, snipStart, snipLen, buf);
                                        var snippet = new string(buf.Take(Math.Max(0, read - 1)).Select(u => (char)u).ToArray())
                                            .Replace('\r', ' ').Replace('\n', ' ').Trim();

                                        var rect = minL < maxR
                                            ? new PdfRect(minL, minB, maxR - minL, maxT - minB)
                                            : new PdfRect(0, 0, 0, 0);

                                        results.Add(new TextSearchResult(p, p + 1, snippet, rect));
                                    }
                                }
                                finally
                                {
                                    PdfiumNative.FPDFText_FindClose(findHandle);
                                }
                            }
                            finally
                            {
                                PdfiumNative.FPDFText_ClosePage(textPage);
                            }
                        }
                        finally
                        {
                            PdfiumNative.FPDF_ClosePage(page);
                        }
                    }

                    return results;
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
