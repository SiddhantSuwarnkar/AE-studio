using System.Runtime.InteropServices;
using System.Text;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.Core.Services;

namespace AecPdfStudio.Core.Pdfium;

/// <summary>
/// Thread-safe PDFium-backed PDF engine implementation.
/// </summary>
public sealed class PdfiumEngineService : IPdfEngineService
{
    private static readonly Lock LibraryLock = new();
    private static readonly SemaphoreSlim GlobalPdfiumGate = new(1, 1);
    private static bool _libraryInitialized;
    private bool _disposed;

    public PdfiumEngineService()
    {
        lock (LibraryLock)
        {
            if (!_libraryInitialized)
            {
                var config = new PdfiumNative.FPDF_LIBRARY_CONFIG { version = 2 };
                PdfiumNative.FPDF_InitLibraryWithConfig(ref config);
                _libraryInitialized = true;
            }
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
            GlobalPdfiumGate.Wait(cancellationToken);
            try
            {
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
                    password,
                    docHandle,
                    IntPtr.Zero,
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
            }
            finally
            {
                GlobalPdfiumGate.Release();
            }
        }, cancellationToken);
    }

    public Task<IPdfDocumentSession> OpenMemoryDocumentAsync(
        byte[] pdfBytes,
        string? password = null,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(pdfBytes);

        return Task.Run<IPdfDocumentSession>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            GlobalPdfiumGate.Wait(cancellationToken);
            try
            {
            var memPtr = Marshal.AllocHGlobal(pdfBytes.Length);
            Marshal.Copy(pdfBytes, 0, memPtr, pdfBytes.Length);

            var docHandle = PdfiumNative.FPDF_LoadMemDocument(memPtr, pdfBytes.Length, password);
            if (docHandle == IntPtr.Zero)
            {
                var err = PdfiumNative.FPDF_GetLastError();
                Marshal.FreeHGlobal(memPtr);
                throw MapPdfiumError(err, "memory.pdf", password is not null);
            }

            try
            {
                var pageCount = PdfiumNative.FPDF_GetPageCount(docHandle);
                var pages = new List<PdfPageInfo>(pageCount);
                for (var i = 0; i < pageCount; i++)
                {
                    var pageHandle = PdfiumNative.FPDF_LoadPage(docHandle, i);
                    if (pageHandle == IntPtr.Zero) { pages.Add(new PdfPageInfo(i, 612, 792)); continue; }
                    try
                    {
                        var w = PdfiumNative.FPDF_GetPageWidthF(pageHandle);
                        var h = PdfiumNative.FPDF_GetPageHeightF(pageHandle);
                        pages.Add(new PdfPageInfo(i, w > 0 ? w : 612, h > 0 ? h : 792));
                    }
                    finally { PdfiumNative.FPDF_ClosePage(pageHandle); }
                }

                return new PdfiumDocumentSession(
                    "memory.pdf",
                    password,
                    docHandle,
                    memPtr,
                    pages,
                    ReadMetaText(docHandle, "Title"),
                    ReadMetaText(docHandle, "Author"),
                    ReadMetaText(docHandle, "Subject"),
                    ReadMetaText(docHandle, "Creator"));
            }
            catch
            {
                PdfiumNative.FPDF_CloseDocument(docHandle);
                Marshal.FreeHGlobal(memPtr);
                throw;
            }
            }
            finally
            {
                GlobalPdfiumGate.Release();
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
            GlobalPdfiumGate.Wait(cancellationToken);
            var docHandle = IntPtr.Zero;
            var tempPath = Path.Combine(
                Path.GetDirectoryName(targetPath) ?? Path.GetTempPath(),
                $".tmp_flat_{Guid.NewGuid():N}.pdf");

            try
            {
                docHandle = PdfiumNative.FPDF_LoadDocument(sourcePath, null);
                if (docHandle == IntPtr.Zero)
                    throw MapPdfiumError(PdfiumNative.FPDF_GetLastError(), sourcePath, false);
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
                if (docHandle != IntPtr.Zero)
                    PdfiumNative.FPDF_CloseDocument(docHandle);
                GlobalPdfiumGate.Release();
            }
        }, cancellationToken);
    }

    public void Dispose()
    {
        _disposed = true;
    }

    private sealed class PdfiumDocumentSession : IPdfDocumentSession
    {
        private readonly SemaphoreSlim _renderGate = GlobalPdfiumGate;
        private readonly string? _password;
        private IntPtr _docHandle;
        private IntPtr _memBuffer;
        private int _disposedFlag;

        public PdfiumDocumentSession(
            string filePath,
            string? password,
            IntPtr docHandle,
            IntPtr memBuffer,
            IReadOnlyList<PdfPageInfo> pages,
            string? title,
            string? author,
            string? subject,
            string? creator)
        {
            FilePath = filePath;
            _password = password;
            _docHandle = docHandle;
            _memBuffer = memBuffer;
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

        public async Task<IReadOnlyList<PdfRect>> GetTextQuadsInRectAsync(
            int pageIndex,
            PdfRect selectionRectPdf,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);
            if (pageIndex < 0 || pageIndex >= PageCount) return [];

            var target = selectionRectPdf.Normalized();
            await _renderGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                return await Task.Run<IReadOnlyList<PdfRect>>(() =>
                {
                    var page = PdfiumNative.FPDF_LoadPage(_docHandle, pageIndex);
                    if (page == IntPtr.Zero) return [];
                    try
                    {
                        var textPage = PdfiumNative.FPDFText_LoadPage(page);
                        if (textPage == IntPtr.Zero) return [];
                        try
                        {
                            var count = PdfiumNative.FPDFText_CountChars(textPage);
                            var charBoxes = new List<PdfRect>();
                            for (var i = 0; i < count; i++)
                            {
                                cancellationToken.ThrowIfCancellationRequested();
                                if (PdfiumNative.FPDFText_GetCharBox(textPage, i, out var l, out var r, out var b, out var t) == 0)
                                    continue;
                                var w = r - l;
                                var h = t - b;
                                if (w <= 0.1 || h <= 0.1) continue;
                                var box = new PdfRect(l, b, w, h);
                                if (target.Intersects(box))
                                    charBoxes.Add(box);
                            }

                            if (charBoxes.Count == 0) return [];

                            // Merge character boxes on the same text line into per-line quads
                            var lines = new List<PdfRect>();
                            foreach (var box in charBoxes.OrderByDescending(c => c.Bottom).ThenBy(c => c.Left))
                            {
                                var merged = false;
                                for (var i = 0; i < lines.Count; i++)
                                {
                                    var line = lines[i];
                                    var yOverlap = Math.Min(line.Top, box.Top) - Math.Max(line.Bottom, box.Bottom);
                                    if (yOverlap >= Math.Min(line.Height, box.Height) * 0.4)
                                    {
                                        var nl = Math.Min(line.Left, box.Left);
                                        var nb = Math.Min(line.Bottom, box.Bottom);
                                        var nr = Math.Max(line.Right, box.Right);
                                        var nt = Math.Max(line.Top, box.Top);
                                        lines[i] = new PdfRect(nl, nb, nr - nl, nt - nb);
                                        merged = true;
                                        break;
                                    }
                                }
                                if (!merged) lines.Add(box);
                            }

                            return lines;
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
                }, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _renderGate.Release();
            }
        }

        public async Task ApplyLayerVisibilityAsync(
            IReadOnlyList<PdfLayerModel> layers,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);
            if (!File.Exists(FilePath)) return;

            await _renderGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);

                await Task.Run(() =>
                {
                    var pdfBytes = PdfSharpPersistenceService.BuildOcgVisibilityPdfBytes(FilePath, _password, layers);
                    var newMem = Marshal.AllocHGlobal(pdfBytes.Length);
                    Marshal.Copy(pdfBytes, 0, newMem, pdfBytes.Length);

                    var newDoc = PdfiumNative.FPDF_LoadMemDocument(newMem, pdfBytes.Length, _password);
                    if (newDoc == IntPtr.Zero)
                    {
                        Marshal.FreeHGlobal(newMem);
                        return;
                    }

                    if (_docHandle != IntPtr.Zero)
                        PdfiumNative.FPDF_CloseDocument(_docHandle);
                    if (_memBuffer != IntPtr.Zero)
                        Marshal.FreeHGlobal(_memBuffer);

                    _docHandle = newDoc;
                    _memBuffer = newMem;
                }, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _renderGate.Release();
            }
        }

        public Task SuppressAnnotationInRenderAsync(
            int pageIndex,
            string annotationId,
            CancellationToken cancellationToken = default)
            => SetAnnotationHiddenInRenderAsync(pageIndex, annotationId, hidden: true, cancellationToken);

        public async Task SetAnnotationHiddenInRenderAsync(
            int pageIndex,
            string annotationId,
            bool hidden,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);
            if (pageIndex < 0 || pageIndex >= PageCount || string.IsNullOrWhiteSpace(annotationId)) return;

            await _renderGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);

                await Task.Run(() =>
                {
                    var page = PdfiumNative.FPDF_LoadPage(_docHandle, pageIndex);
                    if (page == IntPtr.Zero) return;
                    try
                    {
                        var count = PdfiumNative.FPDFPage_GetAnnotCount(page);
                        for (var i = 0; i < count; i++)
                        {
                            var annot = PdfiumNative.FPDFPage_GetAnnot(page, i);
                            if (annot == IntPtr.Zero) continue;
                            try
                            {
                                var len = PdfiumNative.FPDFAnnot_GetStringValue(annot, "NM", null, 0);
                                if (len <= 2) continue;
                                var buf = new byte[len];
                                var actual = PdfiumNative.FPDFAnnot_GetStringValue(annot, "NM", buf, len);
                                if (actual <= 2) continue;
                                var nm = Encoding.Unicode.GetString(buf, 0, (int)actual - 2).Trim('\0');
                                if (string.Equals(nm, annotationId, StringComparison.Ordinal))
                                {
                                    var flags = PdfiumNative.FPDFAnnot_GetFlags(annot);
                                    var newFlags = hidden
                                        ? (flags | PdfiumNative.FPDF_ANNOT_FLAG_HIDDEN)
                                        : (flags & ~PdfiumNative.FPDF_ANNOT_FLAG_HIDDEN);
                                    PdfiumNative.FPDFAnnot_SetFlags(annot, newFlags);
                                    break;
                                }
                            }
                            finally
                            {
                                PdfiumNative.FPDFPage_CloseAnnot(annot);
                            }
                        }
                    }
                    finally
                    {
                        PdfiumNative.FPDF_ClosePage(page);
                    }
                }, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _renderGate.Release();
            }
        }

        public async Task SetAnnotationsHiddenInRenderBatchAsync(
            IReadOnlyDictionary<(int PageIndex, string AnnotationId), bool> hiddenStates,
            CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);
            if (hiddenStates.Count == 0) return;

            var byPage = hiddenStates.GroupBy(kv => kv.Key.PageIndex)
                .ToDictionary(g => g.Key, g => g.ToDictionary(x => x.Key.AnnotationId, x => x.Value, StringComparer.Ordinal));

            await _renderGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposedFlag) != 0, this);

                await Task.Run(() =>
                {
                    foreach (var (pageIndex, map) in byPage)
                    {
                        if (pageIndex < 0 || pageIndex >= PageCount) continue;
                        var page = PdfiumNative.FPDF_LoadPage(_docHandle, pageIndex);
                        if (page == IntPtr.Zero) continue;
                        try
                        {
                            var count = PdfiumNative.FPDFPage_GetAnnotCount(page);
                            for (var i = 0; i < count; i++)
                            {
                                var annot = PdfiumNative.FPDFPage_GetAnnot(page, i);
                                if (annot == IntPtr.Zero) continue;
                                try
                                {
                                    var len = PdfiumNative.FPDFAnnot_GetStringValue(annot, "NM", null, 0);
                                    if (len <= 2) continue;
                                    var buf = new byte[len];
                                    var actual = PdfiumNative.FPDFAnnot_GetStringValue(annot, "NM", buf, len);
                                    if (actual <= 2) continue;
                                    var nm = Encoding.Unicode.GetString(buf, 0, (int)actual - 2).Trim('\0');
                                    if (map.TryGetValue(nm, out var hidden))
                                    {
                                        var flags = PdfiumNative.FPDFAnnot_GetFlags(annot);
                                        var newFlags = hidden
                                            ? (flags | PdfiumNative.FPDF_ANNOT_FLAG_HIDDEN)
                                            : (flags & ~PdfiumNative.FPDF_ANNOT_FLAG_HIDDEN);
                                        PdfiumNative.FPDFAnnot_SetFlags(annot, newFlags);
                                    }
                                }
                                finally
                                {
                                    PdfiumNative.FPDFPage_CloseAnnot(annot);
                                }
                            }
                        }
                        finally
                        {
                            PdfiumNative.FPDF_ClosePage(page);
                        }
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
                if (_memBuffer != IntPtr.Zero)
                {
                    Marshal.FreeHGlobal(_memBuffer);
                    _memBuffer = IntPtr.Zero;
                }
            }
            finally
            {
                _renderGate.Release();
            }
        }
    }
}
