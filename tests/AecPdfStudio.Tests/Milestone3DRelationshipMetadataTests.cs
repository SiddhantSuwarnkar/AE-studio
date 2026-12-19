using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.PdfSharp;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Drawing;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class Milestone3DRelationshipMetadataTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioM3D_{Guid.NewGuid():N}");

    public Milestone3DRelationshipMetadataTests() => Directory.CreateDirectory(_tempDir);

    [Fact]
    public async Task BluebeamGroupIrtDirection_IsDerivedFromGroupNestingAndPreservesRawAnnotations()
    {
        var path = CreateRelationshipPdf();
        var loaded = await new PdfSharpPersistenceService().LoadReviewDataAsync(path);

        loaded.Annotations.Count.ShouldBe(2);
        loaded.Annotations.Select(a => a.Id).ShouldContain("PARENT-NM");
        loaded.Annotations.Select(a => a.Id).ShouldContain("CHILD-NM");
        var relationship = loaded.Relationships.ShouldHaveSingleItem();
        relationship.RelationshipType.ShouldBe("GroupParentChild");
        relationship.SourceAnnotationId.ShouldBe("PARENT-NM");
        relationship.TargetAnnotationId.ShouldBe("CHILD-NM");
    }

    [Fact]
    public async Task ReplyIrt_IsKeptAsReplyAndNotReclassifiedAsGroup()
    {
        var path = Path.Combine(_tempDir, "reply.pdf");
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            var annots = new PdfArray(doc);
            var parent = AddAnnotation(doc, annots, "PARENT", "/Square", "Parent");
            var reply = AddAnnotation(doc, annots, "REPLY", "/Text", "Reply");
            reply.Elements["/IRT"] = parent.Reference!;
            reply.Elements.SetName("/RT", "/R");
            page.Elements["/Annots"] = annots;
            doc.Save(path);
        }

        var loaded = await new PdfSharpPersistenceService().LoadReviewDataAsync(path);
        loaded.Annotations.Count.ShouldBe(1);
        loaded.Annotations.Single(a => a.Id == "PARENT").Replies.Count.ShouldBe(1);
        loaded.Relationships.ShouldContain(r => r.RelationshipType == "Reply" && r.TargetAnnotationId == "PARENT");
    }

    [Fact]
    public async Task BsiColumnDataArray_PreservesPositionsWhenDefinitionsAreMissing()
    {
        var path = Path.Combine(_tempDir, "bsi-array.pdf");
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            var annots = new PdfArray(doc);
            var positionalAnnot = AddAnnotation(doc, annots, "POSITIONAL", "/Square", "Array");
            var values = new PdfArray(doc);
            values.Elements.Add(new PdfString("North"));
            values.Elements.Add(new PdfString(""));
            values.Elements.Add(new PdfString("Error"));
            positionalAnnot.Elements["/BSIColumnData"] = values;
            page.Elements["/Annots"] = annots;
            doc.Save(path);
        }

        var loaded = await new PdfSharpPersistenceService().LoadReviewDataAsync(path);
        loaded.CustomColumnNames.ShouldNotContain("North");
        var loadedAnnot = loaded.Annotations.Single();
        loadedAnnot.PositionalCustomColumnValues.Count.ShouldBe(3);
        loadedAnnot.PositionalCustomColumnValues[0].ShouldBe("North");
        loadedAnnot.PositionalCustomColumnValues[1].ShouldBe(string.Empty);
        loadedAnnot.PositionalCustomColumnValues[2].ShouldBe("Error");
    }

    [Fact]
    public async Task FloorPlanPdf_WhenPresent_PreservesAll45RawRecords()
    {
        var path = @"C:\Users\Admin\Downloads\Floor_Plan.pdf";
        if (!File.Exists(path)) return;
        var loaded = await new PdfSharpPersistenceService().LoadReviewDataAsync(path);
        loaded.Annotations.Count.ShouldBe(45);
    }

    [Fact]
    public async Task CreationAndModificationDatesRemainIndependentAndTimezoneAware()
    {
        var path = Path.Combine(_tempDir, "dates.pdf");
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            var annots = new PdfArray(doc);
            var annot = AddAnnotation(doc, annots, "DATED", "/Square", "Dated");
            annot.Elements.SetString("/CreationDate", "D:20180307141859-08'00'");
            annot.Elements.SetString("/M", "D:20180307141932-08'00'");
            page.Elements["/Annots"] = annots;
            doc.Save(path);
        }

        var loaded = await new PdfSharpPersistenceService().LoadReviewDataAsync(path);
        var annotation = loaded.Annotations.Single();
        annotation.CreatedUtc.ShouldNotBeNull();
        annotation.ModifiedUtc.ShouldNotBeNull();
        annotation.CreatedUtc!.Value.ToUniversalTime().ShouldBe(new DateTimeOffset(2018, 3, 7, 22, 18, 59, TimeSpan.Zero));
        annotation.ModifiedUtc!.Value.ToUniversalTime().ShouldBe(new DateTimeOffset(2018, 3, 7, 22, 19, 32, TimeSpan.Zero));
    }

    [Fact]
    public async Task SubtypeIntentAndIntentExtension_ImproveTypeIdentification()
    {
        var path = Path.Combine(_tempDir, "types.pdf");
        using (var doc = new PdfDocument())
        {
            var page = doc.AddPage();
            var annots = new PdfArray(doc);
            var callout = AddAnnotation(doc, annots, "CALLOUT", "/FreeText", "Callout");
            callout.Elements.SetName("/IT", "/FreeTextCallout");
            callout.Elements.SetName("/ITEx", "/PolyText");
            var cloud = AddAnnotation(doc, annots, "CLOUD", "/Polygon", "Cloud");
            cloud.Elements.SetName("/IT", "/PolygonCloud");
            page.Elements["/Annots"] = annots;
            doc.Save(path);
        }

        var loaded = await new PdfSharpPersistenceService().LoadReviewDataAsync(path);
        loaded.Annotations.Single(a => a.Id == "CALLOUT").Subtype.ShouldBe(AnnotationSubtype.Callout);
        loaded.Annotations.Single(a => a.Id == "CLOUD").Subtype.ShouldBe(AnnotationSubtype.Cloud);
    }

    private string CreateRelationshipPdf()
    {
        var path = Path.Combine(_tempDir, "relationship.pdf");
        using var doc = new PdfDocument();
        var page = doc.AddPage();
        var annots = new PdfArray(doc);
        var parent = AddAnnotation(doc, annots, "PARENT-NM", "/Polygon", "Parent");
        var child = AddAnnotation(doc, annots, "CHILD-NM", "/FreeText", "Child");
        child.Elements.SetName("/IT", "/FreeTextCallout");
        parent.Elements.SetName("/RT", "/Group");
        parent.Elements["/IRT"] = child.Reference!;

        var nesting = new PdfArray(doc);
        nesting.Elements.Add(new PdfString("Parent"));
        nesting.Elements.Add(new PdfString("CHILD-NM"));
        child.Elements["/GroupNesting"] = nesting;
        page.Elements["/Annots"] = annots;
        doc.Save(path);
        return path;
    }

    private static PdfDictionary AddAnnotation(PdfDocument doc, PdfArray annots, string nm, string subtype, string subject)
    {
        var annot = new PdfDictionary(doc);
        annot.Elements.SetName("/Type", "/Annot");
        annot.Elements.SetName("/Subtype", subtype);
        annot.Elements.SetString("/NM", nm);
        annot.Elements.SetString("/Subj", subject);
        annot.Elements.SetRectangle("/Rect", new PdfRectangle(new XPoint(10, 10), new XPoint(40, 40)));
        doc.Internals.AddObject(annot);
        annots.Elements.Add(annot.Reference!);
        return annot;
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }
}
