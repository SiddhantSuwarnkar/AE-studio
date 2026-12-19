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

    /// <summary>
    /// Resizes a PDF rectangle by dragging one of the 8 screen-space handles:
    /// 0=TL, 1=T, 2=TR, 3=L, 4=R, 5=BL, 6=B, 7=BR.
    /// Operates in screen space so the dragged visual edge and anchored opposite edge
    /// stay accurate across 0°, 90°, 180°, and 270° page rotations and all zoom levels.
    /// </summary>
    public static PdfRect ResizeRectByScreenHandle(
        PdfRect originalPdfRect,
        int screenHandleIndex,
        double cursorScreenX,
        double cursorScreenY,
        double pageWidthPt,
        double pageHeightPt,
        double zoomPercent,
        int rotationDegrees,
        double minPdfSizePt = 8.0)
    {
        var scale = (zoomPercent / 100.0) * PointsToDip;
        if (scale <= 0) scale = 1.0;

        var (sx, sy, sw, sh) = PdfRectToScreen(originalPdfRect, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
        var sLeft = sx;
        var sTop = sy;
        var sRight = sx + sw;
        var sBottom = sy + sh;
        var minScreen = Math.Max(1.0, minPdfSizePt * scale);

        if (screenHandleIndex is 0 or 3 or 5) sLeft = Math.Min(sRight - minScreen, cursorScreenX);
        if (screenHandleIndex is 2 or 4 or 7) sRight = Math.Max(sLeft + minScreen, cursorScreenX);
        if (screenHandleIndex is 0 or 1 or 2) sTop = Math.Min(sBottom - minScreen, cursorScreenY);
        if (screenHandleIndex is 5 or 6 or 7) sBottom = Math.Max(sTop + minScreen, cursorScreenY);

        return ScreenRectToPdf(sLeft, sTop, sRight - sLeft, sBottom - sTop, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
    }
}
