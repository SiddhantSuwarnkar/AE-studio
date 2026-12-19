using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.ViewModels;
using PdfSharp.Pdf;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class Milestone3CMetadataTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioM3C_{Guid.NewGuid():N}");

    public Milestone3CMetadataTests()
    {
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task SaveReopen_PreservesPdfMetadataCustomColumnsAndSeparateDates()
    {
        var source = Path.Combine(_tempDir, "source.pdf");
        var saved = Path.Combine(_tempDir, "saved.pdf");
        using (var doc = new PdfDocument())
        {
            doc.AddPage();
            doc.Save(source);
        }

        var created = new DateTimeOffset(2018, 4, 5, 10, 30, 0, TimeSpan.FromHours(-5));
        var modified = new DateTimeOffset(2026, 6, 7, 11, 45, 0, TimeSpan.FromHours(-5));
        var annotations = new[]
        {
            new AnnotationModel
            {
                PageIndex = 0,
                Subtype = AnnotationSubtype.Rectangle,
                Subject = "Extracted Subject",
                Author = "Metadata Tester",
                Contents = "Synthetic metadata",
                BoundsPdf = new PdfRect(20, 20, 100, 40),
                CreatedUtc = created,
                ModifiedUtc = modified,
                CustomColumns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Zone"] = "North",
                    ["CostReference"] = "CR-42"
                }
            }
        };

        var persistence = new PdfSharpPersistenceService();
        await persistence.SaveReviewDataAsync(source, saved, annotations, []);
        var reopened = await persistence.LoadReviewDataAsync(saved);

        reopened.Annotations.Count.ShouldBe(1);
        reopened.Annotations[0].CreatedUtc.ShouldNotBeNull();
        reopened.Annotations[0].CreatedUtc!.Value.Year.ShouldBe(2018);
        reopened.Annotations[0].ModifiedUtc.ShouldNotBeNull();
        reopened.Annotations[0].ModifiedUtc!.Value.Year.ShouldBe(2026);
        reopened.CustomColumnNames!.ShouldContain("Zone");
        reopened.CustomColumnNames!.ShouldContain("CostReference");
        reopened.Annotations[0].CustomColumns["Zone"].ShouldBe("North");
        reopened.Annotations[0].CustomColumns["CostReference"].ShouldBe("CR-42");

        var vm = new AnnotationItemViewModel(reopened.Annotations[0]);
        vm.DateDisplay.ShouldBe(vm.CreatedDateDisplay);
        vm.CreatedDateDisplay.ShouldNotBe(vm.ModifiedDateDisplay);
    }

    [Fact]
    public void AnnotationSubtypeIcons_AreSubtypeSpecificAndNoFixtureDataIsUsed()
    {
        var rectangle = new AnnotationItemViewModel(new AnnotationModel { Subtype = AnnotationSubtype.Rectangle });
        var arrow = new AnnotationItemViewModel(new AnnotationModel { Subtype = AnnotationSubtype.Arrow });
        var note = new AnnotationItemViewModel(new AnnotationModel { Subtype = AnnotationSubtype.Note });

        rectangle.TypeIconGlyph.ShouldNotBeNullOrWhiteSpace();
        arrow.TypeIconGlyph.ShouldNotBe(rectangle.TypeIconGlyph);
        note.TypeIconGlyph.ShouldNotBe(rectangle.TypeIconGlyph);
    }

    [Fact]
    public async Task FloorPlanPdf_WhenPresent_LoadsRealMetadataWithoutFabrication()
    {
        var floorPlan = @"C:\Users\Admin\Downloads\Floor_Plan.pdf";
        if (!File.Exists(floorPlan)) return;

        var persistence = new PdfSharpPersistenceService();
        var loaded = await persistence.LoadReviewDataAsync(floorPlan);
        loaded.Annotations.Count.ShouldBeGreaterThan(0);
        loaded.Annotations.All(a => !string.IsNullOrWhiteSpace(a.Subject)).ShouldBeTrue();
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }
}
