using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using AecPdfStudio.ViewModels;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class MainViewModelTests
{
    private static MainViewModel CreateSut(
        string? dialogPath = null,
        string? promptPassword = null,
        bool requirePassword = false,
        int pageCount = 3)
    {
        var docService = new StubDocumentService(pageCount, requirePassword);
        var pdfEngine = new StubPdfEngineService();
        var persistence = new StubPersistenceService();
        var toolChest = new StubToolChestService();
        var dialogService = new StubFileDialogService(dialogPath);
        var saveDialogService = new StubSaveFileDialogService();
        var pwdService = new StubPasswordPromptService(promptPassword);
        var notifyService = new StubNotificationService();
        var logService = new StubLogService();
        return new MainViewModel(docService, pdfEngine, persistence, toolChest, dialogService, saveDialogService, pwdService, notifyService, logService);
    }

    [Fact]
    public void Constructor_InitializesAllRequiredPanels()
    {
        using var vm = CreateSut();

        vm.LeftPanels.Count.ShouldBe(6);
        vm.LeftPanels.Select(p => p.Kind).ShouldBe(
        [
            WorkspacePanelKind.Thumbnails,
            WorkspacePanelKind.Bookmarks,
            WorkspacePanelKind.ToolChest,
            WorkspacePanelKind.Layers,
            WorkspacePanelKind.Measurements,
            WorkspacePanelKind.Search
        ]);
        vm.PropertiesPanel.Kind.ShouldBe(WorkspacePanelKind.Properties);
        vm.MarkupsList.ShouldNotBeNull();
    }

    [Fact]
    public async Task OpenDocumentCommand_OpensTabAndActivatesExistingOnDuplicate()
    {
        using var vm = CreateSut(@"C:\Docs\PlanA.pdf");

        await vm.OpenDocumentCommand.ExecuteAsync(null);
        vm.OpenTabs.Count.ShouldBe(1);
        vm.SelectedTab.ShouldNotBeNull();
        vm.SelectedTab!.FileName.ShouldBe("PlanA.pdf");
        vm.SelectedTab.TotalPages.ShouldBe(3);

        await vm.OpenDocumentCommand.ExecuteAsync(null);
        vm.OpenTabs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task EncryptedPdf_PromptsForPasswordAndOpensWhenCorrect()
    {
        using var vm = CreateSut(@"C:\Docs\Secret.pdf", promptPassword: "secret", requirePassword: true);

        await vm.OpenDocumentCommand.ExecuteAsync(null);
        vm.OpenTabs.Count.ShouldBe(1);
        vm.SelectedTab!.FileName.ShouldBe("Secret.pdf");
    }

    [Fact]
    public async Task PageNavigationCommands_NavigateFirstPrevNextLastAndDirect()
    {
        using var vm = CreateSut(pageCount: 5);
        await vm.OpenFilePathAsync(@"C:\Docs\Multi.pdf");

        vm.SelectedTab!.CurrentPage.ShouldBe(1);
        vm.NextPageCommand.Execute(null);
        vm.SelectedTab.CurrentPage.ShouldBe(2);

        vm.LastPageCommand.Execute(null);
        vm.SelectedTab.CurrentPage.ShouldBe(5);

        vm.PreviousPageCommand.Execute(null);
        vm.SelectedTab.CurrentPage.ShouldBe(4);

        vm.FirstPageCommand.Execute(null);
        vm.SelectedTab.CurrentPage.ShouldBe(1);

        vm.GoToPageCommand.Execute("3");
        vm.SelectedTab.CurrentPage.ShouldBe(3);
    }

    [Fact]
    public async Task ZoomAndRotateCommands_UpdateSelectedTabAndSwapDisplayDimensions()
    {
        using var vm = CreateSut();
        await vm.OpenFilePathAsync(@"C:\Docs\Plan.pdf");

        var initialW = vm.SelectedTab!.Pages[0].DisplayWidth;
        var initialH = vm.SelectedTab.Pages[0].DisplayHeight;

        vm.ZoomInCommand.Execute(null);
        vm.SelectedTab.ZoomPercent.ShouldBe(125.0);

        vm.ResetZoomCommand.Execute(null);
        vm.SelectedTab.ZoomPercent.ShouldBe(100.0);

        vm.RotateClockwiseCommand.Execute(null);
        vm.SelectedTab.RotationDegrees.ShouldBe(90);
        vm.SelectedTab.Pages[0].DisplayWidth.ShouldBe(initialH);
        vm.SelectedTab.Pages[0].DisplayHeight.ShouldBe(initialW);
    }

    [Fact]
    public async Task CloseTabCommand_RemovesTabAndSelectsAdjacent()
    {
        using var vm = CreateSut();
        await vm.OpenFilePathAsync(@"C:\Docs\A.pdf");
        await vm.OpenFilePathAsync(@"C:\Docs\B.pdf");
        vm.OpenTabs.Count.ShouldBe(2);

        vm.CloseActiveTabCommand.Execute(null);
        vm.OpenTabs.Count.ShouldBe(1);
        vm.SelectedTab!.FileName.ShouldBe("A.pdf");

        vm.CloseActiveTabCommand.Execute(null);
        vm.OpenTabs.Count.ShouldBe(0);
        vm.SelectedTab.ShouldBeNull();
    }

    private sealed class StubDocumentService(int pageCount, bool requirePassword) : IDocumentService
    {
        public Task<DocumentTabModel> OpenDocumentAsync(string filePath, string? password = null, CancellationToken cancellationToken = default)
        {
            if (requirePassword && password != "secret")
            {
                throw new PdfOpenException(
                    password is null ? PdfErrorKind.PasswordRequired : PdfErrorKind.IncorrectPassword,
                    "Password required");
            }

            var pages = Enumerable.Range(0, pageCount).Select(i => new PdfPageInfo(i, 612, 792)).ToList();
            return Task.FromResult(new DocumentTabModel
            {
                FileName = Path.GetFileName(filePath),
                FilePath = filePath,
                FileSizeBytes = 2048,
                CurrentPage = 1,
                TotalPages = pageCount,
                ZoomPercent = 100.0,
                Pages = pages
            });
        }

        public Task SaveDocumentAsync(string sourcePath, string targetPath, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class StubPdfEngineService : IPdfEngineService
    {
        public Task<IPdfDocumentSession> OpenDocumentAsync(string filePath, string? password = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<IPdfDocumentSession> OpenMemoryDocumentAsync(byte[] pdfBytes, string? password = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task FlattenDocumentAsync(string sourcePath, string targetPath, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public void Dispose() { }
    }

    private sealed class StubPersistenceService : IPdfPersistenceService
    {
        public Task<PdfLoadedReviewData> LoadReviewDataAsync(string filePath, string? password = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new PdfLoadedReviewData([], []));
        public Task SaveReviewDataAsync(string sourcePath, string targetPath, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task ExportMarkupsCsvAsync(string csvPath, IReadOnlyList<AnnotationModel> annotations, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task ExportMarkupSummaryPdfAsync(string pdfPath, string documentName, IReadOnlyList<AnnotationModel> annotations, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task<byte[]> BuildLayerFilteredPdfBytesAsync(string sourcePath, string? password, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, bool forPrint, bool forExport, CancellationToken ct = default)
            => Task.FromResult(Array.Empty<byte>());
    }

    private sealed class StubToolChestService : IToolChestService
    {
        public Task<IReadOnlyList<ToolSetModel>> LoadToolSetsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ToolSetModel>>([]);
        public Task<ToolSetModel> CreateToolSetAsync(string name, string category = "Custom", CancellationToken ct = default) => Task.FromResult(new ToolSetModel { Name = name, Category = category });
        public Task RenameToolSetAsync(string toolSetId, string newName, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteToolSetAsync(string toolSetId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<ToolChestPresetModel> AddPresetAsync(ToolChestPresetModel preset, CancellationToken ct = default) => Task.FromResult(preset);
        public Task UpdatePresetAsync(ToolChestPresetModel preset, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeletePresetAsync(string presetId, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class StubSaveFileDialogService : ISaveFileDialogService
    {
        public string? ShowSaveFileDialog(string defaultFileName, string filter, string title) => null;
        public string? ShowOpenImageDialog() => null;
        public string? PromptForText(string title, string prompt, string defaultText = "") => null;
    }

    private sealed class StubFileDialogService(string? path) : IFileDialogService
    {
        public string? ShowOpenPdfDialog() => path;
    }

    private sealed class StubPasswordPromptService(string? pwd) : IPasswordPromptService
    {
        public string? PromptForPassword(string fileName, bool isRetry) => pwd;
    }

    private sealed class StubNotificationService : IUserNotificationService
    {
        public void ShowError(string title, string message) { }
    }

    private sealed class StubLogService : IWorkspaceLogService
    {
        public void Info(string message) { }
        public void Warning(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }
}
