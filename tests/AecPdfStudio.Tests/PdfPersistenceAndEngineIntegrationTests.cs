using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Pdfium;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.Core.Storage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class PdfPersistenceAndEngineIntegrationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PdfSharpPersistenceService _persistence = new();

    public PdfPersistenceAndEngineIntegrationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioIntTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task RoundTrip_All21Subtypes_PersistInPdfAndRenderInIndependentPdfiumEngine()
    {
        var sourcePdf = CreateBlankPdf("base.pdf", 612, 792, withSampleText: true);
        var savedPdf = Path.Combine(_tempDir, "roundtrip_all21.pdf");

        using var engine = new PdfiumEngineService();
        byte[] blankPixels;
        using (var baseSession = await engine.OpenDocumentAsync(sourcePdf))
        {
            var baseBmp = await baseSession.RenderPageAsync(0, 612, 792, 0, renderAnnotations: true);
            blankPixels = baseBmp.BgraPixels;
        }

        var allSubtypes = Enum.GetValues<AnnotationSubtype>();
        var annotations = new List<AnnotationModel>();
        for (int i = 0; i < allSubtypes.Length; i++)
        {
            var subtype = allSubtypes[i];
            var col = i % 3;
            var row = i / 3;
            var x = 40 + col * 180;
            var y = 680 - row * 90;

            annotations.Add(new AnnotationModel
            {
                PageIndex = 0,
                Subtype = subtype,
                Subject = $"Sub_{subtype}",
                Contents = $"Content for {subtype}",
                Author = "Tester",
                Status = "Accepted",
                Space = "Room 101",
                BoundsPdf = new PdfRect(x, y, 130, 50),
                VerticesPdf = [new PdfPoint(x, y), new PdfPoint(x + 65, y + 50), new PdfPoint(x + 130, y + 10)],
                InkStrokesPdf = [[new PdfPoint(x, y), new PdfPoint(x + 60, y + 30), new PdfPoint(x + 120, y + 10)]],
                Style = new AnnotationStyle
                {
                    StrokeColorHex = "#E53935",
                    FillColorHex = subtype == AnnotationSubtype.Highlight ? "#FDD835" : "#331E88E5",
                    LineWidth = 2.0,
                    Opacity = 0.85,
                    FontSize = 11
                },
                CustomColumns = new Dictionary<string, string> { ["Discipline"] = "Structural" }
            });
        }

        await _persistence.SaveReviewDataAsync(sourcePdf, savedPdf, annotations, []);

        // 1. Reopen via our persistence reader
        var loaded = await _persistence.LoadReviewDataAsync(savedPdf);
        loaded.Annotations.Count.ShouldBe(21);
        foreach (var subtype in allSubtypes)
        {
            loaded.Annotations.ShouldContain(a => a.Subtype == subtype && a.Subject == $"Sub_{subtype}");
        }

        // 2. Independent viewer/engine check: PDFium renders the saved /Annots + /AP streams
        using var savedSession = await engine.OpenDocumentAsync(savedPdf);
        var rendered = await savedSession.RenderPageAsync(0, 612, 792, 0, renderAnnotations: true);
        rendered.BgraPixels.SequenceEqual(blankPixels).ShouldBeFalse("PDFium should render visible /AP appearance streams for saved annotations.");
    }

    [Fact]
    public async Task ExistingStandardPdfAnnotations_AreExtractedWithoutAppExt()
    {
        var pdfPath = Path.Combine(_tempDir, "external_annots.pdf");
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            var annots = new PdfArray(doc);

            var textAnnot = new PdfDictionary(doc);
            textAnnot.Elements.SetName("/Type", "/Annot");
            textAnnot.Elements.SetName("/Subtype", "/Text");
            textAnnot.Elements.SetRectangle("/Rect", new PdfRectangle(new XPoint(50, 700), new XPoint(74, 724)));
            textAnnot.Elements.SetString("/Contents", "External sticky note");
            textAnnot.Elements.SetString("/T", "ExternalUser");
            textAnnot.Elements.SetString("/Subj", "Note");
            doc.Internals.AddObject(textAnnot);
            annots.Elements.Add(textAnnot.Reference!);

            var squareAnnot = new PdfDictionary(doc);
            squareAnnot.Elements.SetName("/Type", "/Annot");
            squareAnnot.Elements.SetName("/Subtype", "/Square");
            squareAnnot.Elements.SetRectangle("/Rect", new PdfRectangle(new XPoint(120, 600), new XPoint(260, 680)));
            squareAnnot.Elements.SetString("/Contents", "External box");
            squareAnnot.Elements.SetString("/Subj", "Rectangle");
            doc.Internals.AddObject(squareAnnot);
            annots.Elements.Add(squareAnnot.Reference!);

            page.Elements["/Annots"] = annots;
            doc.Save(pdfPath);
        }

        var loaded = await _persistence.LoadReviewDataAsync(pdfPath);
        loaded.Annotations.Count.ShouldBe(2);
        loaded.Annotations.ShouldContain(a => a.Subtype == AnnotationSubtype.Note && a.Contents == "External sticky note" && a.Author == "ExternalUser");
        loaded.Annotations.ShouldContain(a => a.Subtype == AnnotationSubtype.Rectangle && a.Contents == "External box");
    }

    [Fact]
    public async Task Layers_OcgCreationVisibilityPrintExportAndAssignment_PersistAcrossSaveAndReopen()
    {
        var sourcePdf = CreateBlankPdf("layers_base.pdf", 612, 792);
        var savedPdf = Path.Combine(_tempDir, "layers_saved.pdf");

        var layers = new List<PdfLayerModel>
        {
            new() { Name = "Architectural", IsVisible = true, IsLocked = false, AllowPrint = true, AllowExport = true },
            new() { Name = "MEP_Hidden", IsVisible = false, IsLocked = true, AllowPrint = false, AllowExport = false }
        };

        var annotations = new List<AnnotationModel>
        {
            new()
            {
                PageIndex = 0,
                Subtype = AnnotationSubtype.Rectangle,
                Subject = "Duct",
                LayerId = layers[1].Id,
                LayerName = layers[1].Name,
                BoundsPdf = new PdfRect(100, 500, 120, 60)
            }
        };

        await _persistence.SaveReviewDataAsync(sourcePdf, savedPdf, annotations, layers);

        // Verify /OCProperties exists in raw PDF dictionary
        using (var rawDoc = PdfReader.Open(savedPdf, PdfDocumentOpenMode.Import))
        {
            rawDoc.Internals.Catalog.Elements.GetDictionary("/OCProperties").ShouldNotBeNull();
        }

        // Verify our loader restores both layers and annotation layer assignment
        var loaded = await _persistence.LoadReviewDataAsync(savedPdf);
        loaded.Layers.Count.ShouldBe(2);
        var arch = loaded.Layers.First(l => l.Name == "Architectural");
        var mep = loaded.Layers.First(l => l.Name == "MEP_Hidden");

        arch.IsVisible.ShouldBeTrue();
        arch.IsLocked.ShouldBeFalse();
        mep.IsVisible.ShouldBeFalse();
        mep.IsLocked.ShouldBeTrue();
        mep.AllowPrint.ShouldBeFalse();
        mep.AllowExport.ShouldBeFalse();

        loaded.Annotations.Count.ShouldBe(1);
        loaded.Annotations[0].LayerName.ShouldBe("MEP_Hidden");
    }

    [Fact]
    public async Task LargeEngineeringDrawing_42x30Inches_AnnotatesSavesAndRendersInPdfium()
    {
        // 42" x 30" Arch E1 drawing = 3024 x 2160 PDF points
        var largePdf = CreateBlankPdf("arch_42x30.pdf", 3024, 2160);
        var savedPdf = Path.Combine(_tempDir, "arch_42x30_marked.pdf");

        var annot = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Cloud,
            Subject = "Revision Cloud",
            Contents = "RFI-042 Foundation Detail",
            BoundsPdf = new PdfRect(1200, 900, 600, 400),
            Style = new AnnotationStyle { StrokeColorHex = "#E53935", LineWidth = 3.0 }
        };

        await _persistence.SaveReviewDataAsync(largePdf, savedPdf, [annot], []);

        using var engine = new PdfiumEngineService();
        using var session = await engine.OpenDocumentAsync(savedPdf);
        session.Pages[0].WidthPoints.ShouldBe(3024, 0.5);
        session.Pages[0].HeightPoints.ShouldBe(2160, 0.5);

        var rendered = await session.RenderPageAsync(0, 1512, 1080, 0, renderAnnotations: true);
        rendered.Width.ShouldBe(1512);
        rendered.Height.ShouldBe(1080);
        rendered.BgraPixels.Length.ShouldBe(1512 * 1080 * 4);
    }

    [Fact]
    public async Task RepeatedOpenSaveCloseCycles_DoNotLoseDataOrLeakFileHandles()
    {
        var workingPdf = CreateBlankPdf("cycle.pdf", 612, 792);
        using var engine = new PdfiumEngineService();

        for (int cycle = 1; cycle <= 5; cycle++)
        {
            using (var session = await engine.OpenDocumentAsync(workingPdf))
            {
                _ = await session.RenderPageAsync(0, 306, 396, 0, renderAnnotations: true);
            }

            var loaded = await _persistence.LoadReviewDataAsync(workingPdf);
            loaded.Annotations.Add(new AnnotationModel
            {
                PageIndex = 0,
                Subtype = AnnotationSubtype.Rectangle,
                Subject = $"Cycle_{cycle}",
                BoundsPdf = new PdfRect(30 + cycle * 20, 600, 50, 30)
            });

            await _persistence.SaveReviewDataAsync(workingPdf, workingPdf, loaded.Annotations, loaded.Layers);
        }

        var finalLoaded = await _persistence.LoadReviewDataAsync(workingPdf);
        finalLoaded.Annotations.Count.ShouldBe(5);
    }

    [Fact]
    public async Task CsvAndPdfSummaryExport_TextSearch_And_Flattening_WorkEndToEnd()
    {
        var sourcePdf = CreateBlankPdf("searchable.pdf", 612, 792, withSampleText: true);
        var annotatedPdf = Path.Combine(_tempDir, "annotated.pdf");
        var flattenedPdf = Path.Combine(_tempDir, "flattened.pdf");
        var csvPath = Path.Combine(_tempDir, "markups.csv");
        var summaryPdfPath = Path.Combine(_tempDir, "summary.pdf");

        var annots = new List<AnnotationModel>
        {
            new()
            {
                PageIndex = 0,
                Subtype = AnnotationSubtype.Callout,
                Subject = "Structural Note",
                Contents = "Verify steel beam size",
                Author = "SE",
                Status = "Accepted",
                BoundsPdf = new PdfRect(80, 500, 180, 60)
            }
        };

        await _persistence.SaveReviewDataAsync(sourcePdf, annotatedPdf, annots, []);
        await _persistence.ExportMarkupsCsvAsync(csvPath, annots);
        await _persistence.ExportMarkupSummaryPdfAsync(summaryPdfPath, "searchable.pdf", annots);

        var csvText = await File.ReadAllTextAsync(csvPath);
        csvText.ShouldContain("Structural Note");
        csvText.ShouldContain("Verify steel beam size");

        using var engine = new PdfiumEngineService();

        // Search text in source PDF
        using (var session = await engine.OpenDocumentAsync(sourcePdf))
        {
            var hits = await session.SearchTextAsync("FLOOR PLAN", matchCase: false);
            hits.Count.ShouldBeGreaterThan(0);
        }

        // Verify summary PDF opens in PDFium
        using (var sumSession = await engine.OpenDocumentAsync(summaryPdfPath))
        {
            sumSession.PageCount.ShouldBe(1);
        }

        // Flatten annotations
        await engine.FlattenDocumentAsync(annotatedPdf, flattenedPdf);
        File.Exists(flattenedPdf).ShouldBeTrue();
        var afterFlatten = await _persistence.LoadReviewDataAsync(flattenedPdf);
        afterFlatten.Annotations.Count.ShouldBe(0);
    }

    [Fact]
    public async Task ToolChestSqliteService_SeedsAll8Sets_AndPersistsCustomSetsAndPresets()
    {
        var dbPath = Path.Combine(_tempDir, "toolchest.db");
        var service1 = new SqliteToolChestService(dbPath);
        var sets = await service1.LoadToolSetsAsync();

        sets.Count.ShouldBeGreaterThanOrEqualTo(8);
        var names = sets.Select(s => s.Name).ToList();
        names.ShouldContain("My Tools");
        names.ShouldContain("Recents");
        names.ShouldContain("Architect Review");
        names.ShouldContain("Contractor Review");
        names.ShouldContain("Engineer Review");
        names.ShouldContain("General Measurements");
        names.ShouldContain("Design Symbols");
        names.ShouldContain("Construction Symbols");

        var customSet = await service1.CreateToolSetAsync("Custom Field Set");
        await service1.RenameToolSetAsync(customSet.Id, "Renamed Field Set");
        var preset = new ToolChestPresetModel
        {
            ToolSetId = customSet.Id,
            Name = "Fire Damper Cloud",
            Subtype = AnnotationSubtype.Cloud,
            Subject = "Fire Damper",
            Style = new AnnotationStyle { StrokeColorHex = "#FB8C00", LineWidth = 2.5 }
        };
        await service1.AddPresetAsync(preset);

        // Reopen with a brand-new service instance pointing to the same SQLite file
        var service2 = new SqliteToolChestService(dbPath);
        var reloaded = await service2.LoadToolSetsAsync();
        var reloadedCustom = reloaded.FirstOrDefault(s => s.Id == customSet.Id);
        reloadedCustom.ShouldNotBeNull();
        reloadedCustom!.Name.ShouldBe("Renamed Field Set");
        reloadedCustom.Presets.Count.ShouldBe(1);
        reloadedCustom.Presets[0].Name.ShouldBe("Fire Damper Cloud");
        reloadedCustom.Presets[0].Style.StrokeColorHex.ShouldBe("#FB8C00");
    }

    private string CreateBlankPdf(string fileName, double widthPt, double heightPt, bool withSampleText = false)
    {
        var path = Path.Combine(_tempDir, fileName);
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        page.Width = XUnit.FromPoint(widthPt);
        page.Height = XUnit.FromPoint(heightPt);
        if (withSampleText)
        {
            using var gfx = XGraphics.FromPdfPage(page);
            var font = new XFont("Arial", 14);
            gfx.DrawString("AEC FLOOR PLAN LEVEL 01", font, XBrushes.Black, 60, 80);
        }
        doc.Save(path);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }
}
