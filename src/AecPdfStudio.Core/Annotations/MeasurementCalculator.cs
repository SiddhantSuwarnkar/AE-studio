using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Annotations;

public static class MeasurementCalculator
{
    public static double Distance(IReadOnlyList<PdfPoint> points)
    {
        if (points.Count < 2) return 0;
        var sum = 0d;
        for (var i = 1; i < points.Count; i++)
            sum += PointDistance(points[i - 1], points[i]);
        return sum;
    }

    public static double ClosedArea(IReadOnlyList<PdfPoint> points)
    {
        if (points.Count < 3) return 0;
        var sum = 0d;
        for (var i = 0; i < points.Count; i++)
        {
            var next = points[(i + 1) % points.Count];
            sum += points[i].X * next.Y - next.X * points[i].Y;
        }
        return Math.Abs(sum) / 2d;
    }

    public static double PointDistance(PdfPoint a, PdfPoint b)
        => Math.Sqrt(Math.Pow(b.X - a.X, 2) + Math.Pow(b.Y - a.Y, 2));

    public static double DistanceScaled(PdfPoint a, PdfPoint b, double scaleX, double scaleY)
        => Math.Sqrt(Math.Pow((b.X - a.X) * scaleX, 2) + Math.Pow((b.Y - a.Y) * scaleY, 2));

    public static double PathDistanceScaled(IReadOnlyList<PdfPoint> points, double scaleX, double scaleY)
    {
        if (points.Count < 2) return 0;
        var sum = 0d;
        for (var i = 1; i < points.Count; i++)
            sum += DistanceScaled(points[i - 1], points[i], scaleX, scaleY);
        return sum;
    }

    public static double ClosedAreaScaled(IReadOnlyList<PdfPoint> points, double scaleX, double scaleY)
        => ClosedArea(points) * scaleX * scaleY;

    public static double ConvertPdfPointsToWorld(double pdfPoints, PageMeasurementCalibration? calibration)
    {
        if (calibration is null || calibration.PointsPerUnit <= 0) return 0;
        return pdfPoints / calibration.PointsPerUnit;
    }

    public static double ConvertPdfAreaToWorld(double pdfSquarePoints, PageMeasurementCalibration? calibration)
    {
        if (calibration is null || calibration.PointsPerUnit <= 0) return 0;
        return pdfSquarePoints / Math.Pow(calibration.PointsPerUnit, 2);
    }

    public static string Format(double value, MeasurementUnit unit, int precision)
        => $"{value.ToString($"F{Math.Clamp(precision, 0, 6)}", System.Globalization.CultureInfo.InvariantCulture)} {UnitSuffix(unit)}";

    public static string UnitSuffix(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.Feet => "ft",
        MeasurementUnit.Inches => "in",
        MeasurementUnit.Meters => "m",
        MeasurementUnit.Millimeters => "mm",
        MeasurementUnit.Centimeters => "cm",
        _ => unit.ToString()
    };
}
