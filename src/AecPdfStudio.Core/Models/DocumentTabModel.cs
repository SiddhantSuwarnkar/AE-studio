namespace AecPdfStudio.Core.Models;

/// <summary>
/// Represents metadata and viewport state for an open PDF document tab in Stage 1.
/// </summary>
public sealed class DocumentTabModel
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string FileName { get; init; }
    public required string FilePath { get; init; }
    public long FileSizeBytes { get; init; }
    public DateTimeOffset OpenedUtc { get; init; } = DateTimeOffset.UtcNow;
    public int CurrentPage { get; set; } = 1;
    public int TotalPages { get; set; } = 1;
    public double ZoomPercent { get; set; } = 100.0;
    public int RotationDegrees { get; set; }
    public bool IsModified { get; set; }
}
