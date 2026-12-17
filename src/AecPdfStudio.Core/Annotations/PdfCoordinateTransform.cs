using AecPdfStudio.Core.Models;

namespace AecPdfStudio.Core.Annotations;

/// <summary>
/// Pure coordinate transformations between PDF User Space (bottom-left origin, 72 DPI points)
/// and Screen/DIP Space (top-left origin, 96 DPI * Zoom).
/// </summary>
public static class PdfCoordinateTransform
{
    public const double PointsToDip = 96.0 / 72.0;

    public static (double X, double Y) PdfToScreen(
        PdfPoint pdfPt,
        double pageWidthPt,
        double pageHeightPt,
        double zoomPercent,
        int rotationDegrees)
    {
        var scale = (zoomPercent / 100.0) * PointsToDip;
        var rot = ((rotationDegrees % 360) + 360) % 360;

        // PDF user space has origin at bottom-left, Y up.
        // Screen space has origin at top-left, Y down.
        return rot switch
        {
            90 => (pdfPt.Y * scale, pdfPt.X * scale),
            180 => ((pageWidthPt - pdfPt.X) * scale, pdfPt.Y * scale),
            270 => ((pageHeightPt - pdfPt.Y) * scale, (pageWidthPt - pdfPt.X) * scale),
            _ => (pdfPt.X * scale, (pageHeightPt - pdfPt.Y) * scale)
        };
    }

    public static PdfPoint ScreenToPdf(
        double screenX,
        double screenY,
        double pageWidthPt,
        double pageHeightPt,
        double zoomPercent,
        int rotationDegrees)
    {
        var scale = (zoomPercent / 100.0) * PointsToDip;
        if (scale <= 0) scale = 1.0;

        var ux = screenX / scale;
        var uy = screenY / scale;
        var rot = ((rotationDegrees % 360) + 360) % 360;

        return rot switch
        {
            90 => new PdfPoint(uy, ux),
            180 => new PdfPoint(pageWidthPt - ux, uy),
            270 => new PdfPoint(pageWidthPt - uy, pageHeightPt - ux),
            _ => new PdfPoint(ux, pageHeightPt - uy)
        };
    }

    public static (double X, double Y, double Width, double Height) PdfRectToScreen(
        PdfRect rect,
        double pageWidthPt,
        double pageHeightPt,
        double zoomPercent,
        int rotationDegrees)
    {
        var norm = rect.Normalized();
        var (x1, y1) = PdfToScreen(new PdfPoint(norm.Left, norm.Bottom), pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
        var (x2, y2) = PdfToScreen(new PdfPoint(norm.Right, norm.Top), pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);

        var minX = Math.Min(x1, x2);
        var minY = Math.Min(y1, y2);
        var w = Math.Abs(x2 - x1);
        var h = Math.Abs(y2 - y1);
        return (minX, minY, w, h);
    }

    public static PdfRect ScreenRectToPdf(
        double screenX,
        double screenY,
        double screenW,
        double screenH,
        double pageWidthPt,
        double pageHeightPt,
        double zoomPercent,
        int rotationDegrees)
    {
        var p1 = ScreenToPdf(screenX, screenY, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
        var p2 = ScreenToPdf(screenX + screenW, screenY + screenH, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
        return new PdfRect(
            Math.Min(p1.X, p2.X),
            Math.Min(p1.Y, p2.Y),
            Math.Abs(p2.X - p1.X),
            Math.Abs(p2.Y - p1.Y));
    }
}
