using AecPdfStudio.Core.PdfSharp;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class Phase6DocumentManagementTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioP6_{Guid.NewGuid():N}");

    public Phase6DocumentManagementTests() => Directory.CreateDirectory(_tempDir);

    [Fact]
    public void ExtractMergeSplitAndDeletePreserveExpectedPageCounts()
    {
        var one = CreatePdf("one.pdf", 2);
        var two = CreatePdf("two.pdf", 2);
        var extracted = Path.Combine(_tempDir, "extracted.pdf");
        var merged = Path.Combine(_tempDir, "merged.pdf");
        var service = new PdfDocumentManagementService();

        service.ExtractPages(one, extracted, [1]);
        PdfReader.Open(extracted, PdfDocumentOpenMode.Import).PageCount.ShouldBe(1);

        service.MergePdfs([one, two], merged);
        PdfReader.Open(merged, PdfDocumentOpenMode.Import).PageCount.ShouldBe(4);

        var splitDir = Path.Combine(_tempDir, "split");
        var outputs = service.SplitPdf(one, splitDir, [[0], [1]]);
        outputs.Count.ShouldBe(2);
        outputs.All(File.Exists).ShouldBeTrue();

        var deleteCopy = Path.Combine(_tempDir, "delete.pdf");
        File.Copy(one, deleteCopy);
        service.DeletePages(deleteCopy, [0]);
        PdfReader.Open(deleteCopy, PdfDocumentOpenMode.Import).PageCount.ShouldBe(1);
    }

    [Fact]
    public void RotateReorderAndDuplicateUpdatePageState()
    {
        var path = CreatePdf("pages.pdf", 3);
        var service = new PdfDocumentManagementService();
        service.RotatePages(path, [1], 90);
        using (var rotated = PdfReader.Open(path, PdfDocumentOpenMode.Import))
        {
            rotated.Pages[1].Rotate.ShouldBe(90);
        }

        service.ReorderPages(path, [2, 0, 1]);
        using (var reordered = PdfReader.Open(path, PdfDocumentOpenMode.Import))
            reordered.PageCount.ShouldBe(3);

        service.DuplicatePages(path, [0]);
        using var duplicated = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        duplicated.PageCount.ShouldBe(4);
    }

    [Fact]
    public void BookmarksRoundTripNestedHierarchy()
    {
        var path = CreatePdf("bookmarks.pdf", 3);
        var service = new PdfDocumentManagementService();
        var bookmarks = new[]
        {
            new AecPdfStudio.Core.Models.PdfBookmarkModel
            {
                Title = "Part 1",
                PageIndex = 0,
                Children = [new AecPdfStudio.Core.Models.PdfBookmarkModel { Title = "Detail", PageIndex = 1 }]
            },
            new AecPdfStudio.Core.Models.PdfBookmarkModel { Title = "Part 2", PageIndex = 2 }
        };

        service.SaveBookmarks(path, bookmarks);
        var loaded = service.ReadBookmarks(path);
        loaded.Count.ShouldBe(2);
        loaded[0].Title.ShouldBe("Part 1");
        loaded[0].Children.Count.ShouldBe(1);
        loaded[0].Children[0].Title.ShouldBe("Detail");
    }

    [Fact]
    public void InsertPagesPreservesTargetPageCount()
    {
        var target = CreatePdf("target.pdf", 2);
        var source = CreatePdf("source.pdf", 2);
        var service = new PdfDocumentManagementService();
        service.InsertPages(target, source, 1, [0]);
        PdfReader.Open(target, PdfDocumentOpenMode.Import).PageCount.ShouldBe(3);
    }

    private string CreatePdf(string fileName, int pageCount)
    {
        var path = Path.Combine(_tempDir, fileName);
        using var doc = new PdfDocument();
        for (var i = 0; i < pageCount; i++)
        {
            var page = doc.AddPage();
            page.Width = 612;
            page.Height = 792;
        }
        doc.Save(path);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }
}
