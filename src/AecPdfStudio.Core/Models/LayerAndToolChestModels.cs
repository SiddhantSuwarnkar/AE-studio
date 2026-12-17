namespace AecPdfStudio.Core.Models;

/// <summary>
/// Represents a PDF Optional Content Group (OCG / Layer).
/// </summary>
public sealed class PdfLayerModel
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New Layer";
    public bool IsVisible { get; set; } = true;
    public bool IsLocked { get; set; }
    public bool AllowPrint { get; set; } = true;
    public bool AllowExport { get; set; } = true;
    public string? ParentId { get; set; }
}

/// <summary>
/// Represents a reusable markup preset stored in the Tool Chest SQLite database.
/// </summary>
public sealed class ToolChestPresetModel
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string ToolSetId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public AnnotationSubtype Subtype { get; set; }
    public string Subject { get; set; } = string.Empty;
    public AnnotationStyle Style { get; set; } = new();
    public string DefaultContents { get; set; } = string.Empty;
    public int SortOrder { get; set; }
}

/// <summary>
/// Represents a named Tool Set collection in the Tool Chest.
/// </summary>
public sealed class ToolSetModel
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "Custom";
    public int SortOrder { get; set; }
    public List<ToolChestPresetModel> Presets { get; set; } = [];
}

/// <summary>
/// Represents a text search match in PDF user-space coordinates.
/// </summary>
public sealed record TextSearchResult(
    int PageIndex,
    int PageNumber,
    string Snippet,
    PdfRect MatchRectPdf);
