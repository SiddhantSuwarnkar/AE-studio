using System.IO;
using System.Windows;
using System.Windows.Threading;
using AecPdfStudio.Core.Pdfium;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.Core.Services;
using AecPdfStudio.Core.Storage;
using AecPdfStudio.Desktop.Services;
using AecPdfStudio.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace AecPdfStudio.Desktop;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var logDir = Path.Combine(AppContext.BaseDirectory, "logs");
        Directory.CreateDirectory(logDir);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(Path.Combine(logDir, "aec-pdf-studio-.log"), rollingInterval: RollingInterval.Day)
            .CreateLogger();

        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var services = new ServiceCollection();
        ConfigureServices(services);
        _serviceProvider = services.BuildServiceProvider();

        Log.Information("AEC PDF Studio Milestone 2 starting.");

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Show();

        var vm = _serviceProvider.GetRequiredService<MainViewModel>();
        _ = InitializeAppAsync(vm, e.Args);
    }

    private static async Task InitializeAppAsync(MainViewModel vm, string[] args)
    {
        await vm.InitializeAsync();
        if (args.Length > 0 && File.Exists(args[0]))
        {
            await vm.OpenFilePathAsync(args[0]);
        }
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton(Log.Logger);
        services.AddSingleton<IWorkspaceLogService, SerilogWorkspaceLogService>();
        services.AddSingleton<IPdfEngineService, PdfiumEngineService>();
        services.AddSingleton<IPdfPersistenceService, PdfSharpPersistenceService>();
        services.AddSingleton<IPdfDocumentManagementService, PdfDocumentManagementService>();
        services.AddSingleton<IPdfPrintService, WpfPdfPrintService>();
        services.AddSingleton<IToolChestService, SqliteToolChestService>();
        services.AddSingleton<IFileDialogService, WpfFileDialogService>();
        services.AddSingleton<ISaveFileDialogService, WpfSaveFileDialogService>();
        services.AddSingleton<IPasswordPromptService, WpfPasswordPromptService>();
        services.AddSingleton<IUserNotificationService, WpfUserNotificationService>();
        services.AddSingleton<IDocumentService, DocumentService>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Unhandled UI dispatcher exception.");
        MessageBox.Show(
            $"An unexpected error occurred:\n{e.Exception.Message}",
            "AEC PDF Studio",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log.Information("AEC PDF Studio exiting.");
        Log.CloseAndFlush();
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }
}
