using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace AecPdfStudio.Core.PdfSharp;

public sealed class PdfDocumentManagementService : IPdfDocumentManagementService
{
    public IReadOnlyList<PdfBookmarkModel> ReadBookmarks(string pdfPath)
    {
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
        var result = new List<PdfBookmarkModel>();
        foreach (var outline in doc.Outlines)
        {
            if (outline is null) continue;
            result.Add(ReadOutline(outline));
        }
        return result;
    }

    private static PdfBookmarkModel ReadOutline(PdfOutline outline)
    {
        var pageIndex = 0;
        if (outline.DestinationPage is not null)
        {
            var owner = outline.DestinationPage.Owner;
            if (owner is PdfDocument doc)
            {
                for (var i = 0; i < doc.PageCount; i++)
                    if (ReferenceEquals(doc.Pages[i], outline.DestinationPage)) { pageIndex = i; break; }
            }
        }
        var model = new PdfBookmarkModel { Title = outline.Title ?? string.Empty, PageIndex = pageIndex };
        foreach (var child in outline.Outlines)
            model.Children.Add(ReadOutline(child));
        return model;
    }

    public void SaveBookmarks(string pdfPath, IReadOnlyList<PdfBookmarkModel> bookmarks)
    {
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Modify);
        doc.Outlines.Clear();
        foreach (var bookmark in bookmarks)
            AddOutline(doc.Outlines, doc, bookmark);
        doc.Save(pdfPath);
    }

    private static void AddOutline(PdfOutlineCollection outlines, PdfDocument doc, PdfBookmarkModel bookmark)
    {
        var pageIndex = Math.Clamp(bookmark.PageIndex, 0, doc.PageCount - 1);
        var outline = outlines.Add(bookmark.Title, doc.Pages[pageIndex], true);
        foreach (var child in bookmark.Children)
            AddOutline(outline.Outlines, doc, child);
    }

    public void InsertPages(string targetPdf, string sourcePdf, int targetIndex, IReadOnlyList<int> sourcePageIndexes)
    {
        using var target = PdfReader.Open(targetPdf, PdfDocumentOpenMode.Modify);
        using var source = PdfReader.Open(sourcePdf, PdfDocumentOpenMode.Import);
        targetIndex = Math.Clamp(targetIndex, 0, target.PageCount);
        foreach (var sourceIndex in sourcePageIndexes.Where(i => i >= 0 && i < source.PageCount).Distinct())
        {
            target.Pages.InsertRange(targetIndex++, source, sourceIndex, 1);
        }
        target.Save(targetPdf);
    }

    public void DeletePages(string pdfPath, IReadOnlyList<int> pageIndexes)
    {
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Modify);
        foreach (var index in pageIndexes.Distinct().OrderByDescending(i => i))
        {
            if (index >= 0 && index < doc.PageCount)
                doc.Pages.RemoveAt(index);
        }
        doc.Save(pdfPath);
    }

    public void ReorderPages(string pdfPath, IReadOnlyList<int> pageOrder)
    {
        if (pageOrder.Distinct().Count() != pageOrder.Count ||
            pageOrder.Any(i => i < 0) ||
            pageOrder.Count == 0) throw new ArgumentException("Invalid page order.", nameof(pageOrder));
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Modify);
        if (pageOrder.Any(i => i >= doc.PageCount)) throw new ArgumentException("Page index out of range.", nameof(pageOrder));
        for (var i = 0; i < pageOrder.Count; i++)
            doc.Pages.MovePage(pageOrder[i], i);
        doc.Save(pdfPath);
    }

    public void RotatePages(string pdfPath, IReadOnlyList<int> pageIndexes, int degrees)
    {
        if (degrees % 90 != 0) throw new ArgumentException("Rotation must be a multiple of 90 degrees.", nameof(degrees));
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Modify);
        foreach (var index in pageIndexes.Distinct())
        {
            if (index < 0 || index >= doc.PageCount) continue;
            doc.Pages[index].Rotate = (doc.Pages[index].Rotate + degrees + 360) % 360;
        }
        doc.Save(pdfPath);
    }

    public void DuplicatePages(string pdfPath, IReadOnlyList<int> pageIndexes)
    {
        using var source = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Import);
        using var doc = PdfReader.Open(pdfPath, PdfDocumentOpenMode.Modify);
        var insertAt = doc.PageCount;
        foreach (var index in pageIndexes.Where(i => i >= 0 && i < source.PageCount).Distinct())
        {
            doc.AddPage(source.Pages[index]);
            insertAt++;
        }
        doc.Save(pdfPath);
    }

    public void ExtractPages(string sourcePdf, string targetPdf, IReadOnlyList<int> pageIndexes)
    {
        using var source = PdfReader.Open(sourcePdf, PdfDocumentOpenMode.Import);
        using var output = new PdfDocument();
        foreach (var index in pageIndexes.Where(i => i >= 0 && i < source.PageCount))
            output.AddPage(source.Pages[index]);
        output.Save(targetPdf);
    }

    public void MergePdfs(IReadOnlyList<string> sourcePaths, string targetPdf)
    {
        using var output = new PdfDocument();
        foreach (var path in sourcePaths)
        {
            using var source = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            for (var i = 0; i < source.PageCount; i++)
                output.AddPage(source.Pages[i]);
        }
        output.Save(targetPdf);
    }

    public IReadOnlyList<string> SplitPdf(string sourcePdf, string outputDirectory, IReadOnlyList<IReadOnlyList<int>> pageGroups)
    {
        Directory.CreateDirectory(outputDirectory);
        var outputs = new List<string>();
        using var source = PdfReader.Open(sourcePdf, PdfDocumentOpenMode.Import);
        for (var i = 0; i < pageGroups.Count; i++)
        {
            var targetPath = Path.Combine(outputDirectory, $"split-{i + 1}.pdf");
            using var output = new PdfDocument();
            foreach (var index in pageGroups[i].Where(index => index >= 0 && index < source.PageCount).Distinct())
                output.AddPage(source.Pages[index]);
            output.Save(targetPath);
            outputs.Add(targetPath);
        }
        return outputs;
    }
}
