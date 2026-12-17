using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using AecPdfStudio.ViewModels;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class MainViewModelTests
{
    private static MainViewModel CreateSut(string? dialogPath = null)
    {
        var docService = new StubDocumentService();
        var dialogService = new StubFileDialogService(dialogPath);
        var logService = new StubLogService();
        return new MainViewModel(docService, dialogService, logService);
    }

    [Fact]
    public void Constructor_InitializesAllSevenRequiredPanels()
    {
        var vm = CreateSut();

        vm.LeftPanels.Count.ShouldBe(5);
        vm.LeftPanels.Select(p => p.Kind).ShouldBe(
        [
            WorkspacePanelKind.Thumbnails,
            WorkspacePanelKind.Bookmarks,
            WorkspacePanelKind.ToolChest,
            WorkspacePanelKind.Layers,
            WorkspacePanelKind.Measurements
        ]);
        vm.PropertiesPanel.Kind.ShouldBe(WorkspacePanelKind.Properties);
        vm.MarkupsListPanel.Kind.ShouldBe(WorkspacePanelKind.MarkupsList);
    }

    [Fact]
    public async Task OpenDocumentCommand_OpensTabAndActivatesExistingOnDuplicate()
    {
        var vm = CreateSut(@"C:\Docs\PlanA.pdf");

        await vm.OpenDocumentCommand.ExecuteAsync(null);
        vm.OpenTabs.Count.ShouldBe(1);
        vm.SelectedTab.ShouldNotBeNull();
        vm.SelectedTab!.FileName.ShouldBe("PlanA.pdf");

        // Opening same file again should focus existing tab, not duplicate
        await vm.OpenDocumentCommand.ExecuteAsync(null);
        vm.OpenTabs.Count.ShouldBe(1);
    }

    [Fact]
    public async Task CloseTabCommand_RemovesTabAndSelectsAdjacent()
    {
        var vm = CreateSut();
        await vm.OpenFilePathAsync(@"C:\Docs\A.pdf");
        await vm.OpenFilePathAsync(@"C:\Docs\B.pdf");
        vm.OpenTabs.Count.ShouldBe(2);
        vm.SelectedTab!.FileName.ShouldBe("B.pdf");

        vm.CloseActiveTabCommand.Execute(null);
        vm.OpenTabs.Count.ShouldBe(1);
        vm.SelectedTab!.FileName.ShouldBe("A.pdf");

        vm.CloseActiveTabCommand.Execute(null);
        vm.OpenTabs.Count.ShouldBe(0);
        vm.SelectedTab.ShouldBeNull();
    }

    [Fact]
    public async Task ZoomAndRotateCommands_UpdateSelectedTabState()
    {
        var vm = CreateSut();
        await vm.OpenFilePathAsync(@"C:\Docs\Plan.pdf");

        vm.ZoomInCommand.Execute(null);
        vm.SelectedTab!.ZoomPercent.ShouldBe(125.0);
        vm.StatusZoomText.ShouldBe("125%");

        vm.ResetZoomCommand.Execute(null);
        vm.SelectedTab.ZoomPercent.ShouldBe(100.0);

        vm.RotateClockwiseCommand.Execute(null);
        vm.SelectedTab.RotationDegrees.ShouldBe(90);
    }

    [Fact]
    public void SelectLeftPanelCommand_SwitchesAndTogglesVisibility()
    {
        var vm = CreateSut();
        vm.IsLeftPanelVisible.ShouldBeTrue();
        vm.ActiveLeftPanel.Kind.ShouldBe(WorkspacePanelKind.Thumbnails);

        vm.SelectLeftPanelCommand.Execute(WorkspacePanelKind.Layers);
        vm.ActiveLeftPanel.Kind.ShouldBe(WorkspacePanelKind.Layers);
        vm.IsLeftPanelVisible.ShouldBeTrue();

        // Clicking active panel again collapses it
        vm.SelectLeftPanelCommand.Execute(WorkspacePanelKind.Layers);
        vm.IsLeftPanelVisible.ShouldBeFalse();
    }

    private sealed class StubDocumentService : IDocumentService
    {
        public Task<DocumentTabModel> OpenDocumentAsync(string filePath, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(new DocumentTabModel
            {
                FileName = Path.GetFileName(filePath),
                FilePath = filePath,
                FileSizeBytes = 1024,
                CurrentPage = 1,
                TotalPages = 1,
                ZoomPercent = 100.0
            });
        }
    }

    private sealed class StubFileDialogService(string? path) : IFileDialogService
    {
        public string? ShowOpenPdfDialog() => path;
    }

    private sealed class StubLogService : IWorkspaceLogService
    {
        public void Info(string message) { }
        public void Warning(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }
}
