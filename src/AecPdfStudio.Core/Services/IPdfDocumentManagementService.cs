using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Services;

public interface IPdfDocumentManagementService
{
    IReadOnlyList<PdfBookmarkModel> ReadBookmarks(string pdfPath);
    void SaveBookmarks(string pdfPath, IReadOnlyList<PdfBookmarkModel> bookmarks);
    void InsertPages(string targetPdf, string sourcePdf, int targetIndex, IReadOnlyList<int> sourcePageIndexes);
    void DeletePages(string pdfPath, IReadOnlyList<int> pageIndexes);
    void ReorderPages(string pdfPath, IReadOnlyList<int> pageOrder);
    void RotatePages(string pdfPath, IReadOnlyList<int> pageIndexes, int degrees);
    void DuplicatePages(string pdfPath, IReadOnlyList<int> pageIndexes);
    void ExtractPages(string sourcePdf, string targetPdf, IReadOnlyList<int> pageIndexes);
    void MergePdfs(IReadOnlyList<string> sourcePaths, string targetPdf);
    IReadOnlyList<string> SplitPdf(string sourcePdf, string outputDirectory, IReadOnlyList<IReadOnlyList<int>> pageGroups);
}
