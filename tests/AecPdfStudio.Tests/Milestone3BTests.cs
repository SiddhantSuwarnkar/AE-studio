using System.Text;
using AecPdfStudio.Core.Annotations;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Pdfium;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.Core.Services;
using AecPdfStudio.ViewModels;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class Milestone3BTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PdfSharpPersistenceService _persistence = new();

    public Milestone3BTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioM3B_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task MarkupsList_DefaultGroupingBySubject_BidirectionalSync_Filtering_And_InlineEditing()
    {
        using var vm = CreateMainViewModel();
        await vm.OpenFilePathAsync(@"C:\Docs\Plan.pdf");
        var tab = vm.SelectedTab!;

        vm.MarkupsList.SelectedGroupBy.ShouldBe("Subject");

        var a1 = new AnnotationModel { PageIndex = 0, Subtype = AnnotationSubtype.Rectangle, Subject = "Flooring", Author = "Alice", Status = "Accepted", Contents = "Tile", BoundsPdf = new PdfRect(10, 10, 40, 40) };
        var a2 = new AnnotationModel { PageIndex = 0, Subtype = AnnotationSubtype.Rectangle, Subject = "Flooring", Author = "Bob", Status = "None", Contents = "Carpet", BoundsPdf = new PdfRect(60, 10, 40, 40) };
        var a3 = new AnnotationModel { PageIndex = 0, Subtype = AnnotationSubtype.Ellipse, Subject = "Glazing", Author = "Alice", Status = "Completed", Contents = "Mullion", BoundsPdf = new PdfRect(120, 10, 40, 40) };
        tab.AddAnnotation(a1);
        tab.AddAnnotation(a2);
        tab.AddAnnotation(a3);

        vm.MarkupsList.FilteredItems.Count.ShouldBe(3);

        // Group property mapping
        MarkupsListViewModel.GetGroupPropertyName("Subject").ShouldBe(nameof(AnnotationItemViewModel.Subject));
        MarkupsListViewModel.GetGroupPropertyName("Date").ShouldBe(nameof(AnnotationItemViewModel.DateGroupKey));
        MarkupsListViewModel.GetGroupPropertyName("Color").ShouldBe(nameof(AnnotationItemViewModel.ColorHex));
        MarkupsListViewModel.GetGroupPropertyName("Layer").ShouldBe(nameof(AnnotationItemViewModel.LayerName));
        MarkupsListViewModel.GetGroupPropertyName("Space").ShouldBe(nameof(AnnotationItemViewModel.SpaceDisplay));
        MarkupsListViewModel.GetGroupPropertyName("None").ShouldBeNull();

        // Canvas selection -> MarkupsList.SelectedRow
        tab.SelectSingleAnnotation(tab.Annotations[1]);
        vm.MarkupsList.SelectedRow.ShouldBe(tab.Annotations[1]);

        // MarkupsList.SelectedRow -> Canvas selection + NavigateToMarkupRequested
        AnnotationItemViewModel? navigatedTo = null;
        vm.NavigateToMarkupRequested += item => navigatedTo = item;
        vm.MarkupsList.SelectedRow = tab.Annotations[2];
        tab.SelectedAnnotations.ShouldContain(tab.Annotations[2]);
        navigatedTo.ShouldBe(tab.Annotations[2]);

        // Inline editing updates Model, IsModified, and IsAppearanceDirty
        tab.IsModified = false;
        tab.Annotations[2].Contents = "Updated Mullion Spec";
        tab.IsModified.ShouldBeTrue();
        tab.Annotations[2].Model.IsAppearanceDirty.ShouldBeTrue();

        // Filters work together and ClearFilters restores all rows
        vm.MarkupsList.SelectedAuthorFilter = "Alice";
        vm.MarkupsList.FilteredItems.Count.ShouldBe(2);
        vm.MarkupsList.SelectedSubjectFilter = "Glazing";
        vm.MarkupsList.FilteredItems.Count.ShouldBe(1);
        vm.MarkupsList.ClearFiltersCommand.Execute(null);
        vm.MarkupsList.FilteredItems.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Phase3MarkupsList_TypeAndPageFilters_TextEditUndoRedoAndActivation()
    {
        using var vm = CreateMainViewModel();
        await vm.OpenFilePathAsync(@"C:\Docs\Phase3.pdf");
        var tab = vm.SelectedTab!;

        tab.AddAnnotation(new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Rectangle,
            Subject = "Walls",
            Author = "Alice",
            Contents = "Wall note",
            Status = "None",
            BoundsPdf = new PdfRect(10, 10, 40, 40)
        });
        tab.AddAnnotation(new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Note,
            Subject = "Notes",
            Author = "Bob",
            Contents = "Second note",
            Status = "Accepted",
            BoundsPdf = new PdfRect(60, 10, 40, 40)
        });

        vm.MarkupsList.TypeOptions.ShouldContain("Rectangle");
        vm.MarkupsList.TypeOptions.ShouldContain("Note");
        vm.MarkupsList.SelectedTypeFilter = "Rectangle";
        vm.MarkupsList.FilteredItems.Count.ShouldBe(1);
        vm.MarkupsList.SelectedTypeFilter = "All";
        vm.MarkupsList.SelectedPageFilter = "1";
        vm.MarkupsList.FilteredItems.Count.ShouldBe(2);

        var row = vm.MarkupsList.FilteredItems.Single(a => a.Subject == "Walls");
        vm.MarkupsList.CommitTextEdit(row, AnnotationTextField.Subject, row.Subject, "Updated Subject");
        row.Subject.ShouldBe("Updated Subject");

        tab.Undo();
        tab.Annotations.Single(a => a.Id == row.Id).Subject.ShouldBe("Walls");
        tab.Redo();
        tab.Annotations.Single(a => a.Id == row.Id).Subject.ShouldBe("Updated Subject");

        AnnotationItemViewModel? activated = null;
        vm.MarkupsList.MarkupActivated += item => activated = item;
        vm.MarkupsList.ActivateMarkup(row);
        activated.ShouldBe(row);
    }

    [Fact]
    public async Task ThreeDModels_JavaScriptActions_And_PageLabels_AreDetectedAndNeverFabricated()
    {
        // 1. Plain 2D PDF without 3D or JS -> empty collections
        var plainPdf = Path.Combine(_tempDir, "plain.pdf");
        using (var doc = new PdfDocument()) { doc.AddPage(); doc.Save(plainPdf); }
        var plainData = await _persistence.LoadReviewDataAsync(plainPdf);
        plainData.ThreeDNodes!.Count.ShouldBe(0);
        plainData.JavaScriptEntries!.Count.ShouldBe(0);
        plainData.PageLabels!.ShouldBe(["1"]);

        // 2. PDF with PageLabels, /3D annotation, and /Names/JavaScript + /OpenAction
        var richPdf = Path.Combine(_tempDir, "rich_3d_js.pdf");
        using (var doc = new PdfDocument())
        {
            var p1 = doc.AddPage();
            var p2 = doc.AddPage();

            // PageLabels: 0 -> "A-1", 1 -> "A-2"
            var labelRange = new PdfDictionary(doc);
            labelRange.Elements["/S"] = new PdfName("/D");
            labelRange.Elements["/P"] = new PdfString("A-");
            labelRange.Elements["/St"] = new PdfInteger(1);
            var pl = new PdfDictionary(doc);
            pl.Elements["/Nums"] = new PdfArray(doc, new PdfInteger(0), labelRange);
            doc.Internals.Catalog.Elements["/PageLabels"] = pl;

            // 3D Annotation
            var d3d = new PdfDictionary(doc);
            d3d.Elements["/Type"] = new PdfName("/3D");
            d3d.Elements["/Subtype"] = new PdfName("/PRC");
            var annot3d = new PdfDictionary(doc);
            annot3d.Elements["/Type"] = new PdfName("/Annot");
            annot3d.Elements["/Subtype"] = new PdfName("/3D");
            annot3d.Elements["/T"] = new PdfString("StructuralFrame");
            annot3d.Elements["/3DD"] = d3d;
            doc.Internals.AddObject(annot3d);
            p1.Elements["/Annots"] = new PdfArray(doc, annot3d.Reference!);

            // Document-level JavaScript OpenAction
            var jsAct = new PdfDictionary(doc);
            jsAct.Elements["/S"] = new PdfName("/JavaScript");
            jsAct.Elements["/JS"] = new PdfString("app.alert('Hello');");
            doc.Internals.Catalog.Elements["/OpenAction"] = jsAct;

            doc.Save(richPdf);
        }

        var richData = await _persistence.LoadReviewDataAsync(richPdf);
        richData.PageLabels!.ShouldBe(["A-1", "A-2"]);
        richData.ThreeDNodes!.Count.ShouldBe(1);
        richData.ThreeDNodes[0].Name.ShouldBe("StructuralFrame");
        richData.ThreeDNodes[0].Format.ShouldBe("PRC");
        richData.JavaScriptEntries!.Count.ShouldBe(1);
        richData.JavaScriptEntries[0].Name.ShouldBe("OpenAction");
        richData.JavaScriptEntries[0].ScriptPreview.ShouldContain("app.alert");
        richData.JavaScriptEntries[0].IsExecutionSupported.ShouldBeFalse();
    }

    [Fact]
    public async Task FloorPlanPdf_MarkupsList_GroupsBySubject_WithRealData()
    {
        const string floorPlanPath = @"C:\Users\Admin\Downloads\Floor_Plan.pdf";
        if (!File.Exists(floorPlanPath)) return;

        using var engine = new PdfiumEngineService();
        var docService = new DocumentService(engine, _persistence, new FakeLog());
        var model = await docService.OpenDocumentAsync(floorPlanPath);
        using var tab = new DocumentTabViewModel(model);

        var ml = new MarkupsListViewModel(_persistence, new FakeSaveDialog(), new FakeNotify());
        ml.AttachDocument(tab);

        ml.SelectedGroupBy.ShouldBe("Subject");
        ml.FilteredItems.Count.ShouldBe(tab.Annotations.Count);
        ml.FilteredItems.ShouldContain(a => a.Subject == "Flooring");
        ml.FilteredItems.ShouldContain(a => a.Subject == "Vertical Paneling");
        ml.FilteredItems.ShouldContain(a => a.Subject == "Glazing");
        ml.FilteredItems.ShouldContain(a => a.LayerName == "Flooring");
        ml.ThreeDNodes.Count.ShouldBe(0);
        ml.JavaScriptEntries.Count.ShouldBe(0);

        // Simulate WPF TwoWay ComboBox clearing selection when OptionLists reset
        ml.SelectedAuthorFilter = null!;
        ml.SelectedSubjectFilter = null!;
        ml.SelectedLayerFilter = null!;
        ml.RefreshFilter();
        ml.FilteredItems.Count.ShouldBe(tab.Annotations.Count);
    }

    [Fact]
    public async Task FloorPlanPdf_AllFiveLayers_TogglePdfiumRenderedOutputIndependently()
    {
        const string floorPlanPath = @"C:\Users\Admin\Downloads\Floor_Plan.pdf";
        if (!File.Exists(floorPlanPath)) return;

        using var engine = new PdfiumEngineService();
        var docService = new DocumentService(engine, _persistence, new FakeLog());
        var model = await docService.OpenDocumentAsync(floorPlanPath);
        using var tab = new DocumentTabViewModel(model);

        tab.Layers.Count.ShouldBe(5);
        await tab.RenderPageIfNeededAsync(0, 1.0);
        var baseline = (byte[])tab.Pages[0].RenderedBitmap!.BgraPixels.Clone();

        foreach (var layer in tab.Layers)
        {
            layer.IsVisible = false;
            await tab.RefreshPdfLayerVisibilityAsync();
            await tab.RenderPageIfNeededAsync(0, 1.0);
            var hiddenPixels = tab.Pages[0].RenderedBitmap!.BgraPixels;

            int diffHide = 0;
            for (int i = 0; i < baseline.Length; i += 4)
                if (baseline[i] != hiddenPixels[i] || baseline[i + 1] != hiddenPixels[i + 1] || baseline[i + 2] != hiddenPixels[i + 2])
                    diffHide++;

            diffHide.ShouldBeGreaterThan(0, $"Hiding layer '{layer.Name}' must change actual PDFium rendered pixels.");

            layer.IsVisible = true;
            await tab.RefreshPdfLayerVisibilityAsync();
            await tab.RenderPageIfNeededAsync(0, 1.0);
            var restoredPixels = tab.Pages[0].RenderedBitmap!.BgraPixels;
            restoredPixels.SequenceEqual(baseline).ShouldBeTrue($"Restoring layer '{layer.Name}' must restore exact pixels.");
        }
    }

    private static MainViewModel CreateMainViewModel() => new(
        new FakeDocService(),
        new FakePdfEngine(),
        new FakePersistence(),
        new FakeToolChest(),
        new FakeFileDialog(),
        new FakeSaveDialog(),
        new FakePwdPrompt(),
        new FakeNotify(),
        new FakeLog());

    private sealed class FakeDocService : IDocumentService
    {
        public Task<DocumentTabModel> OpenDocumentAsync(string filePath, string? password = null, CancellationToken cancellationToken = default)
            => Task.FromResult(new DocumentTabModel { FileName = Path.GetFileName(filePath), FilePath = filePath, TotalPages = 1, CurrentPage = 1, ZoomPercent = 100.0, Pages = [new PdfPageInfo(0, 612, 792)] });
        public Task SaveDocumentAsync(string sourcePath, string targetPath, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakePdfEngine : IPdfEngineService
    {
        public Task<IPdfDocumentSession> OpenDocumentAsync(string filePath, string? password = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IPdfDocumentSession> OpenMemoryDocumentAsync(byte[] pdfBytes, string? password = null, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task FlattenDocumentAsync(string sourcePath, string targetPath, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Dispose() { }
    }

    private sealed class FakePersistence : IPdfPersistenceService
    {
        public Task<PdfLoadedReviewData> LoadReviewDataAsync(string filePath, string? password = null, CancellationToken cancellationToken = default) => Task.FromResult(new PdfLoadedReviewData([], []));
        public Task SaveReviewDataAsync(string sourcePath, string targetPath, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ExportMarkupsCsvAsync(string csvPath, IReadOnlyList<AnnotationModel> annotations, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ExportMarkupSummaryPdfAsync(string pdfPath, string documentName, IReadOnlyList<AnnotationModel> annotations, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<byte[]> BuildLayerFilteredPdfBytesAsync(string sourcePath, string? password, IReadOnlyList<AnnotationModel> annotations, IReadOnlyList<PdfLayerModel> layers, bool forPrint, bool forExport, CancellationToken ct = default) => Task.FromResult(Array.Empty<byte>());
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
    private sealed class FakeSaveDialog : ISaveFileDialogService { public string? ShowSaveFileDialog(string d, string f, string t) => null; public string? ShowOpenImageDialog() => null; public string? PromptForText(string t, string p, string d = "") => null; }
    private sealed class FakePwdPrompt : IPasswordPromptService { public string? PromptForPassword(string f, bool r) => null; }
    private sealed class FakeNotify : IUserNotificationService { public void ShowError(string t, string m) { } }
    private sealed class FakeLog : IWorkspaceLogService { public void Info(string m) { } public void Warning(string m) { } public void Error(string m, Exception? e = null) { } }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }
}
