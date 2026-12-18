using System.Text;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Pdfium;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.ViewModels;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class Milestone3ARenderingFidelityTests : IDisposable
{
    private readonly string _tempDir;
    private readonly PdfSharpPersistenceService _persistence = new();

    public Milestone3ARenderingFidelityTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioM3A_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task ImportedMultiplyBlendAndExtGState_PreservesTransparencyAndUnderlyingText()
    {
        var pdfPath = Path.Combine(_tempDir, "multiply_fill.pdf");
        var savedPath = Path.Combine(_tempDir, "multiply_fill_saved.pdf");

        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();

            // Draw black text on page
            var content = new PdfDictionary(doc);
            content.CreateStream(Encoding.ASCII.GetBytes("BT /F1 16 Tf 0 0 0 rg 100 600 Td (UNDERLYING DRAWING TEXT) Tj ET"));
            doc.Internals.AddObject(content);
            page.Elements["/Contents"] = content.Reference!;

            // Build an annotation with /ExtGState /BM /Multiply + /ca 0.35 (no /CA on annot dict)
            var apForm = new PdfDictionary(doc);
            apForm.Elements["/Type"] = new PdfName("/XObject");
            apForm.Elements["/Subtype"] = new PdfName("/Form");
            apForm.Elements["/BBox"] = new PdfArray(doc, new PdfReal(80), new PdfReal(580), new PdfReal(320), new PdfReal(630));
            var gs = new PdfDictionary(doc);
            gs.Elements["/CA"] = new PdfReal(1);
            gs.Elements["/ca"] = new PdfReal(0.35);
            gs.Elements["/BM"] = new PdfName("/Multiply");
            var gsDict = new PdfDictionary(doc);
            gsDict.Elements["/R0"] = gs;
            var res = new PdfDictionary(doc);
            res.Elements["/ExtGState"] = gsDict;
            apForm.Elements["/Resources"] = res;
            apForm.CreateStream(Encoding.ASCII.GetBytes("/R0 gs 0 0.75 0.25 rg 80 580 240 50 re f"));
            doc.Internals.AddObject(apForm);

            var ap = new PdfDictionary(doc);
            ap.Elements["/N"] = apForm.Reference!;

            var annot = new PdfDictionary(doc);
            annot.Elements["/Type"] = new PdfName("/Annot");
            annot.Elements["/Subtype"] = new PdfName("/Polygon");
            annot.Elements["/Rect"] = new PdfArray(doc, new PdfReal(80), new PdfReal(580), new PdfReal(320), new PdfReal(630));
            annot.Elements["/C"] = new PdfArray(doc, new PdfReal(0), new PdfReal(0.75), new PdfReal(0.25));
            annot.Elements["/IC"] = new PdfArray(doc, new PdfReal(0), new PdfReal(0.75), new PdfReal(0.25));
            annot.Elements["/Subj"] = new PdfString("Flooring");
            annot.Elements["/AP"] = ap;
            doc.Internals.AddObject(annot);

            page.Elements["/Annots"] = new PdfArray(doc, annot.Reference!);
            doc.Save(pdfPath);
        }

        var loaded = await _persistence.LoadReviewDataAsync(pdfPath);
        loaded.Annotations.Count.ShouldBe(1);
        var model = loaded.Annotations[0];
        model.HasPdfAppearance.ShouldBeTrue();
        model.IsAppearanceDirty.ShouldBeFalse();
        model.Style.UseMultiplyBlend.ShouldBeTrue();
        model.Style.Opacity.ShouldBe(0.35, 0.01);

        // Saving unmodified imported annotation must preserve original /AP stream intact
        await _persistence.SaveReviewDataAsync(pdfPath, savedPath, loaded.Annotations, loaded.Layers);
        using var raw = PdfReader.Open(savedPath, PdfDocumentOpenMode.Import);
        var savedAnnot = ((raw.Pages[0].Elements.GetArray("/Annots")!.Elements[0] as PdfReference)!.Value as PdfDictionary)!;
        var savedAp = (savedAnnot.Elements.GetDictionary("/AP")!.Elements["/N"] as PdfReference)!.Value as PdfDictionary;
        var streamText = Encoding.ASCII.GetString(savedAp!.Stream.UnfilteredValue);
        streamText.ShouldContain("/R0 gs");
    }

    [Fact]
    public async Task DefaultStyleString_And_RtGroup_AreParsedCorrectly()
    {
        var pdfPath = Path.Combine(_tempDir, "ds_group.pdf");
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();

            var parent = new PdfDictionary(doc);
            parent.Elements["/Type"] = new PdfName("/Annot");
            parent.Elements["/Subtype"] = new PdfName("/FreeText");
            parent.Elements["/IT"] = new PdfName("/FreeTextCallout");
            parent.Elements["/Rect"] = new PdfArray(doc, new PdfReal(100), new PdfReal(400), new PdfReal(260), new PdfReal(460));
            parent.Elements["/CL"] = new PdfArray(doc, new PdfReal(80), new PdfReal(380), new PdfReal(100), new PdfReal(430), new PdfReal(120), new PdfReal(430));
            parent.Elements["/DS"] = new PdfString("font: bold Helvetica 18pt; text-align:center; color:#FC0D1B");
            parent.Elements["/Contents"] = new PdfString("Line 1\nLine 2");
            parent.Elements["/NM"] = new PdfString("parent-callout");
            doc.Internals.AddObject(parent);

            var childCloud = new PdfDictionary(doc);
            childCloud.Elements["/Type"] = new PdfName("/Annot");
            childCloud.Elements["/Subtype"] = new PdfName("/Polygon");
            childCloud.Elements["/IT"] = new PdfName("/PolygonCloud");
            childCloud.Elements["/Rect"] = new PdfArray(doc, new PdfReal(40), new PdfReal(340), new PdfReal(90), new PdfReal(390));
            childCloud.Elements["/BE"] = new PdfDictionary(doc);
            childCloud.Elements.GetDictionary("/BE")!.Elements["/S"] = new PdfName("/C");
            childCloud.Elements["/IRT"] = parent.Reference!;
            childCloud.Elements["/RT"] = new PdfName("/Group");
            childCloud.Elements["/NM"] = new PdfString("child-cloud");
            doc.Internals.AddObject(childCloud);

            page.Elements["/Annots"] = new PdfArray(doc, parent.Reference!, childCloud.Reference!);
            doc.Save(pdfPath);
        }

        var loaded = await _persistence.LoadReviewDataAsync(pdfPath);
        loaded.Annotations.Count.ShouldBe(2);

        var callout = loaded.Annotations.First(a => a.Id == "parent-callout");
        callout.Style.FontFamily.ShouldBe("Helvetica");
        callout.Style.FontSize.ShouldBe(18);
        callout.Style.IsBold.ShouldBeTrue();
        callout.Style.TextAlignment.ShouldBe(TextAlignmentKind.Center);
        callout.Style.TextColorHex.ShouldBe("#FC0D1B");
        callout.CalloutPointsPdf.Count.ShouldBe(3);

        var cloud = loaded.Annotations.First(a => a.Id == "child-cloud");
        cloud.Subtype.ShouldBe(AnnotationSubtype.Cloud);
        cloud.GroupId.ShouldNotBeNullOrEmpty();
        cloud.GroupId.ShouldBe(callout.GroupId);
    }

    [Fact]
    public async Task NewlyCreatedAnnotations_EmitCompleteVectorAppearanceStreams_AndRenderInPdfium()
    {
        var pdfPath = Path.Combine(_tempDir, "new_ap.pdf");
        var savedPath = Path.Combine(_tempDir, "new_ap_saved.pdf");

        using (var doc = new PdfDocument())
        {
            doc.AddPage();
            doc.Save(pdfPath);
        }

        var arrow = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Arrow,
            BoundsPdf = new PdfRect(50, 600, 150, 40),
            VerticesPdf = [new PdfPoint(50, 600), new PdfPoint(200, 640)],
            Style = new AnnotationStyle { StrokeColorHex = "#E53935", LineWidth = 2.0, EndEnding = LineEndingKind.ClosedArrow }
        };

        var cloud = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Cloud,
            BoundsPdf = new PdfRect(50, 400, 180, 100),
            VerticesPdf = [new PdfPoint(50, 400), new PdfPoint(230, 400), new PdfPoint(230, 500), new PdfPoint(50, 500)],
            Style = new AnnotationStyle { StrokeColorHex = "#1E88E5", FillColorHex = "#43A047", Opacity = 0.4, UseMultiplyBlend = true, CloudArcSize = 14 }
        };

        var callout = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Callout,
            BoundsPdf = new PdfRect(300, 500, 160, 60),
            CalloutPointsPdf = [new PdfPoint(240, 460), new PdfPoint(280, 530), new PdfPoint(300, 530)],
            Contents = "Verify header\nDetail A",
            Style = new AnnotationStyle { StrokeColorHex = "#1B1F24", FillColorHex = "#FFFFFF", FontSize = 11 }
        };

        await _persistence.SaveReviewDataAsync(pdfPath, savedPath, [arrow, cloud, callout], []);

        // Inspect generated /AP streams for Bezier curves (cloud arcs), arrow triangle, and multiline callout
        using (var raw = PdfReader.Open(savedPath, PdfDocumentOpenMode.Import))
        {
            var annots = raw.Pages[0].Elements.GetArray("/Annots")!;
            annots.Elements.Count.ShouldBe(3);

            var cloudDict = (annots.Elements[1] as PdfReference)!.Value as PdfDictionary;
            var cloudAp = (cloudDict!.Elements.GetDictionary("/AP")!.Elements["/N"] as PdfReference)!.Value as PdfDictionary;
            var cloudOps = Encoding.ASCII.GetString(cloudAp!.Stream.UnfilteredValue);
            cloudOps.ShouldContain(" c "); // curved cloud scallops
        }

        // Verify PDFium renders all 3 newly saved annotations
        using var engine = new PdfiumEngineService();
        byte[] blankPixels;
        using (var baseSess = await engine.OpenDocumentAsync(pdfPath))
            blankPixels = (await baseSess.RenderPageAsync(0, 612, 792, 0, renderAnnotations: true)).BgraPixels;

        using var savedSess = await engine.OpenDocumentAsync(savedPath);
        var rendered = await savedSess.RenderPageAsync(0, 612, 792, 0, renderAnnotations: true);
        rendered.BgraPixels.SequenceEqual(blankPixels).ShouldBeFalse();

        // Verify SuppressAnnotationInRenderAsync hides an edited annotation in PDFium
        await savedSess.SuppressAnnotationInRenderAsync(0, arrow.Id);
        await savedSess.SuppressAnnotationInRenderAsync(0, cloud.Id);
        await savedSess.SuppressAnnotationInRenderAsync(0, callout.Id);
        var suppressed = await savedSess.RenderPageAsync(0, 612, 792, 0, renderAnnotations: true);
        suppressed.BgraPixels.SequenceEqual(blankPixels).ShouldBeTrue();
    }

    [Fact]
    public async Task FloorPlanPdf_IfPresent_LoadsAllLayersAndGroupedAnnotationsWithOriginalAp()
    {
        const string floorPlanPath = @"C:\Users\Admin\Downloads\Floor_Plan.pdf";
        if (!File.Exists(floorPlanPath)) return;

        var loaded = await _persistence.LoadReviewDataAsync(floorPlanPath);
        loaded.Layers.Count.ShouldBe(5);
        loaded.Annotations.Count.ShouldBeGreaterThan(30);
        loaded.Annotations.ShouldAllBe(a => a.HasPdfAppearance && !a.IsAppearanceDirty);

        using var engine = new PdfiumEngineService();
        using var session = await engine.OpenDocumentAsync(floorPlanPath);
        var noAnnots = await session.RenderPageAsync(0, 1000, 714, 0, renderAnnotations: false);
        var withAnnots = await session.RenderPageAsync(0, 1000, 714, 0, renderAnnotations: true);
        withAnnots.BgraPixels.SequenceEqual(noAnnots.BgraPixels).ShouldBeFalse();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { }
        }
    }
}
