using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Pdfium;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.Core.Storage;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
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

        var allSubtypes = Enum.GetValues<AnnotationSubtype>()
            .TakeWhile(subtype => subtype != AnnotationSubtype.Distance)
            .ToArray();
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
        names.ShouldContain("Recents");
        names.Count(n => n == "Architect Review").ShouldBe(1);
        var general = sets.Single(s => s.Name == "General Measurements");
        general.Presets.Select(p => p.Subtype).ShouldContain(AnnotationSubtype.Distance);
        general.Presets.Select(p => p.Subtype).ShouldContain(AnnotationSubtype.Perimeter);
        general.Presets.Select(p => p.Subtype).ShouldContain(AnnotationSubtype.Area);
        general.Presets.Select(p => p.Subtype).ShouldContain(AnnotationSubtype.Count);

        var serviceRestart = await new SqliteToolChestService(dbPath).LoadToolSetsAsync();
        serviceRestart.Count(s => s.Name == "Architect Review").ShouldBe(1);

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
        await service1.RenamePresetAsync(preset, "Renamed Fire Damper Cloud");
        preset.Style.LineWidth.ShouldBe(2.5);

        // Reopen with a brand-new service instance pointing to the same SQLite file
        var service2 = new SqliteToolChestService(dbPath);
        var reloaded = await service2.LoadToolSetsAsync();
        var reloadedCustom = reloaded.FirstOrDefault(s => s.Id == customSet.Id);
        reloadedCustom.ShouldNotBeNull();
        reloadedCustom!.Name.ShouldBe("Renamed Field Set");
        reloadedCustom.Presets.Count.ShouldBe(1);
        reloadedCustom.Presets[0].Name.ShouldBe("Renamed Fire Damper Cloud");
        reloadedCustom.Presets[0].Style.StrokeColorHex.ShouldBe("#FB8C00");
    }

    [Fact]
    public async Task OriginalAnnotationDates_ArePreservedAcrossOpenAndSave_AndMissingDatesStayNull()
    {
        var pdfPath = Path.Combine(_tempDir, "dates.pdf");
        var savedPath = Path.Combine(_tempDir, "dates_saved.pdf");

        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            var annots = new PdfArray(doc);

            var dated = new PdfDictionary(doc);
            dated.Elements.SetName("/Type", "/Annot");
            dated.Elements.SetName("/Subtype", "/Square");
            dated.Elements.SetRectangle("/Rect", new PdfRectangle(new XPoint(40, 600), new XPoint(140, 660)));
            dated.Elements.SetString("/CreationDate", "D:20220415103045-05'00'");
            dated.Elements.SetString("/M", "D:20230820141500Z");
            dated.Elements.SetString("/Subj", "DatedBox");
            doc.Internals.AddObject(dated);
            annots.Elements.Add(dated.Reference!);

            var undated = new PdfDictionary(doc);
            undated.Elements.SetName("/Type", "/Annot");
            undated.Elements.SetName("/Subtype", "/Circle");
            undated.Elements.SetRectangle("/Rect", new PdfRectangle(new XPoint(200, 600), new XPoint(280, 660)));
            undated.Elements.SetString("/Subj", "UndatedCircle");
            doc.Internals.AddObject(undated);
            annots.Elements.Add(undated.Reference!);

            page.Elements["/Annots"] = annots;
            doc.Save(pdfPath);
        }

        var loaded = await _persistence.LoadReviewDataAsync(pdfPath);
        loaded.Annotations.Count.ShouldBe(2);

        var datedModel = loaded.Annotations.First(a => a.Subject == "DatedBox");
        datedModel.CreatedUtc.ShouldNotBeNull();
        datedModel.CreatedUtc!.Value.ToUniversalTime().Year.ShouldBe(2022);
        datedModel.CreatedUtc!.Value.ToUniversalTime().Month.ShouldBe(4);
        datedModel.CreatedUtc!.Value.ToUniversalTime().Day.ShouldBe(15);
        datedModel.CreatedUtc!.Value.ToUniversalTime().Hour.ShouldBe(15);
        datedModel.ModifiedUtc.ShouldNotBeNull();
        datedModel.ModifiedUtc!.Value.ToUniversalTime().Year.ShouldBe(2023);

        var undatedModel = loaded.Annotations.First(a => a.Subject == "UndatedCircle");
        undatedModel.CreatedUtc.ShouldBeNull();
        undatedModel.ModifiedUtc.ShouldBeNull();

        await _persistence.SaveReviewDataAsync(pdfPath, savedPath, loaded.Annotations, loaded.Layers);
        var reopened = await _persistence.LoadReviewDataAsync(savedPath);

        var reopenedDated = reopened.Annotations.First(a => a.Subject == "DatedBox");
        reopenedDated.CreatedUtc!.Value.ToUniversalTime().Year.ShouldBe(2022);
        reopenedDated.ModifiedUtc!.Value.ToUniversalTime().Year.ShouldBe(2023);

        var reopenedUndated = reopened.Annotations.First(a => a.Subject == "UndatedCircle");
        reopenedUndated.CreatedUtc.ShouldBeNull();
        reopenedUndated.ModifiedUtc.ShouldBeNull();
    }

    [Fact]
    public async Task ExistingOcgReferences_AndPageContentStreamLinks_ArePreservedOnSave()
    {
        var pdfPath = Path.Combine(_tempDir, "ocg_preserve.pdf");
        var savedPath = Path.Combine(_tempDir, "ocg_preserved_saved.pdf");
        int originalObjNum;

        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            var ocg = new PdfDictionary(doc);
            ocg.Elements["/Type"] = new PdfName("/OCG");
            ocg.Elements["/Name"] = new PdfString("50% DD");
            doc.Internals.AddObject(ocg);
            originalObjNum = ocg.Reference!.ObjectNumber;

            var props = new PdfDictionary(doc);
            props.Elements["/L1"] = ocg.Reference!;
            var res = new PdfDictionary(doc);
            res.Elements["/Properties"] = props;
            page.Elements["/Resources"] = res;

            var ocgs = new PdfArray(doc);
            ocgs.Elements.Add(ocg.Reference!);
            var onArr = new PdfArray(doc);
            onArr.Elements.Add(ocg.Reference!);
            var orderArr = new PdfArray(doc);
            orderArr.Elements.Add(ocg.Reference!);

            var dDict = new PdfDictionary(doc);
            dDict.Elements["/BaseState"] = new PdfName("/ON");
            dDict.Elements["/ON"] = onArr;
            dDict.Elements["/Order"] = orderArr;

            var ocProps = new PdfDictionary(doc);
            ocProps.Elements["/OCGs"] = ocgs;
            ocProps.Elements["/D"] = dDict;
            doc.Internals.Catalog.Elements["/OCProperties"] = ocProps;
            doc.Save(pdfPath);
        }

        var loaded = await _persistence.LoadReviewDataAsync(pdfPath);
        loaded.Layers.Count.ShouldBe(1);
        loaded.Layers[0].PdfObjectNumber.ShouldBe(originalObjNum);
        loaded.Layers[0].IsVisible = false;

        await _persistence.SaveReviewDataAsync(pdfPath, savedPath, loaded.Annotations, loaded.Layers);

        using var checkDoc = PdfReader.Open(savedPath, PdfDocumentOpenMode.Import);
        var pageProps = checkDoc.Pages[0].Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/Properties");
        var pageOcgRef = pageProps?.Elements["/L1"] as PdfReference;
        pageOcgRef.ShouldNotBeNull();
        pageOcgRef!.ObjectNumber.ShouldBe(originalObjNum);

        var ocPropsAfter = checkDoc.Internals.Catalog.Elements.GetDictionary("/OCProperties");
        var offAfter = ocPropsAfter?.Elements.GetDictionary("/D")?.Elements.GetArray("/OFF");
        offAfter.ShouldNotBeNull();
        (offAfter!.Elements[0] as PdfReference)!.ObjectNumber.ShouldBe(originalObjNum);
    }

    [Fact]
    public async Task ImageAnnotation_PersistsAsPdfImageXObject_AndSurvivesSaveAndReopen()
    {
        var sourcePdf = CreateBlankPdf("img_base.pdf", 612, 792);
        var savedPdf = Path.Combine(_tempDir, "img_saved.pdf");
        var pngBytes = CreateSolidPng(20, 20, 220, 40, 40);

        using var engine = new PdfiumEngineService();
        byte[] blankPixels;
        using (var baseSession = await engine.OpenDocumentAsync(sourcePdf))
        {
            blankPixels = (await baseSession.RenderPageAsync(0, 612, 792, 0, renderAnnotations: true)).BgraPixels;
        }

        var imgAnnot = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Image,
            Subject = "Site Photo",
            BoundsPdf = new PdfRect(100, 500, 120, 120),
            ImageBytesPng = pngBytes
        };

        await _persistence.SaveReviewDataAsync(sourcePdf, savedPdf, [imgAnnot], []);

        // Verify raw PDF contains /XObject /Image inside /AP/N
        using (var rawDoc = PdfReader.Open(savedPdf, PdfDocumentOpenMode.Import))
        {
            var annots = rawDoc.Pages[0].Elements.GetArray("/Annots");
            annots.ShouldNotBeNull();
            var annotDict = (annots!.Elements[0] as PdfReference)!.Value as PdfDictionary;
            var apN = (annotDict!.Elements.GetDictionary("/AP")!.Elements["/N"] as PdfReference)!.Value as PdfDictionary;
            var xobjs = apN!.Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/XObject");
            xobjs.ShouldNotBeNull();
            var imgRef = xobjs!.Elements["/Im0"] as PdfReference;
            imgRef.ShouldNotBeNull();
            ((imgRef!.Value as PdfDictionary)!.Elements.GetName("/Subtype")).ShouldBe("/Image");
        }

        // Verify independent PDFium rendering shows visible image pixels
        using (var savedSession = await engine.OpenDocumentAsync(savedPdf))
        {
            var rendered = await savedSession.RenderPageAsync(0, 612, 792, 0, renderAnnotations: true);
            rendered.BgraPixels.SequenceEqual(blankPixels).ShouldBeFalse();
        }

        // Verify reopening restores ImageBytesPng
        var reopened = await _persistence.LoadReviewDataAsync(savedPdf);
        reopened.Annotations.Count.ShouldBe(1);
        reopened.Annotations[0].ImageBytesPng.ShouldNotBeNull();
        reopened.Annotations[0].ImageBytesPng!.Length.ShouldBe(pngBytes.Length);
    }

    [Fact]
    public async Task RepliesAndPopups_AndUnsupportedAnnotations_ArePreservedAcrossSaveAndReopen()
    {
        var sourcePdf = Path.Combine(_tempDir, "replies_popup_base.pdf");
        var savedPdf = Path.Combine(_tempDir, "replies_popup_saved.pdf");

        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            var annots = new PdfArray(doc);

            // Unsupported annotation (/Link) that must not be dropped
            var link = new PdfDictionary(doc);
            link.Elements.SetName("/Type", "/Annot");
            link.Elements.SetName("/Subtype", "/Link");
            link.Elements.SetRectangle("/Rect", new PdfRectangle(new XPoint(20, 20), new XPoint(100, 40)));
            doc.Internals.AddObject(link);
            annots.Elements.Add(link.Reference!);

            page.Elements["/Annots"] = annots;
            doc.Save(sourcePdf);
        }

        var parent = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Note,
            Subject = "RFI-01",
            Contents = "Check beam clearance",
            HasPopup = true,
            IsPopupOpen = true,
            PopupBoundsPdf = new PdfRect(220, 500, 180, 110),
            BoundsPdf = new PdfRect(150, 600, 24, 24),
            Replies =
            [
                new AnnotationReply
                {
                    Author = "StructEng",
                    Contents = "Confirmed 12 inches clear",
                    CreatedUtc = new DateTimeOffset(2024, 5, 1, 9, 0, 0, TimeSpan.Zero),
                    ReplyType = "R"
                }
            ]
        };

        await _persistence.SaveReviewDataAsync(sourcePdf, savedPdf, [parent], []);

        var reopened = await _persistence.LoadReviewDataAsync(savedPdf);
        reopened.Annotations.Count.ShouldBe(1);
        var loadedParent = reopened.Annotations[0];
        loadedParent.HasPopup.ShouldBeTrue();
        loadedParent.IsPopupOpen.ShouldBeTrue();
        loadedParent.PopupBoundsPdf.ShouldNotBeNull();
        loadedParent.Replies.Count.ShouldBe(1);
        loadedParent.Replies[0].Author.ShouldBe("StructEng");
        loadedParent.Replies[0].Contents.ShouldBe("Confirmed 12 inches clear");

        using var rawDoc = PdfReader.Open(savedPdf, PdfDocumentOpenMode.Import);
        var rawAnnots = rawDoc.Pages[0].Elements.GetArray("/Annots");
        // /Link + parent /Text + /Popup + reply /Text = 4
        rawAnnots!.Elements.Count.ShouldBe(4);
    }

    [Fact]
    public async Task QuadPoints_MultiLineTextMarkups_AndPdfiumTextSnapping_WorkCorrectly()
    {
        var sourcePdf = CreateBlankPdf("quads_base.pdf", 612, 792, withSampleText: true);
        var savedPdf = Path.Combine(_tempDir, "quads_saved.pdf");

        using var engine = new PdfiumEngineService();
        using (var session = await engine.OpenDocumentAsync(sourcePdf))
        {
            var snapped = await session.GetTextQuadsInRectAsync(0, new PdfRect(50, 680, 260, 60));
            snapped.Count.ShouldBeGreaterThan(0);
        }

        var hl = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Highlight,
            Subject = "Multi-line Highlight",
            BoundsPdf = new PdfRect(60, 680, 200, 40),
            QuadRectsPdf =
            [
                new PdfRect(60, 704, 180, 14),
                new PdfRect(60, 682, 120, 14)
            ],
            Style = new AnnotationStyle { StrokeColorHex = "#FDD835", Opacity = 0.45 }
        };

        await _persistence.SaveReviewDataAsync(sourcePdf, savedPdf, [hl], []);

        var reopened = await _persistence.LoadReviewDataAsync(savedPdf);
        reopened.Annotations.Count.ShouldBe(1);
        reopened.Annotations[0].QuadRectsPdf.Count.ShouldBe(2);
        reopened.Annotations[0].QuadRectsPdf[0].Width.ShouldBe(180, 0.5);
        reopened.Annotations[0].QuadRectsPdf[1].Width.ShouldBe(120, 0.5);
    }

    private static byte[] CreateSolidPng(int width, int height, byte r, byte g, byte b)
    {
        using var rawMs = new MemoryStream();
        for (int y = 0; y < height; y++)
        {
            rawMs.WriteByte(0); // filter type None
            for (int x = 0; x < width; x++)
            {
                rawMs.WriteByte(r);
                rawMs.WriteByte(g);
                rawMs.WriteByte(b);
            }
        }

        byte[] compressed;
        using (var compMs = new MemoryStream())
        {
            using (var zlib = new System.IO.Compression.ZLibStream(compMs, System.IO.Compression.CompressionLevel.Fastest, leaveOpen: true))
            {
                var raw = rawMs.ToArray();
                zlib.Write(raw, 0, raw.Length);
            }
            compressed = compMs.ToArray();
        }

        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]); // PNG signature

        using var ihdr = new MemoryStream();
        WriteBigEndian(ihdr, width);
        WriteBigEndian(ihdr, height);
        ihdr.Write([8, 2, 0, 0, 0]); // 8-bit RGB
        WriteChunk(png, "IHDR", ihdr.ToArray());
        WriteChunk(png, "IDAT", compressed);
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    private static void WriteBigEndian(Stream s, int val)
        => s.Write([(byte)(val >> 24), (byte)(val >> 16), (byte)(val >> 8), (byte)val]);

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        WriteBigEndian(s, data.Length);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);

        uint crc = 0xFFFFFFFF;
        foreach (var b in typeBytes.Concat(data))
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        WriteBigEndian(s, (int)(~crc));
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
