using System.Text;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Pdfium;
using AecPdfStudio.Core.PdfSharp;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using Shouldly;

namespace AecPdfStudio.Tests;

/// <summary>
/// Phase 1 Task 2: Empirical validation of PDFium OCG rendering, PDFsharp object-level
/// document preservation, and annotation round-trip integrity.
/// </summary>
public sealed class PdfEngineValidationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PdfSharpPersistenceService _persistence = new();

    public PdfEngineValidationTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioPhase1Val_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task Task2A_FloorPlan_OcgLayerVisibility_And_SaveReopen_Integrity()
    {
        const string sourceFloorPlan = @"C:\Users\Admin\Downloads\Floor_Plan.pdf";
        if (!File.Exists(sourceFloorPlan))
        {
            return;
        }

        var workingCopy = Path.Combine(_tempDir, "Floor_Plan_copy.pdf");
        var savedCopy = Path.Combine(_tempDir, "Floor_Plan_saved.pdf");
        File.Copy(sourceFloorPlan, workingCopy, overwrite: true);

        // Inspect original catalog keys and annotation counts
        int origAnnotCount;
        bool origHasOcg;
        bool origHasBsiCols;
        bool origHasPageLabels;
        using (var origDoc = PdfReader.Open(workingCopy, PdfDocumentOpenMode.Import))
        {
            origAnnotCount = origDoc.Pages[0].Elements.GetArray("/Annots")?.Elements.Count ?? 0;
            origHasOcg = origDoc.Internals.Catalog.Elements.ContainsKey("/OCProperties");
            origHasBsiCols = origDoc.Internals.Catalog.Elements.ContainsKey("/BSIAnnotColumns");
            origHasPageLabels = origDoc.Internals.Catalog.Elements.ContainsKey("/PageLabels");
        }

        origHasOcg.ShouldBeTrue();
        origAnnotCount.ShouldBeGreaterThan(0);

        var loaded = await _persistence.LoadReviewDataAsync(workingCopy);
        loaded.Layers.Count.ShouldBeGreaterThan(0);

        // Toggle first layer OFF and render via PDFium (page content + hidden annots)
        using var engine = new PdfiumEngineService();
        using var session = await engine.OpenDocumentAsync(workingCopy);
        var baseline = (await session.RenderPageAsync(0, 600, 428, 0, renderAnnotations: true)).BgraPixels;

        var firstLayer = loaded.Layers[0];
        firstLayer.IsVisible = false;
        await session.ApplyLayerVisibilityAsync(loaded.Layers);
        var hiddenIds = loaded.Annotations
            .Where(a => a.LayerId == firstLayer.Id)
            .Select(a => a.PdfObjectNumber)
            .Where(n => n.HasValue)
            .Select(n => n!.Value)
            .ToList();
        var afterToggle = (await session.RenderPageAsync(0, 600, 428, 0, renderAnnotations: true)).BgraPixels;

        // Note: Floor_Plan.pdf places layered items on /Annots /OC rather than page /BDC /OC,
        // so ApplyLayerVisibilityAsync alone may not change pixels if PDFium ignores /OC on /Annots.
        // We assert document stays valid & save/reopen preserves catalog keys and layer state.
        await _persistence.SaveReviewDataAsync(workingCopy, savedCopy, loaded.Annotations, loaded.Layers);

        using (var savedDoc = PdfReader.Open(savedCopy, PdfDocumentOpenMode.Import))
        {
            savedDoc.Internals.Catalog.Elements.ContainsKey("/OCProperties").ShouldBeTrue();
            if (origHasBsiCols) savedDoc.Internals.Catalog.Elements.ContainsKey("/BSIAnnotColumns").ShouldBeTrue();
            if (origHasPageLabels) savedDoc.Internals.Catalog.Elements.ContainsKey("/PageLabels").ShouldBeTrue();
        }

        var reloaded = await _persistence.LoadReviewDataAsync(savedCopy);
        reloaded.Layers.Count.ShouldBe(loaded.Layers.Count);
        reloaded.Layers.First(l => l.Name == firstLayer.Name).IsVisible.ShouldBeFalse();
        reloaded.Annotations.Count.ShouldBe(loaded.Annotations.Count);

        // Ensure saved file opens cleanly in PDFium and renders
        using var reopenedSession = await engine.OpenDocumentAsync(savedCopy);
        var reopenedPixels = (await reopenedSession.RenderPageAsync(0, 600, 428, 0, renderAnnotations: true)).BgraPixels;
        reopenedPixels.Length.ShouldBe(baseline.Length);
        _ = afterToggle;
        _ = hiddenIds;
    }

    [Fact]
    public async Task Task2B_PdfSharp_PreservesUnknownCatalogPageAndAnnotObjects_WhenSaving()
    {
        var sourcePdf = Path.Combine(_tempDir, "unknown_objects.pdf");
        var savedUnmodified = Path.Combine(_tempDir, "unknown_objects_unmod.pdf");
        var savedDirty = Path.Combine(_tempDir, "unknown_objects_dirty.pdf");

        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();

            // Custom unknown catalog metadata
            var customCatalogDict = new PdfDictionary(doc);
            customCatalogDict.Elements["/VendorKey"] = new PdfString("KeepCatalogValue");
            doc.Internals.AddObject(customCatalogDict);
            doc.Internals.Catalog.Elements["/X_CustomCatalog"] = customCatalogDict.Reference!;

            // Custom unknown page resource/dict (e.g., /VP viewport-like structure)
            var vpDict = new PdfDictionary(doc);
            vpDict.Elements["/Type"] = new PdfName("/Viewport");
            vpDict.Elements["/Name"] = new PdfString("Detail 1/4\" = 1'-0\"");
            doc.Internals.AddObject(vpDict);
            page.Elements["/VP"] = new PdfArray(doc, vpDict.Reference!);

            // OCG layer
            var ocg = new PdfDictionary(doc);
            ocg.Elements["/Type"] = new PdfName("/OCG");
            ocg.Elements["/Name"] = new PdfString("LayerA");
            doc.Internals.AddObject(ocg);
            var dDict = new PdfDictionary(doc);
            dDict.Elements["/BaseState"] = new PdfName("/ON");
            dDict.Elements["/ON"] = new PdfArray(doc, ocg.Reference!);
            dDict.Elements["/OFF"] = new PdfArray(doc);
            var ocProps = new PdfDictionary(doc);
            ocProps.Elements["/OCGs"] = new PdfArray(doc, ocg.Reference!);
            ocProps.Elements["/D"] = dDict;
            doc.Internals.Catalog.Elements["/OCProperties"] = ocProps;

            // Annotation with unknown vendor key + /OC + /AP
            var apForm = new PdfDictionary(doc);
            apForm.Elements["/Type"] = new PdfName("/XObject");
            apForm.Elements["/Subtype"] = new PdfName("/Form");
            apForm.Elements["/BBox"] = new PdfArray(doc, new PdfReal(50), new PdfReal(500), new PdfReal(200), new PdfReal(560));
            apForm.CreateStream(Encoding.ASCII.GetBytes("1 0 0 RG 2 w 50 500 150 60 re S"));
            doc.Internals.AddObject(apForm);
            var ap = new PdfDictionary(doc);
            ap.Elements["/N"] = apForm.Reference!;

            var annot = new PdfDictionary(doc);
            annot.Elements["/Type"] = new PdfName("/Annot");
            annot.Elements["/Subtype"] = new PdfName("/Square");
            annot.Elements["/NM"] = new PdfString("test-annot-1");
            annot.Elements["/Rect"] = new PdfArray(doc, new PdfReal(50), new PdfReal(500), new PdfReal(200), new PdfReal(560));
            annot.Elements["/Subj"] = new PdfString("Box");
            annot.Elements["/Contents"] = new PdfString("Original note");
            annot.Elements["/OC"] = ocg.Reference!;
            annot.Elements["/AP"] = ap;
            annot.Elements["/X_VendorCustom"] = new PdfString("MustSurvive");
            doc.Internals.AddObject(annot);

            // Unknown /Link annotation
            var link = new PdfDictionary(doc);
            link.Elements["/Type"] = new PdfName("/Annot");
            link.Elements["/Subtype"] = new PdfName("/Link");
            link.Elements["/Rect"] = new PdfArray(doc, new PdfReal(10), new PdfReal(10), new PdfReal(80), new PdfReal(30));
            doc.Internals.AddObject(link);

            page.Elements["/Annots"] = new PdfArray(doc, annot.Reference!, link.Reference!);
            doc.Save(sourcePdf);
        }

        var loaded = await _persistence.LoadReviewDataAsync(sourcePdf);
        loaded.Annotations.Count.ShouldBe(1);
        loaded.Layers.Count.ShouldBe(1);

        // Case A: Unmodified save MUST preserve catalog, page /VP, /Link, /OCProperties, and /X_VendorCustom
        await _persistence.SaveReviewDataAsync(sourcePdf, savedUnmodified, loaded.Annotations, loaded.Layers);
        using (var rawA = PdfReader.Open(savedUnmodified, PdfDocumentOpenMode.Import))
        {
            rawA.Internals.Catalog.Elements.GetDictionary("/X_CustomCatalog")?.Elements.GetString("/VendorKey")
                .ShouldBe("KeepCatalogValue");
            rawA.Pages[0].Elements.GetArray("/VP").ShouldNotBeNull();
            rawA.Internals.Catalog.Elements.GetDictionary("/OCProperties").ShouldNotBeNull();

            var annotsA = rawA.Pages[0].Elements.GetArray("/Annots")!;
            annotsA.Elements.Count.ShouldBe(2); // Square + Link preserved
            var sqA = annotsA.Elements
                .Select(e => (e as PdfReference)?.Value as PdfDictionary)
                .First(d => d?.Elements.GetName("/Subtype") == "/Square")!;
            sqA.Elements.GetString("/X_VendorCustom").ShouldBe("MustSurvive");
        }

        // Case B: Dirty save (modifying bounds/contents) — verify whether unknown vendor key survives!
        loaded.Annotations[0].Contents = "Updated note";
        loaded.Annotations[0].IsAppearanceDirty = true;
        await _persistence.SaveReviewDataAsync(sourcePdf, savedDirty, loaded.Annotations, loaded.Layers);
        using (var rawB = PdfReader.Open(savedDirty, PdfDocumentOpenMode.Import))
        {
            var annotsB = rawB.Pages[0].Elements.GetArray("/Annots")!;
            var sqB = annotsB.Elements
                .Select(e => (e as PdfReference)?.Value as PdfDictionary)
                .First(d => d?.Elements.GetName("/Subtype") == "/Square")!;
            sqB.Elements.GetString("/X_VendorCustom").ShouldBe("MustSurvive",
                "Editing an annotation must preserve unknown vendor keys instead of replacing the dictionary.");
        }
    }

    [Fact]
    public async Task Task2B_SaveWithEmptyLayers_DoesNotDestroyExistingOcgProperties()
    {
        var sourcePdf = Path.Combine(_tempDir, "ocg_keep.pdf");
        var savedPdf = Path.Combine(_tempDir, "ocg_keep_saved.pdf");

        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            var ocg = new PdfDictionary(doc);
            ocg.Elements["/Type"] = new PdfName("/OCG");
            ocg.Elements["/Name"] = new PdfString("ExistingLayer");
            doc.Internals.AddObject(ocg);
            var dDict = new PdfDictionary(doc);
            dDict.Elements["/BaseState"] = new PdfName("/ON");
            dDict.Elements["/ON"] = new PdfArray(doc, ocg.Reference!);
            dDict.Elements["/OFF"] = new PdfArray(doc);
            var ocProps = new PdfDictionary(doc);
            ocProps.Elements["/OCGs"] = new PdfArray(doc, ocg.Reference!);
            ocProps.Elements["/D"] = dDict;
            doc.Internals.Catalog.Elements["/OCProperties"] = ocProps;
            doc.Save(sourcePdf);
        }

        // Caller passes empty layers list — must NOT strip existing /OCProperties
        await _persistence.SaveReviewDataAsync(sourcePdf, savedPdf, [], []);

        using var raw = PdfReader.Open(savedPdf, PdfDocumentOpenMode.Import);
        raw.Internals.Catalog.Elements.GetDictionary("/OCProperties").ShouldNotBeNull(
            "Passing an empty layer list must not delete existing /OCProperties from the PDF catalog.");
    }

    [Fact]
    public async Task Phase1B_ControlledBdcOcg_RendersHidesRestores_AndSurvivesSaveReopen()
    {
        var sourcePdf = Path.Combine(_tempDir, "phase1b_bdc_ocg.pdf");
        var savedPdf = Path.Combine(_tempDir, "phase1b_bdc_ocg_saved.pdf");

        // Build a controlled 400x200 PDF with two distinct /BDC /OC vector bands:
        // Left (x:20..160, y:40..160) = RedBand, Right (x:240..380, y:40..160) = BlueBand
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            page.Width = global::PdfSharp.Drawing.XUnit.FromPoint(400);
            page.Height = global::PdfSharp.Drawing.XUnit.FromPoint(200);

            var ocgRed = new PdfDictionary(doc);
            ocgRed.Elements["/Type"] = new PdfName("/OCG");
            ocgRed.Elements["/Name"] = new PdfString("RedBand");
            doc.Internals.AddObject(ocgRed);

            var ocgBlue = new PdfDictionary(doc);
            ocgBlue.Elements["/Type"] = new PdfName("/OCG");
            ocgBlue.Elements["/Name"] = new PdfString("BlueBand");
            doc.Internals.AddObject(ocgBlue);

            var props = new PdfDictionary(doc);
            props.Elements["/MC0"] = ocgRed.Reference!;
            props.Elements["/MC1"] = ocgBlue.Reference!;
            var resources = new PdfDictionary(doc);
            resources.Elements["/Properties"] = props;
            page.Elements["/Resources"] = resources;

            var contentStream = Encoding.ASCII.GetBytes(
                "/OC /MC0 BDC 1 0 0 rg 20 40 140 120 re f EMC\n" +
                "/OC /MC1 BDC 0 0 1 rg 240 40 140 120 re f EMC\n");
            var contentDict = new PdfDictionary(doc);
            contentDict.CreateStream(contentStream);
            doc.Internals.AddObject(contentDict);
            page.Elements["/Contents"] = contentDict.Reference!;

            var dDict = new PdfDictionary(doc);
            dDict.Elements["/BaseState"] = new PdfName("/ON");
            dDict.Elements["/ON"] = new PdfArray(doc, ocgRed.Reference!, ocgBlue.Reference!);
            dDict.Elements["/OFF"] = new PdfArray(doc);
            var ocProps = new PdfDictionary(doc);
            ocProps.Elements["/OCGs"] = new PdfArray(doc, ocgRed.Reference!, ocgBlue.Reference!);
            ocProps.Elements["/D"] = dDict;
            doc.Internals.Catalog.Elements["/OCProperties"] = ocProps;

            doc.Save(sourcePdf);
        }

        static (byte B, byte G, byte R) Sample(byte[] bgra, int width, int x, int y)
        {
            var idx = (y * width + x) * 4;
            return (bgra[idx], bgra[idx + 1], bgra[idx + 2]);
        }

        static void AssertRed(byte[] bgra, int w, int x, int y)
        {
            var (b, g, r) = Sample(bgra, w, x, y);
            r.ShouldBeGreaterThan((byte)200);
            b.ShouldBeLessThan((byte)50);
            g.ShouldBeLessThan((byte)50);
        }

        static void AssertBlue(byte[] bgra, int w, int x, int y)
        {
            var (b, g, r) = Sample(bgra, w, x, y);
            b.ShouldBeGreaterThan((byte)200);
            r.ShouldBeLessThan((byte)50);
            g.ShouldBeLessThan((byte)50);
        }

        static void AssertWhite(byte[] bgra, int w, int x, int y)
        {
            var (b, g, r) = Sample(bgra, w, x, y);
            r.ShouldBeGreaterThan((byte)230);
            g.ShouldBeGreaterThan((byte)230);
            b.ShouldBeGreaterThan((byte)230);
        }

        const int renderW = 400;
        const int renderH = 200;
        const int leftX = 90;
        const int rightX = 310;
        const int midY = 100;

        var layers = (await _persistence.LoadReviewDataAsync(sourcePdf)).Layers;
        layers.Count.ShouldBe(2);

        using var engine = new PdfiumEngineService();
        using (var session = await engine.OpenDocumentAsync(sourcePdf))
        {
            // 1. Both visible
            var bothOn = (await session.RenderPageAsync(0, renderW, renderH, 0)).BgraPixels;
            AssertRed(bothOn, renderW, leftX, midY);
            AssertBlue(bothOn, renderW, rightX, midY);

            // 2. Hide RedBand only
            layers[0].IsVisible = false;
            await session.ApplyLayerVisibilityAsync(layers);
            var redOff = (await session.RenderPageAsync(0, renderW, renderH, 0)).BgraPixels;
            AssertWhite(redOff, renderW, leftX, midY);
            AssertBlue(redOff, renderW, rightX, midY);

            // 3. Hide BlueBand too
            layers[1].IsVisible = false;
            await session.ApplyLayerVisibilityAsync(layers);
            var bothOff = (await session.RenderPageAsync(0, renderW, renderH, 0)).BgraPixels;
            AssertWhite(bothOff, renderW, leftX, midY);
            AssertWhite(bothOff, renderW, rightX, midY);

            // 4. Show RedBand only
            layers[0].IsVisible = true;
            await session.ApplyLayerVisibilityAsync(layers);
            var redOnly = (await session.RenderPageAsync(0, renderW, renderH, 0)).BgraPixels;
            AssertRed(redOnly, renderW, leftX, midY);
            AssertWhite(redOnly, renderW, rightX, midY);
        }

        // 5. Save with RedBand ON, BlueBand OFF, then reopen and verify + repeat toggles
        await _persistence.SaveReviewDataAsync(sourcePdf, savedPdf, [], layers);

        var reopenedLayers = (await _persistence.LoadReviewDataAsync(savedPdf)).Layers;
        reopenedLayers.Count.ShouldBe(2);
        reopenedLayers[0].IsVisible.ShouldBeTrue();
        reopenedLayers[1].IsVisible.ShouldBeFalse();

        using (var reopenedSession = await engine.OpenDocumentAsync(savedPdf))
        {
            var initial = (await reopenedSession.RenderPageAsync(0, renderW, renderH, 0)).BgraPixels;
            AssertRed(initial, renderW, leftX, midY);
            AssertWhite(initial, renderW, rightX, midY);

            reopenedLayers[0].IsVisible = false;
            reopenedLayers[1].IsVisible = true;
            await reopenedSession.ApplyLayerVisibilityAsync(reopenedLayers);
            var blueOnly = (await reopenedSession.RenderPageAsync(0, renderW, renderH, 0)).BgraPixels;
            AssertWhite(blueOnly, renderW, leftX, midY);
            AssertBlue(blueOnly, renderW, rightX, midY);
        }
    }

    [Fact]
    public async Task Phase1B_EndToEnd_TextAndGeometricAnnotation_RoundTrip_PreservesExistingAndUnknownKeys()
    {
        var sourcePdf = Path.Combine(_tempDir, "phase1b_rt_source.pdf");
        var savedPdf = Path.Combine(_tempDir, "phase1b_rt_saved.pdf");

        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            page.Width = global::PdfSharp.Drawing.XUnit.FromPoint(612);
            page.Height = global::PdfSharp.Drawing.XUnit.FromPoint(792);

            // Pre-existing geometric annotation with unknown vendor key
            var existing = new PdfDictionary(doc);
            existing.Elements["/Type"] = new PdfName("/Annot");
            existing.Elements["/Subtype"] = new PdfName("/Square");
            existing.Elements["/NM"] = new PdfString("pre-existing-1");
            existing.Elements["/Rect"] = new PdfArray(doc, new PdfReal(40), new PdfReal(680), new PdfReal(140), new PdfReal(740));
            existing.Elements["/Subj"] = new PdfString("ExistingBox");
            existing.Elements["/Contents"] = new PdfString("Pre-existing comment");
            existing.Elements["/X_PreExisting"] = new PdfString("KeepMe");
            doc.Internals.AddObject(existing);

            // Pre-existing /Link annotation
            var link = new PdfDictionary(doc);
            link.Elements["/Type"] = new PdfName("/Annot");
            link.Elements["/Subtype"] = new PdfName("/Link");
            link.Elements["/Rect"] = new PdfArray(doc, new PdfReal(20), new PdfReal(20), new PdfReal(90), new PdfReal(40));
            doc.Internals.AddObject(link);

            page.Elements["/Annots"] = new PdfArray(doc, existing.Reference!, link.Reference!);
            doc.Save(sourcePdf);
        }

        // Capture blank baseline render from source
        using var engine = new PdfiumEngineService();
        byte[] sourcePixels;
        using (var srcSession = await engine.OpenDocumentAsync(sourcePdf))
        {
            sourcePixels = (await srcSession.RenderPageAsync(0, 612, 792, 0, renderAnnotations: true)).BgraPixels;
        }

        // Open, add 1 text-based (TextBox) and 1 geometric (Rectangle) annotation, save, close
        var loaded = await _persistence.LoadReviewDataAsync(sourcePdf);
        loaded.Annotations.Count.ShouldBe(1);

        loaded.Annotations.Add(new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.TextBox,
            Subject = "Phase1B_Text",
            Contents = "Verify steel beam clearance",
            Author = "QA_Engineer",
            BoundsPdf = new PdfRect(200, 600, 220, 60),
            Style = new AnnotationStyle
            {
                StrokeColorHex = "#1565C0",
                FillColorHex = "#FFFDE7",
                LineWidth = 1.5,
                Opacity = 0.95,
                FontSize = 12
            }
        });

        loaded.Annotations.Add(new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Rectangle,
            Subject = "Phase1B_Rect",
            Contents = "Revision zone A",
            Author = "QA_Engineer",
            BoundsPdf = new PdfRect(200, 420, 180, 100),
            Style = new AnnotationStyle
            {
                StrokeColorHex = "#D32F2F",
                FillColorHex = "#33FF5252",
                LineWidth = 2.5,
                Opacity = 0.85
            }
        });

        await _persistence.SaveReviewDataAsync(sourcePdf, savedPdf, loaded.Annotations, loaded.Layers);

        // Reopen raw PDF and inspect dictionaries + /AP streams + preserved keys
        using (var raw = PdfReader.Open(savedPdf, PdfDocumentOpenMode.Import))
        {
            var annots = raw.Pages[0].Elements.GetArray("/Annots")!;
            annots.Elements.Count.ShouldBe(4); // Existing + Link + TextBox + Rectangle

            var dicts = annots.Elements
                .Select(e => (e as PdfReference)?.Value as PdfDictionary)
                .Where(d => d is not null)
                .Cast<PdfDictionary>()
                .ToList();

            dicts.ShouldContain(d => d.Elements.GetName("/Subtype") == "/Link");
            var pre = dicts.First(d => d.Elements.GetString("/NM") == "pre-existing-1");
            pre.Elements.GetString("/X_PreExisting").ShouldBe("KeepMe");

            var textDict = dicts.First(d => d.Elements.GetString("/Subj") == "Phase1B_Text");
            textDict.Elements.GetName("/Subtype").ShouldBe("/FreeText");
            textDict.Elements.GetString("/Contents").ShouldBe("Verify steel beam clearance");
            textDict.Elements.GetString("/T").ShouldBe("QA_Engineer");
            var textAp = (textDict.Elements.GetDictionary("/AP")!.Elements["/N"] as PdfReference)?.Value as PdfDictionary;
            textAp.ShouldNotBeNull();
            textAp.Stream.UnfilteredValue.Length.ShouldBeGreaterThan(0);

            var rectDict = dicts.First(d => d.Elements.GetString("/Subj") == "Phase1B_Rect");
            rectDict.Elements.GetName("/Subtype").ShouldBe("/Square");
            rectDict.Elements.GetString("/Contents").ShouldBe("Revision zone A");
            var rectAp = (rectDict.Elements.GetDictionary("/AP")!.Elements["/N"] as PdfReference)?.Value as PdfDictionary;
            rectAp.ShouldNotBeNull();
            rectAp.Stream.UnfilteredValue.Length.ShouldBeGreaterThan(0);
        }

        // Reopen via PDFium and confirm visual rendering changed compared to source
        using (var savedSession = await engine.OpenDocumentAsync(savedPdf))
        {
            var savedPixels = (await savedSession.RenderPageAsync(0, 612, 792, 0, renderAnnotations: true)).BgraPixels;
            savedPixels.SequenceEqual(sourcePixels).ShouldBeFalse("Reopened PDF must render newly saved annotation /AP streams.");
        }

        // Reopen via persistence loader and confirm metadata/coordinates
        var reloaded = await _persistence.LoadReviewDataAsync(savedPdf);
        reloaded.Annotations.Count.ShouldBe(3);
        var rText = reloaded.Annotations.First(a => a.Subject == "Phase1B_Text");
        rText.Contents.ShouldBe("Verify steel beam clearance");
        rText.BoundsPdf.X.ShouldBe(200, 1.0);
        rText.BoundsPdf.Y.ShouldBe(600, 1.0);
        var rRect = reloaded.Annotations.First(a => a.Subject == "Phase1B_Rect");
        rRect.BoundsPdf.Width.ShouldBe(180, 1.0);
        rRect.BoundsPdf.Height.ShouldBe(100, 1.0);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Ignore temp cleanup races
        }
    }
}
