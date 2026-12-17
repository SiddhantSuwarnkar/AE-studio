namespace AecPdfStudio.Core.Services;

/// <summary>
/// Abstracts file-picker dialogs for testability and strict MVVM separation.
/// </summary>
public interface IFileDialogService
{
    string? ShowOpenPdfDialog();
}
