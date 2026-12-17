using AecPdfStudio.Core.Services;
using Serilog;

namespace AecPdfStudio.Desktop.Services;

public sealed class SerilogWorkspaceLogService : IWorkspaceLogService
{
    private readonly ILogger _logger;

    public SerilogWorkspaceLogService(ILogger logger)
    {
        _logger = logger;
    }

    public void Info(string message) => _logger.Information(message);
    public void Warning(string message) => _logger.Warning(message);
    public void Error(string message, Exception? exception = null)
    {
        if (exception is null)
            _logger.Error(message);
        else
            _logger.Error(exception, message);
    }
}
