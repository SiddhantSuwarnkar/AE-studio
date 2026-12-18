using AecPdfStudio.Core.Annotations;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using AecPdfStudio.ViewModels;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class AnnotationAndCoordinateTests
{
    [Theory]
    [InlineData(0, 100.0)]
    [InlineData(90, 100.0)]
    [InlineData(180, 150.0)]
    [InlineData(270, 75.0)]
    [InlineData(0, 250.0)]
    public void PdfCoordinateTransform_PointAndRectRoundTrip_SucceedsAcrossRotationsAndZooms(int rotationDegrees, double zoomPercent)
    {
        const double pageW = 612;
        const double pageH = 792;
        var original = new PdfPoint(145.5, 520.25);

        var screen = PdfCoordinateTransform.PdfToScreen(original, pageW, pageH, zoomPercent, rotationDegrees);
        var roundTrip = PdfCoordinateTransform.ScreenToPdf(screen.X, screen.Y, pageW, pageH, zoomPercent, rotationDegrees);

        roundTrip.X.ShouldBe(original.X, 0.01);
        roundTrip.Y.ShouldBe(original.Y, 0.01);

        var rect = new PdfRect(100, 200, 180, 90);
        var screenRect = PdfCoordinateTransform.PdfRectToScreen(rect, pageW, pageH, zoomPercent, rotationDegrees);
        var rectBack = PdfCoordinateTransform.ScreenRectToPdf(screenRect.X, screenRect.Y, screenRect.Width, screenRect.Height, pageW, pageH, zoomPercent, rotationDegrees);

        rectBack.X.ShouldBe(rect.X, 0.01);
        rectBack.Y.ShouldBe(rect.Y, 0.01);
        rectBack.Width.ShouldBe(rect.Width, 0.01);
        rectBack.Height.ShouldBe(rect.Height, 0.01);
    }

    [Fact]
    public void All21AnnotationSubtypes_CanBeCreatedSelectedMovedResizedStyledAndDeleted()
    {
        var tab = CreateTab();
        var allSubtypes = Enum.GetValues<AnnotationSubtype>();
        allSubtypes.Length.ShouldBe(21);

        foreach (var subtype in allSubtypes)
        {
            var model = new AnnotationModel
            {
                PageIndex = 0,
                Subtype = subtype,
                Subject = subtype.ToString(),
                Contents = $"Test {subtype}",
                BoundsPdf = new PdfRect(50, 500, 120, 40),
                VerticesPdf = [new PdfPoint(50, 500), new PdfPoint(170, 540)],
                InkStrokesPdf = [[new PdfPoint(50, 500), new PdfPoint(90, 520), new PdfPoint(170, 540)]]
            };
            tab.AddAnnotation(model);
        }

        tab.Annotations.Count.ShouldBe(21);
        tab.UndoRedo.CanUndo.ShouldBeTrue();

        // Select, Move & Resize first item
        var first = tab.Annotations[0];
        tab.SelectSingleAnnotation(first);
        tab.SelectedAnnotations.Count.ShouldBe(1);

        var beforeSnap = AnnotationGeometrySnapshot.Capture(first.Model);
        var oldBounds = first.Model.BoundsPdf;
        var movedResized = new PdfRect(oldBounds.X + 25, oldBounds.Y - 15, oldBounds.Width + 40, oldBounds.Height + 20);
        first.Model.BoundsPdf = movedResized;
        first.Model.RotationDegrees = 15.0;
        var afterSnap = AnnotationGeometrySnapshot.Capture(first.Model);
        tab.UndoRedo.Execute(new TransformAnnotationsCommand([beforeSnap], [afterSnap]));

        first.Model.BoundsPdf.ShouldBe(movedResized);
        first.Model.RotationDegrees.ShouldBe(15.0);

        tab.UndoRedo.Undo();
        first.Model.BoundsPdf.ShouldBe(oldBounds);
        first.Model.RotationDegrees.ShouldBe(0.0);

        tab.UndoRedo.Redo();
        first.Model.BoundsPdf.ShouldBe(movedResized);

        // Delete
        tab.DeleteSelectedAnnotations();
        tab.Annotations.Count.ShouldBe(20);

        tab.UndoRedo.Undo();
        tab.SyncAnnotationsFromModel();
        tab.Annotations.Count.ShouldBe(21);
    }

    [Fact]
    public async Task MainViewModel_DynamicToolbar_FormatPainter_Grouping_CopyPaste_And_MarkupsListSync()
    {
        using var vm = CreateMainViewModel();
        await vm.OpenFilePathAsync(@"C:\Docs\PlanA.pdf");
        await vm.OpenFilePathAsync(@"C:\Docs\PlanB.pdf");

        vm.OpenTabs.Count.ShouldBe(2);
        var tabB = vm.SelectedTab!;
        tabB.FileName.ShouldBe("PlanB.pdf");

        // Dynamic Properties Toolbar switches with tool
        vm.SelectAnnotationToolCommand.Execute(AnnotationSubtype.TextBox);
        vm.IsTextToolbarVisible.ShouldBeTrue();
        vm.IsShapeToolbarVisible.ShouldBeFalse();

        vm.SelectAnnotationToolCommand.Execute(AnnotationSubtype.Rectangle);
        vm.IsTextToolbarVisible.ShouldBeFalse();
        vm.IsShapeToolbarVisible.ShouldBeTrue();

        // Add two markups to PlanB
        var a1 = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Rectangle,
            Subject = "Wall Markup",
            Contents = "Check fire rating",
            Author = "Architect",
            Status = "Accepted",
            BoundsPdf = new PdfRect(40, 400, 100, 60),
            Style = new AnnotationStyle { StrokeColorHex = "#E53935", LineWidth = 4.0, Opacity = 0.8 }
        };
        var a2 = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Ellipse,
            Subject = "Column Check",
            Contents = "Verify pier",
            Author = "Engineer",
            Status = "None",
            BoundsPdf = new PdfRect(200, 400, 80, 80),
            Style = new AnnotationStyle { StrokeColorHex = "#1E88E5", LineWidth = 1.0, Opacity = 1.0 }
        };

        tabB.AddAnnotation(a1);
        tabB.AddAnnotation(a2);

        // Markups List synchronized
        vm.MarkupsList.FilteredItems.Count.ShouldBe(2);

        // Search & Filter in Markups List
        vm.MarkupsList.SearchText = "fire";
        vm.MarkupsList.FilteredItems.Count.ShouldBe(1);
        vm.MarkupsList.FilteredItems[0].Subject.ShouldBe("Wall Markup");
        vm.MarkupsList.SearchText = string.Empty;

        vm.MarkupsList.SelectedStatusFilter = "Accepted";
        vm.MarkupsList.FilteredItems.Count.ShouldBe(1);
        vm.MarkupsList.SelectedStatusFilter = "All";

        vm.MarkupsList.SelectedGroupBy = "Author";
        vm.MarkupsList.FilteredItems.Count.ShouldBe(2);

        // Format Painter from a1 -> a2
        tabB.SelectSingleAnnotation(tabB.Annotations[0]);
        vm.ToggleFormatPainterCommand.Execute(null);
        vm.ActiveCursorTool.ShouldBe("FormatPainter");
        vm.HandleCanvasClickForFormatPainter(tabB.Annotations[1]);
        tabB.Annotations[1].Model.Style.StrokeColorHex.ShouldBe("#E53935");
        tabB.Annotations[1].Model.Style.LineWidth.ShouldBe(4.0);

        // Group & Ungroup
        tabB.Annotations[0].IsSelected = true;
        tabB.Annotations[1].IsSelected = true;
        tabB.SelectedAnnotations.Clear();
        tabB.SelectedAnnotations.Add(tabB.Annotations[0]);
        tabB.SelectedAnnotations.Add(tabB.Annotations[1]);

        vm.GroupSelectedCommand.Execute(null);
        tabB.Annotations[0].GroupId.ShouldNotBeNullOrEmpty();
        tabB.Annotations[0].GroupId.ShouldBe(tabB.Annotations[1].GroupId);

        vm.UngroupSelectedCommand.Execute(null);
        tabB.Annotations[0].GroupId.ShouldBeNull();

        // Copy / Paste / Paste in Place
        vm.CopySelectedCommand.Execute(null);
        vm.PasteCommand.Execute(null);
        tabB.Annotations.Count.ShouldBe(4);
        vm.PasteInPlaceCommand.Execute(null);
        tabB.Annotations.Count.ShouldBe(6);

        // Multi-tab isolation: PlanA should still have 0 annotations
        vm.SelectedTab = vm.OpenTabs[0];
        vm.SelectedTab.FileName.ShouldBe("PlanA.pdf");
        vm.SelectedTab.Annotations.Count.ShouldBe(0);
        vm.MarkupsList.FilteredItems.Count.ShouldBe(0);
    }

    private static DocumentTabViewModel CreateTab()
    {
        return new DocumentTabViewModel(new DocumentTabModel
        {
            FileName = "Test.pdf",
            FilePath = @"C:\Docs\Test.pdf",
            TotalPages = 1,
            CurrentPage = 1,
            ZoomPercent = 100.0,
            Pages = [new PdfPageInfo(0, 612, 792)]
        });
    }

    private static MainViewModel CreateMainViewModel()
    {
        return new MainViewModel(
            new FakeDocService(),
            new FakePdfEngine(),
            new FakePersistence(),
            new FakeToolChest(),
            new FakeFileDialog(),
            new FakeSaveDialog(),
            new FakePwdPrompt(),
            new FakeNotify(),
            new FakeLog());
    }

    private sealed class FakeDocService : IDocumentService
    {
        public Task<DocumentTabModel> OpenDocumentAsync(string filePath, string? password = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new DocumentTabModel
            {
                FileName = Path.GetFileName(filePath),
                FilePath = filePath,
                TotalPages = 2,
                CurrentPage = 1,
                ZoomPercent = 100.0,
                Pages = [new PdfPageInfo(0, 612, 792), new PdfPageInfo(1, 612, 792)]
            });
        public Task SaveDocumentAsync(string sourcePath, string targetPath, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class FakePdfEngine : IPdfEngineService
    {
        public Task<IPdfDocumentSession> OpenDocumentAsync(string filePath, string? password = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task<IPdfDocumentSession> OpenMemoryDocumentAsync(byte[] pdfBytes, string? password = null, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
        public Task FlattenDocumentAsync(string sourcePath, string targetPath, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Dispose() { }
    }

    private sealed class FakePersistence : IPdfPersistenceService
    {
        public Task<PdfLoadedReviewData> LoadReviewDataAsync(string filePath, string? password = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new PdfLoadedReviewData([], []));
        public Task SaveReviewDataAsync(string sourcePath, string targetPath, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ExportMarkupsCsvAsync(string csvPath, IReadOnlyList<AnnotationModel> annotations, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ExportMarkupSummaryPdfAsync(string pdfPath, string documentName, IReadOnlyList<AnnotationModel> annotations, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<byte[]> BuildLayerFilteredPdfBytesAsync(string sourcePath, string? password, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, bool forPrint, bool forExport, CancellationToken ct = default)
            => Task.FromResult(Array.Empty<byte>());
    }

    private sealed class FakeToolChest : IToolChestService
    {
        public Task<IReadOnlyList<ToolSetModel>> LoadToolSetsAsync(CancellationToken ct = default) => Task.FromResult<IReadOnlyList<ToolSetModel>>([]);
        public Task<ToolSetModel> CreateToolSetAsync(string name, string category = "Custom", CancellationToken ct = default) => Task.FromResult(new ToolSetModel { Name = name });
        public Task RenameToolSetAsync(string toolSetId, string newName, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeleteToolSetAsync(string toolSetId, CancellationToken ct = default) => Task.CompletedTask;
        public Task<ToolChestPresetModel> AddPresetAsync(ToolChestPresetModel preset, CancellationToken ct = default) => Task.FromResult(preset);
        public Task UpdatePresetAsync(ToolChestPresetModel preset, CancellationToken ct = default) => Task.CompletedTask;
        public Task DeletePresetAsync(string presetId, CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeFileDialog : IFileDialogService { public string? ShowOpenPdfDialog() => null; }
    private sealed class FakeSaveDialog : ISaveFileDialogService
    {
        public string? ShowSaveFileDialog(string defaultFileName, string filter, string title) => null;
        public string? ShowOpenImageDialog() => null;
        public string? PromptForText(string title, string prompt, string defaultText = "") => null;
    }
    private sealed class FakePwdPrompt : IPasswordPromptService { public string? PromptForPassword(string fileName, bool isRetry) => null; }
    private sealed class FakeNotify : IUserNotificationService { public void ShowError(string title, string message) { } }
    private sealed class FakeLog : IWorkspaceLogService { public void Info(string message) { } public void Warning(string message) { } public void Error(string message, Exception? exception = null) { } }
}
