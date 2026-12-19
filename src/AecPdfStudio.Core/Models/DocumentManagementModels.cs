namespace AecPdfStudio.Core.Models;

public sealed class PdfBookmarkModel
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = string.Empty;
    public int PageIndex { get; set; }
    public List<PdfBookmarkModel> Children { get; set; } = [];
}

public sealed record PageOperationResult(string OutputPath, int PageCount);
