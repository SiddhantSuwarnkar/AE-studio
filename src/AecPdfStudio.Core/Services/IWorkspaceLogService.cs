namespace AecPdfStudio.Core.Services;

/// <summary>
/// Application logging abstraction for Core and ViewModels without coupling to Serilog directly.
/// </summary>
public interface IWorkspaceLogService
{
    void Info(string message);
    void Warning(string message);
    void Error(string message, Exception? exception = null);
}
