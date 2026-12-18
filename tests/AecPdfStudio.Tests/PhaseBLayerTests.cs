using System.Text;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Pdfium;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.Core.Services;
using AecPdfStudio.ViewModels;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class PhaseBLayerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PdfSharpPersistenceService _persistence = new();

    public PhaseBLayerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioPhaseB_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task LayerVisibility_ChangesActualPdfiumPageContentRendering_AndMultipleOcgsToggleIndependently()
    {
        var pdfPath = CreateTwoLayerVectorPdf("two_layers.pdf", out var obj1, out var obj2);
        using var engine = new PdfiumEngineService();
        using var session = await engine.OpenDocumentAsync(pdfPath);
        var loaded = await _persistence.LoadReviewDataAsync(pdfPath);
        loaded.Layers.Count.ShouldBe(2);

        // Baseline: both L1 (red box) and L2 (blue box) visible
        var bothOn = (await session.RenderPageAsync(0, 300, 400, 0)).BgraPixels;

        // Turn OFF L1 only -> PDFium page bitmap must change
        loaded.Layers[0].IsVisible = false;
        await session.ApplyLayerVisibilityAsync(loaded.Layers);
        var l1Off = (await session.RenderPageAsync(0, 300, 400, 0)).BgraPixels;
        l1Off.SequenceEqual(bothOn).ShouldBeFalse("Hiding OCG 1 must hide its PDF vector content.");

        // Turn OFF L2 as well -> PDFium page bitmap must change again (now blank white)
        loaded.Layers[1].IsVisible = false;
        await session.ApplyLayerVisibilityAsync(loaded.Layers);
        var bothOff = (await session.RenderPageAsync(0, 300, 400, 0)).BgraPixels;
        bothOff.SequenceEqual(l1Off).ShouldBeFalse("Hiding OCG 2 must independently hide its PDF vector content.");

        // Turn L1 back ON while L2 stays OFF
        loaded.Layers[0].IsVisible = true;
        await session.ApplyLayerVisibilityAsync(loaded.Layers);
        var l1OnL2Off = (await session.RenderPageAsync(0, 300, 400, 0)).BgraPixels;
        l1OnL2Off.SequenceEqual(bothOff).ShouldBeFalse();
        l1OnL2Off.SequenceEqual(bothOn).ShouldBeFalse();

        loaded.Layers[0].PdfObjectNumber.ShouldBe(obj1);
        loaded.Layers[1].PdfObjectNumber.ShouldBe(obj2);
    }

    [Fact]
    public async Task LockedLayer_BlocksDeleteGroupUngroupAndStyleEdits_WhileRemainingVisible_AndUnlockRestoresEditability()
    {
        using var vm = CreateMainViewModel();
        await vm.OpenFilePathAsync(@"C:\Docs\Plan.pdf");
        var tab = vm.SelectedTab!;

        var layer = tab.AddLayer("Structural");
        var a1 = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Rectangle,
            Subject = "Wall",
            LayerId = layer.Id,
            LayerName = layer.Name,
            BoundsPdf = new PdfRect(50, 500, 100, 50),
            Style = new AnnotationStyle { StrokeColorHex = "#E53935", LineWidth = 2.0 }
        };
        var a2 = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Ellipse,
            Subject = "Column",
            LayerId = layer.Id,
            LayerName = layer.Name,
            BoundsPdf = new PdfRect(200, 500, 60, 60),
            Style = new AnnotationStyle { StrokeColorHex = "#1E88E5", LineWidth = 2.0 }
        };
        tab.AddAnnotation(a1);
        tab.AddAnnotation(a2);

        // Lock layer
        layer.IsLocked = true;

        // Visible must remain true
        tab.Annotations[0].IsVisible.ShouldBeTrue();
        tab.Annotations[0].IsEffectivelyLocked.ShouldBeTrue();
        tab.Annotations[0].IsEditable.ShouldBeFalse();

        // Select both -> Group must be blocked
        tab.SelectedAnnotations.Clear();
        tab.SelectedAnnotations.Add(tab.Annotations[0]);
        tab.SelectedAnnotations.Add(tab.Annotations[1]);
        tab.GroupSelected();
        tab.Annotations[0].GroupId.ShouldBeNull();

        // Delete must be blocked
        tab.DeleteSelectedAnnotations();
        tab.Annotations.Count.ShouldBe(2);

        // Style edit & Format Painter must be blocked
        vm.ActiveStyle = new AnnotationStyle { StrokeColorHex = "#43A047", LineWidth = 6.0 };
        vm.ApplyActiveStyleToSelection();
        tab.Annotations[0].Model.Style.StrokeColorHex.ShouldBe("#E53935");

        // Unlock restores editing capability
        layer.IsLocked = false;
        tab.Annotations[0].IsEffectivelyLocked.ShouldBeFalse();
        tab.Annotations[0].IsEditable.ShouldBeTrue();

        tab.GroupSelected();
        tab.Annotations[0].GroupId.ShouldNotBeNullOrEmpty();

        tab.UngroupSelected();
        tab.Annotations[0].GroupId.ShouldBeNull();

        tab.DeleteSelectedAnnotations();
        tab.Annotations.Count.ShouldBe(0);
    }

    [Fact]
    public async Task ActiveMarkupLayer_AssignedToNewMarkups_AndPersistsAcrossSaveAndReopen()
    {
        var pdfPath = CreateTwoLayerVectorPdf("active_layer.pdf", out _, out _);
        var savedPath = Path.Combine(_tempDir, "active_layer_saved.pdf");

        using var engine = new PdfiumEngineService();
        var docService = new DocumentService(engine, _persistence, new FakeLog());
        var model = await docService.OpenDocumentAsync(pdfPath);
        using var tab = new DocumentTabViewModel(model);

        tab.ActiveMarkupLayer = tab.Layers[1]; // Layer 2
        tab.Layers[1].IsActiveMarkupLayer.ShouldBeTrue();

        var newAnnot = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Rectangle,
            Subject = "ActiveLayerBox",
            BoundsPdf = new PdfRect(80, 400, 100, 50),
            LayerId = tab.ActiveMarkupLayer.Id,
            LayerName = tab.ActiveMarkupLayer.Name,
            IsVisible = tab.ActiveMarkupLayer.IsVisible
        };
        tab.AddAnnotation(newAnnot);

        await docService.SaveDocumentAsync(pdfPath, savedPath, [.. tab.Annotations.Select(a => a.Model)], [.. tab.Layers.Select(l => l.Model)]);

        var reopened = await _persistence.LoadReviewDataAsync(savedPath);
        reopened.Annotations.Count.ShouldBe(1);
        reopened.Annotations[0].LayerName.ShouldBe("Layer 2");
    }

    [Fact]
    public async Task AllowPrint_And_AllowExport_ExcludeDisabledLayers_WithoutChangingScreenVisibility()
    {
        var pdfPath = CreateTwoLayerVectorPdf("print_export.pdf", out _, out _);
        var csvPath = Path.Combine(_tempDir, "export.csv");
        var summaryPath = Path.Combine(_tempDir, "summary.pdf");

        var loaded = await _persistence.LoadReviewDataAsync(pdfPath);
        var l1 = loaded.Layers[0]; // AllowPrint = false
        var l2 = loaded.Layers[1]; // AllowExport = false
        l1.AllowPrint = false;
        l2.AllowExport = false;

        // Both remain visible on screen!
        l1.IsVisible.ShouldBeTrue();
        l2.IsVisible.ShouldBeTrue();

        var a1 = new AnnotationModel { PageIndex = 0, Subtype = AnnotationSubtype.Rectangle, Subject = "NoPrintAnnot", LayerId = l1.Id, LayerName = l1.Name, BoundsPdf = new PdfRect(20, 20, 40, 40) };
        var a2 = new AnnotationModel { PageIndex = 0, Subtype = AnnotationSubtype.Rectangle, Subject = "NoExportAnnot", LayerId = l2.Id, LayerName = l2.Name, BoundsPdf = new PdfRect(80, 20, 40, 40) };

        // 1. Print-filtered PDF excludes Layer 1 (AllowPrint=false) while keeping Layer 2 (AllowPrint=true)
        var printBytes = await _persistence.BuildLayerFilteredPdfBytesAsync(pdfPath, null, [a1, a2], loaded.Layers, forPrint: true, forExport: false);
        using var engine = new PdfiumEngineService();
        using (var printSession = await engine.OpenMemoryDocumentAsync(printBytes))
        {
            var printImg = (await printSession.RenderPageAsync(0, 300, 400, 0, renderAnnotations: true)).BgraPixels;
            // Layer 1 only reference:
            loaded.Layers[0].IsVisible = false;
            var expectedBytes = await _persistence.BuildLayerFilteredPdfBytesAsync(pdfPath, null, [a2], loaded.Layers, forPrint: false, forExport: false);
            using var expectedSession = await engine.OpenMemoryDocumentAsync(expectedBytes);
            var expectedImg = (await expectedSession.RenderPageAsync(0, 300, 400, 0, renderAnnotations: true)).BgraPixels;
            printImg.SequenceEqual(expectedImg).ShouldBeTrue();
        }

        // Restore visibility
        l1.IsVisible = true;
        l2.IsVisible = true;

        // 2. Export-filtered PDF excludes Layer 2 (AllowExport=false)
        var exportBytes = await _persistence.BuildLayerFilteredPdfBytesAsync(pdfPath, null, [a1, a2], loaded.Layers, forPrint: false, forExport: true);
        var tempExportPdf = Path.Combine(_tempDir, "export_check.pdf");
        await File.WriteAllBytesAsync(tempExportPdf, exportBytes);
        var exportLoaded = await _persistence.LoadReviewDataAsync(tempExportPdf);
        exportLoaded.Annotations.ShouldContain(a => a.Subject == "NoPrintAnnot");
        exportLoaded.Annotations.ShouldNotContain(a => a.Subject == "NoExportAnnot");

        // 3. MarkupsListViewModel.GetExportableAnnotations excludes AllowExport=false without changing FilteredItems
        using var vm = CreateMainViewModel();
        await vm.OpenFilePathAsync(@"C:\Docs\Plan.pdf");
        var tab = vm.SelectedTab!;
        var vmL1 = tab.AddLayer("L1");
        var vmL2 = tab.AddLayer("L2");
        vmL2.AllowExport = false;
        tab.AddAnnotation(new AnnotationModel { PageIndex = 0, Subtype = AnnotationSubtype.Rectangle, Subject = "Exportable", LayerId = vmL1.Id, LayerName = vmL1.Name, BoundsPdf = new PdfRect(10, 10, 30, 30) });
        tab.AddAnnotation(new AnnotationModel { PageIndex = 0, Subtype = AnnotationSubtype.Rectangle, Subject = "BlockedExport", LayerId = vmL2.Id, LayerName = vmL2.Name, BoundsPdf = new PdfRect(50, 10, 30, 30) });

        vm.MarkupsList.FilteredItems.Count.ShouldBe(2);
        var exportable = vm.MarkupsList.GetExportableAnnotations();
        exportable.Count.ShouldBe(1);
        exportable[0].Subject.ShouldBe("Exportable");

        await _persistence.ExportMarkupsCsvAsync(csvPath, exportable);
        var csv = await File.ReadAllTextAsync(csvPath);
        csv.ShouldContain("Exportable");
        csv.ShouldNotContain("BlockedExport");

        await _persistence.ExportMarkupSummaryPdfAsync(summaryPath, "Plan.pdf", exportable);
        File.Exists(summaryPath).ShouldBeTrue();
    }

    [Fact]
    public async Task LayerConfig_And_OcgReferences_And_PageContent_SurviveSaveAndReopen()
    {
        var pdfPath = CreateTwoLayerVectorPdf("persist_full.pdf", out var obj1, out var obj2);
        var savedPath = Path.Combine(_tempDir, "persist_full_saved.pdf");

        var loaded = await _persistence.LoadReviewDataAsync(pdfPath);
        loaded.Layers[0].IsVisible = false;
        loaded.Layers[0].IsLocked = true;
        loaded.Layers[1].AllowPrint = false;
        loaded.Layers[1].AllowExport = false;

        var annot = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Note,
            Subject = "ExistingNote",
            LayerId = loaded.Layers[0].Id,
            LayerName = loaded.Layers[0].Name,
            BoundsPdf = new PdfRect(120, 600, 24, 24)
        };

        await _persistence.SaveReviewDataAsync(pdfPath, savedPath, [annot], loaded.Layers);

        // Verify original OCG object numbers & page /Resources/Properties remain intact
        using (var raw = PdfReader.Open(savedPath, PdfDocumentOpenMode.Import))
        {
            var props = raw.Pages[0].Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/Properties");
            (props!.Elements["/L1"] as PdfReference)!.ObjectNumber.ShouldBe(obj1);
            (props.Elements["/L2"] as PdfReference)!.ObjectNumber.ShouldBe(obj2);
        }

        // Verify reopened state
        var reopened = await _persistence.LoadReviewDataAsync(savedPath);
        reopened.Layers.Count.ShouldBe(2);
        reopened.Layers[0].IsVisible.ShouldBeFalse();
        reopened.Layers[0].IsLocked.ShouldBeTrue();
        reopened.Layers[1].AllowPrint.ShouldBeFalse();
        reopened.Layers[1].AllowExport.ShouldBeFalse();
        reopened.Annotations.Count.ShouldBe(1);
        reopened.Annotations[0].LayerName.ShouldBe("Layer 1");
    }

    private string CreateTwoLayerVectorPdf(string fileName, out int obj1, out int obj2)
    {
        var path = Path.Combine(_tempDir, fileName);
        using var doc = new PdfDocument();
        var page = doc.AddPage();

        var ocg1 = new PdfDictionary(doc);
        ocg1.Elements["/Type"] = new PdfName("/OCG");
        ocg1.Elements["/Name"] = new PdfString("Layer 1");
        doc.Internals.AddObject(ocg1);
        obj1 = ocg1.Reference!.ObjectNumber;

        var ocg2 = new PdfDictionary(doc);
        ocg2.Elements["/Type"] = new PdfName("/OCG");
        ocg2.Elements["/Name"] = new PdfString("Layer 2");
        doc.Internals.AddObject(ocg2);
        obj2 = ocg2.Reference!.ObjectNumber;

        var props = new PdfDictionary(doc);
        props.Elements["/L1"] = ocg1.Reference!;
        props.Elements["/L2"] = ocg2.Reference!;
        var res = new PdfDictionary(doc);
        res.Elements["/Properties"] = props;
        page.Elements["/Resources"] = res;

        // Draw two distinct filled rectangles inside /OC /L1 and /OC /L2 BDC..EMC blocks
        var contentStream = """
            /OC /L1 BDC
            1 0 0 rg
            50 550 150 150 re f
            EMC
            /OC /L2 BDC
            0 0 1 rg
            250 300 150 150 re f
            EMC
            """;
        var contentDict = new PdfDictionary(doc);
        contentDict.CreateStream(Encoding.ASCII.GetBytes(contentStream));
        doc.Internals.AddObject(contentDict);
        page.Elements["/Contents"] = contentDict.Reference!;

        var ocgs = new PdfArray(doc);
        ocgs.Elements.Add(ocg1.Reference!);
        ocgs.Elements.Add(ocg2.Reference!);
        var onArr = new PdfArray(doc);
        onArr.Elements.Add(ocg1.Reference!);
        onArr.Elements.Add(ocg2.Reference!);
        var orderArr = new PdfArray(doc);
        orderArr.Elements.Add(ocg1.Reference!);
        orderArr.Elements.Add(ocg2.Reference!);

        var dDict = new PdfDictionary(doc);
        dDict.Elements["/BaseState"] = new PdfName("/ON");
        dDict.Elements["/ON"] = onArr;
        dDict.Elements["/Order"] = orderArr;

        var ocProps = new PdfDictionary(doc);
        ocProps.Elements["/OCGs"] = ocgs;
        ocProps.Elements["/D"] = dDict;
        doc.Internals.Catalog.Elements["/OCProperties"] = ocProps;

        doc.Save(path);
        return path;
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
