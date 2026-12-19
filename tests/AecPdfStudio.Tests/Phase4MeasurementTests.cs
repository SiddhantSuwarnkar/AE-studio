using AecPdfStudio.Core.Annotations;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.PdfSharp;
using AecPdfStudio.ViewModels;
using PdfSharp.Pdf;
using Shouldly;

namespace AecPdfStudio.Tests;

public sealed class Phase4MeasurementTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), $"AecPdfStudioP4_{Guid.NewGuid():N}");

    public Phase4MeasurementTests() => Directory.CreateDirectory(_tempDir);

    [Fact]
    public void DistancePerimeterAndAreaUsePdfCoordinates()
    {
        var points = new[] { new PdfPoint(0, 0), new PdfPoint(72, 0), new PdfPoint(72, 72) };
        MeasurementCalculator.Distance(points).ShouldBe(144d, 0.0001);
        MeasurementCalculator.Distance([points[0], points[1], points[2], points[0]]).ShouldBe(245.823, 0.01);
        MeasurementCalculator.ClosedArea(points).ShouldBe(2592d);
    }

    [Fact]
    public void CalibrationAndUnitFormattingAreNumerical()
    {
        var calibration = new PageMeasurementCalibration
        {
            PageIndex = 0,
            ReferencePdfDistance = 72,
            KnownWorldDistance = 12,
            Unit = MeasurementUnit.Inches,
            Precision = 1
        };
        MeasurementCalculator.ConvertPdfPointsToWorld(144, calibration).ShouldBe(24d);
        MeasurementCalculator.ConvertPdfAreaToWorld(5184, calibration).ShouldBe(144d);
        MeasurementCalculator.Format(24.125, MeasurementUnit.Inches, 2).ShouldBe("24.12 in");
    }

    [Fact]
    public void IndependentXYScalesUseRequiredDistanceAndAreaFormula()
    {
        var points = new[] { new PdfPoint(0, 0), new PdfPoint(3, 4) };
        MeasurementCalculator.DistanceScaled(points[0], points[1], 2, 3)
            .ShouldBe(Math.Sqrt(180d), 0.0001);

        var polygon = new[] { new PdfPoint(0, 0), new PdfPoint(10, 0), new PdfPoint(10, 5), new PdfPoint(0, 5) };
        MeasurementCalculator.ClosedAreaScaled(polygon, 2, 3).ShouldBe(300d);

        var path = new[] { new PdfPoint(0, 0), new PdfPoint(3, 0), new PdfPoint(3, 4) };
        MeasurementCalculator.PathDistanceScaled(path, 2, 3).ShouldBe(6 + 12d);
    }

    [Fact]
    public void RotationAndZoomDoNotEnterCalculator()
    {
        var points = new[] { new PdfPoint(10, 20), new PdfPoint(110, 20) };
        var calibration = new PageMeasurementCalibration
        {
            ReferencePdfDistance = 100,
            KnownWorldDistance = 10,
            Unit = MeasurementUnit.Feet
        };
        MeasurementCalculator.ConvertPdfPointsToWorld(MeasurementCalculator.Distance(points), calibration)
            .ShouldBe(10d);
    }

    [Fact]
    public void LargeFormatPointsScaleThroughCalibration()
    {
        var calibration = new PageMeasurementCalibration
        {
            ReferencePdfDistance = 3024,
            KnownWorldDistance = 42,
            Unit = MeasurementUnit.Feet
        };
        MeasurementCalculator.ConvertPdfPointsToWorld(3024, calibration).ShouldBe(42d);
    }

    [Fact]
    public async Task MeasurementsAndPageCalibrationSaveAndReopen()
    {
        var source = Path.Combine(_tempDir, "source.pdf");
        var saved = Path.Combine(_tempDir, "saved.pdf");
        using (var doc = new PdfDocument())
        {
            doc.AddPage();
            doc.Save(source);
        }

        var distance = new AnnotationModel
        {
            PageIndex = 0,
            Subtype = AnnotationSubtype.Distance,
            Subject = "Distance",
            VerticesPdf = [new PdfPoint(10, 10), new PdfPoint(82, 10)],
            BoundsPdf = new PdfRect(10, 10, 72, 1),
            MeasurementUnit = MeasurementUnit.Feet,
            MeasurementPrecision = 2,
            MeasurementValue = 10
        };
        var calibration = new PageMeasurementCalibration
        {
            PageIndex = 0,
            ReferencePdfDistance = 72,
            KnownWorldDistance = 10,
            Unit = MeasurementUnit.Feet,
            Precision = 2
        };

        var persistence = new PdfSharpPersistenceService();
        await persistence.SaveReviewDataAsync(source, saved, [distance], [], [calibration]);
        var reopened = await persistence.LoadReviewDataAsync(saved);

        reopened.Annotations.Count.ShouldBe(1);
        reopened.Annotations[0].Subtype.ShouldBe(AnnotationSubtype.Distance);
        reopened.Annotations[0].VerticesPdf.Count.ShouldBe(2);
        reopened.PageMeasurementCalibrations!.Count.ShouldBe(1);
        reopened.PageMeasurementCalibrations[0].PageIndex.ShouldBe(0);
        reopened.PageMeasurementCalibrations[0].KnownWorldDistance.ShouldBe(10);
    }

    [Fact]
    public void CountAndUndoRedoCommandsUseExistingAnnotationModel()
    {
        var count = new AnnotationModel
        {
            Subtype = AnnotationSubtype.Count,
            VerticesPdf = [new PdfPoint(1, 1), new PdfPoint(2, 2)],
            MeasurementValue = 2
        };
        var undoRedo = new UndoRedoManager();
        var oldSubject = count.Subject;
        undoRedo.Execute(new UpdateAnnotationTextCommand(count, AnnotationTextField.Subject, oldSubject, "Count set"));
        count.Subject.ShouldBe("Count set");
        undoRedo.Undo();
        count.Subject.ShouldBe(oldSubject);
        undoRedo.Redo();
        count.Subject.ShouldBe("Count set");
    }

    [Fact]
    public void MarkupsListTypeMappingIncludesMeasurements()
    {
        var distance = new AnnotationItemViewModel(new AnnotationModel { Subtype = AnnotationSubtype.Distance });
        var perimeter = new AnnotationItemViewModel(new AnnotationModel { Subtype = AnnotationSubtype.Perimeter });
        var area = new AnnotationItemViewModel(new AnnotationModel { Subtype = AnnotationSubtype.Area });
        var count = new AnnotationItemViewModel(new AnnotationModel { Subtype = AnnotationSubtype.Count });

        distance.TypeDisplayName.ShouldBe("Distance");
        perimeter.TypeDisplayName.ShouldBe("Perimeter");
        area.TypeDisplayName.ShouldBe("Area");
        count.TypeDisplayName.ShouldBe("Count");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
            Directory.Delete(_tempDir, true);
    }
}
