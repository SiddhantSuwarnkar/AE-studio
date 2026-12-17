using System.Text;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Pdfium;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class PdfiumEngineServiceTests : IDisposable
{
    private readonly string _tempDir;

    public PdfiumEngineServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"PdfiumTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task SinglePagePdf_OpensAndRendersNonWhiteContent()
    {
        var path = CreateMultiPagePdf("single.pdf", [(612, 792)]);
        using var engine = new PdfiumEngineService();
        using var session = await engine.OpenDocumentAsync(path);

        session.PageCount.ShouldBe(1);
        session.Pages[0].WidthPoints.ShouldBe(612, 0.5);
        session.Pages[0].HeightPoints.ShouldBe(792, 0.5);

        var bmp = await session.RenderPageAsync(0, 300, 388, 0);
        bmp.Width.ShouldBe(300);
        bmp.Height.ShouldBe(388);
        HasNonWhitePixel(bmp.BgraPixels).ShouldBeTrue();
    }

    [Fact]
    public async Task MultiPageAndMixedDimensionsPdf_ReportsCorrectPageSizesAndRendersAll()
    {
        // Page 1: Letter (612x792), Page 2: Arch D 36x24" (2592x1728), Page 3: Arch E 42x30" (3024x2160)
        var path = CreateMultiPagePdf("mixed_aec.pdf", [(612, 792), (2592, 1728), (3024, 2160)]);
        using var engine = new PdfiumEngineService();
        using var session = await engine.OpenDocumentAsync(path);

        session.PageCount.ShouldBe(3);
        session.Pages[0].WidthPoints.ShouldBe(612, 0.5);
        session.Pages[1].WidthPoints.ShouldBe(2592, 0.5);
        session.Pages[1].HeightPoints.ShouldBe(1728, 0.5);
        session.Pages[2].WidthPoints.ShouldBe(3024, 0.5);
        session.Pages[2].HeightPoints.ShouldBe(2160, 0.5);

        var bmpPage3 = await session.RenderPageAsync(2, 600, 428, 0);
        HasNonWhitePixel(bmpPage3.BgraPixels).ShouldBeTrue();

        // Render rotated 90 degrees
        var bmpRotated = await session.RenderPageAsync(2, 428, 600, 1);
        HasNonWhitePixel(bmpRotated.BgraPixels).ShouldBeTrue();
    }

    [Fact]
    public async Task DamagedPdf_ThrowsPdfOpenExceptionInvalidFormat()
    {
        var path = Path.Combine(_tempDir, "damaged.pdf");
        await File.WriteAllTextAsync(path, "%PDF-1.4\n%%CORRUPTED_GARBAGE_DATA");
        using var engine = new PdfiumEngineService();

        var ex = await Should.ThrowAsync<PdfOpenException>(() => engine.OpenDocumentAsync(path));
        ex.ErrorKind.ShouldBe(PdfErrorKind.InvalidFormat);
    }

    [Fact]
    public async Task CancelledRender_ThrowsOperationCanceledException()
    {
        var path = CreateMultiPagePdf("cancel.pdf", [(612, 792)]);
        using var engine = new PdfiumEngineService();
        using var session = await engine.OpenDocumentAsync(path);

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Should.ThrowAsync<OperationCanceledException>(() =>
            session.RenderPageAsync(0, 300, 388, 0, cts.Token));
    }

    [Fact]
    public async Task RepeatedOpenAndClose_ReleasesResourcesWithoutError()
    {
        var path = CreateMultiPagePdf("stress.pdf", [(612, 792), (612, 792)]);
        using var engine = new PdfiumEngineService();

        for (var i = 0; i < 15; i++)
        {
            using var session = await engine.OpenDocumentAsync(path);
            var bmp = await session.RenderPageAsync(i % 2, 140, 180, 0);
            bmp.BgraPixels.Length.ShouldBeGreaterThan(0);
        }
    }

    private static bool HasNonWhitePixel(byte[] bgra)
    {
        for (var i = 0; i < bgra.Length; i += 4)
        {
            if (bgra[i] < 250 || bgra[i + 1] < 250 || bgra[i + 2] < 250)
                return true;
        }
        return false;
    }

    private string CreateMultiPagePdf(string fileName, (double W, double H)[] pageSizes)
    {
        var path = Path.Combine(_tempDir, fileName);
        var sb = new StringBuilder();
        var offsets = new List<int> { 0 };

        void AddObj(int id, string body)
        {
            offsets.Add(sb.Length);
            sb.Append($"{id} 0 obj\n{body}\nendobj\n");
        }

        sb.Append("%PDF-1.4\n");
        AddObj(1, "<< /Type /Catalog /Pages 2 0 R >>");

        var kids = string.Join(" ", Enumerable.Range(0, pageSizes.Length).Select(i => $"{4 + i * 2} 0 R"));
        AddObj(2, $"<< /Type /Pages /Kids [{kids}] /Count {pageSizes.Length} >>");
        AddObj(3, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>");

        for (var i = 0; i < pageSizes.Length; i++)
        {
            var pageObjId = 4 + i * 2;
            var contentObjId = 5 + i * 2;
            var (w, h) = pageSizes[i];
            AddObj(pageObjId, $"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] /Contents {contentObjId} 0 R /Resources << /Font << /F1 3 0 R >> >> >>");

            var stream = $"0 0 0 RG 2 w 40 {h - 80} m {w - 40} {h - 80} l S 40 40 {w - 80} {h - 160} re S BT /F1 18 Tf 50 {h - 50} Td (Page {i + 1}) Tj ET";
            AddObj(contentObjId, $"<< /Length {stream.Length} >>\nstream\n{stream}\nendstream");
        }

        var xrefPos = sb.Length;
        sb.Append($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++)
        {
            sb.Append($"{offsets[i]:D10} 00000 n \n");
        }
        sb.Append($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");

        File.WriteAllText(path, sb.ToString(), Encoding.ASCII);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
