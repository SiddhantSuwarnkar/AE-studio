using AecPdfStudio.Core.Annotations;
using AecPdfStudio.Core.Models;
using AecPdfStudio.ViewModels;
using SkiaSharp;

namespace AecPdfStudio.Desktop.Rendering;

/// <summary>
/// Renders all 21 interactive PDF annotation subtypes, selection handles, and live tool previews via SkiaSharp.
/// </summary>
public static class SkiaAnnotationRenderer
{
    public static void RenderPageOverlay(
        SKCanvas canvas,
        int widthPx,
        int heightPx,
        double pageWidthPt,
        double pageHeightPt,
        double zoomPercent,
        int rotationDegrees,
        double dpiScale,
        IEnumerable<AnnotationItemViewModel> annotations,
        AnnotationModel? previewAnnotation,
        PdfRect? marqueeRectPdf = null)
    {
        canvas.Clear(SKColors.Transparent);
        canvas.Save();
        canvas.Scale((float)dpiScale);

        foreach (var item in annotations)
        {
            if (!item.IsVisible) continue;
            DrawAnnotation(canvas, item.Model, item.IsSelected, item.IsEffectivelyLocked, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
        }

        if (previewAnnotation is not null)
        {
            DrawAnnotation(canvas, previewAnnotation, isSelected: false, isEffectivelyLocked: false, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
        }

        if (marqueeRectPdf is { } mr)
        {
            var (mx, my, mw, mh) = PdfCoordinateTransform.PdfRectToScreen(mr, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
            var mRect = new SKRect((float)mx, (float)my, (float)(mx + mw), (float)(my + mh));
            using var mFill = new SKPaint { Style = SKPaintStyle.Fill, Color = new SKColor(38, 139, 210, 45) };
            using var mStroke = new SKPaint { Style = SKPaintStyle.Stroke, Color = new SKColor(38, 139, 210, 220), StrokeWidth = 1.2f, PathEffect = SKPathEffect.CreateDash([4f, 3f], 0) };
            canvas.DrawRect(mRect, mFill);
            canvas.DrawRect(mRect, mStroke);
        }

        canvas.Restore();
    }

    private static void DrawAnnotation(
        SKCanvas canvas,
        AnnotationModel m,
        bool isSelected,
        bool isEffectivelyLocked,
        double pageWidthPt,
        double pageHeightPt,
        double zoomPercent,
        int rotationDegrees)
    {
        var (sx, sy, sw, sh) = PdfCoordinateTransform.PdfRectToScreen(m.BoundsPdf, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
        var rect = new SKRect((float)sx, (float)sy, (float)(sx + sw), (float)(sy + sh));

        // Unmodified imported annotations with valid /AP streams are rendered natively by PDFium;
        // SkiaSharp only draws selection/lock handles on top so original /AP fidelity is preserved.
        if (m.HasPdfAppearance && !m.IsAppearanceDirty)
        {
            if (isSelected)
                DrawSelectionHandles(canvas, rect, isEffectivelyLocked);
            return;
        }

        var scale = (float)((zoomPercent / 100.0) * PdfCoordinateTransform.PointsToDip);
        var strokeColor = ParseColor(m.Style.StrokeColorHex, m.Style.Opacity);
        var fillColor = ParseColor(m.Style.FillColorHex, m.Style.Opacity);

        using var strokePaint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            Color = strokeColor,
            StrokeWidth = Math.Max(1f, (float)(m.Style.LineWidth * scale)),
            IsAntialias = true,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round
        };

        if (m.Style.LineStyle == LineStyleKind.Dashed)
            strokePaint.PathEffect = SKPathEffect.CreateDash([6f * scale, 3f * scale], 0);
        else if (m.Style.LineStyle == LineStyleKind.Dotted)
            strokePaint.PathEffect = SKPathEffect.CreateDash([2f * scale, 2f * scale], 0);

        using var fillPaint = new SKPaint
        {
            Style = SKPaintStyle.Fill,
            Color = fillColor,
            BlendMode = m.Style.UseMultiplyBlend ? SKBlendMode.Multiply : SKBlendMode.SrcOver,
            IsAntialias = true
        };

        canvas.Save();
        if (Math.Abs(m.RotationDegrees) > 0.01)
        {
            canvas.RotateDegrees((float)m.RotationDegrees, rect.MidX, rect.MidY);
        }

        switch (m.Subtype)
        {
            case AnnotationSubtype.Distance:
            case AnnotationSubtype.Perimeter:
            case AnnotationSubtype.Area:
                if (m.VerticesPdf.Count >= 2)
                {
                    for (var i = 1; i < m.VerticesPdf.Count; i++)
                    {
                        var (x1, y1) = PdfCoordinateTransform.PdfToScreen(m.VerticesPdf[i - 1], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                        var (x2, y2) = PdfCoordinateTransform.PdfToScreen(m.VerticesPdf[i], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                        canvas.DrawLine((float)x1, (float)y1, (float)x2, (float)y2, strokePaint);
                    }
                    if (m.Subtype == AnnotationSubtype.Area && m.VerticesPdf.Count >= 3)
                    {
                        var (fx, fy) = PdfCoordinateTransform.PdfToScreen(m.VerticesPdf[^1], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                        var (lx, ly) = PdfCoordinateTransform.PdfToScreen(m.VerticesPdf[0], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                        canvas.DrawLine((float)fx, (float)fy, (float)lx, (float)ly, strokePaint);
                    }
                }
                if (!string.IsNullOrWhiteSpace(m.Contents))
                {
                    var labelPoint = m.VerticesPdf.Count > 0 ? m.VerticesPdf[m.VerticesPdf.Count / 2] : new PdfPoint(rect.MidX, rect.MidY);
                    var (lx, ly) = PdfCoordinateTransform.PdfToScreen(labelPoint, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                    using var textPaint = new SKPaint
                    {
                        Color = strokePaint.Color,
                        IsAntialias = true,
                        TextSize = Math.Max(10f, (float)(12 * zoomPercent / 100))
                    };
                    canvas.DrawText(m.Contents, (float)lx, (float)ly - 4, textPaint);
                }
                break;
            case AnnotationSubtype.Count:
                foreach (var point in m.VerticesPdf)
                {
                    var (x, y) = PdfCoordinateTransform.PdfToScreen(point, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                    canvas.DrawCircle((float)x, (float)y, 5 * (float)(zoomPercent / 100), strokePaint);
                }
                if (!string.IsNullOrWhiteSpace(m.Contents) && m.VerticesPdf.Count > 0)
                {
                    var (x, y) = PdfCoordinateTransform.PdfToScreen(m.VerticesPdf[0], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                    using var textPaint = new SKPaint { Color = strokePaint.Color, IsAntialias = true, TextSize = 12f };
                    canvas.DrawText(m.Contents, (float)x + 7, (float)y - 7, textPaint);
                }
                break;
            case AnnotationSubtype.Rectangle:
                if (fillColor.Alpha > 0) canvas.DrawRect(rect, fillPaint);
                if (strokeColor.Alpha > 0) canvas.DrawRect(rect, strokePaint);
                break;

            case AnnotationSubtype.Ellipse:
                if (fillColor.Alpha > 0) canvas.DrawOval(rect, fillPaint);
                if (strokeColor.Alpha > 0) canvas.DrawOval(rect, strokePaint);
                break;

            case AnnotationSubtype.Highlight:
                using (var hlPaint = new SKPaint
                {
                    Style = SKPaintStyle.Fill,
                    Color = ParseColor(m.Style.StrokeColorHex, Math.Min(m.Style.Opacity, 0.45)),
                    BlendMode = SKBlendMode.Multiply,
                    IsAntialias = true
                })
                {
                    foreach (var q in GetTextMarkupScreenRects(m, rect, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees))
                        canvas.DrawRect(q, hlPaint);
                }
                break;

            case AnnotationSubtype.Underline:
                foreach (var q in GetTextMarkupScreenRects(m, rect, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees))
                    canvas.DrawLine(q.Left, q.Bottom, q.Right, q.Bottom, strokePaint);
                break;

            case AnnotationSubtype.Strikeout:
                foreach (var q in GetTextMarkupScreenRects(m, rect, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees))
                    canvas.DrawLine(q.Left, q.MidY, q.Right, q.MidY, strokePaint);
                break;

            case AnnotationSubtype.Squiggly:
                foreach (var q in GetTextMarkupScreenRects(m, rect, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees))
                    DrawSquiggly(canvas, q, strokePaint, scale);
                break;

            case AnnotationSubtype.Line:
            case AnnotationSubtype.Arrow:
                if (m.VerticesPdf.Count >= 2)
                {
                    var p0 = ToScreen(m.VerticesPdf[0], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                    var p1 = ToScreen(m.VerticesPdf[1], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                    canvas.DrawLine(p0, p1, strokePaint);
                    DrawLineEnding(canvas, p1, p0, m.Style.StartEnding, strokePaint, scale);
                    var endType = m.Subtype == AnnotationSubtype.Arrow && m.Style.EndEnding == LineEndingKind.None
                        ? LineEndingKind.ClosedArrow
                        : m.Style.EndEnding;
                    DrawLineEnding(canvas, p0, p1, endType, strokePaint, scale);
                }
                break;

            case AnnotationSubtype.Arc:
                if (m.VerticesPdf.Count >= 2)
                {
                    var p0 = ToScreen(m.VerticesPdf[0], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                    var p1 = ToScreen(m.VerticesPdf[1], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                    var ctrl = m.VerticesPdf.Count >= 3
                        ? ToScreen(m.VerticesPdf[2], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees)
                        : new SKPoint((p0.X + p1.X) / 2f, Math.Min(p0.Y, p1.Y) - 40f * scale);
                    using var arcPath = new SKPath();
                    arcPath.MoveTo(p0);
                    arcPath.QuadTo(ctrl, p1);
                    canvas.DrawPath(arcPath, strokePaint);
                }
                break;

            case AnnotationSubtype.Polyline:
            case AnnotationSubtype.Polygon:
                if (m.VerticesPdf.Count >= 2)
                {
                    using var path = new SKPath();
                    path.MoveTo(ToScreen(m.VerticesPdf[0], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees));
                    for (var i = 1; i < m.VerticesPdf.Count; i++)
                        path.LineTo(ToScreen(m.VerticesPdf[i], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees));
                    if (m.Subtype == AnnotationSubtype.Polygon)
                    {
                        path.Close();
                        if (fillColor.Alpha > 0) canvas.DrawPath(path, fillPaint);
                    }
                    canvas.DrawPath(path, strokePaint);
                }
                break;

            case AnnotationSubtype.Cloud:
            case AnnotationSubtype.CloudPlus:
                DrawCloud(canvas, m, rect, strokePaint, fillPaint, fillColor.Alpha > 0, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees, scale);
                if (m.Subtype == AnnotationSubtype.CloudPlus)
                    DrawCalloutBox(canvas, m, rect, strokePaint, fillPaint, scale, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                break;

            case AnnotationSubtype.Pen:
                foreach (var stroke in m.InkStrokesPdf)
                {
                    if (stroke.Count < 2) continue;
                    using var inkPath = new SKPath();
                    inkPath.MoveTo(ToScreen(stroke[0], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees));
                    for (var i = 1; i < stroke.Count; i++)
                        inkPath.LineTo(ToScreen(stroke[i], pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees));
                    canvas.DrawPath(inkPath, strokePaint);
                }
                break;

            case AnnotationSubtype.Note:
                using (var noteFill = new SKPaint { Style = SKPaintStyle.Fill, Color = new SKColor(255, 241, 118, (byte)(m.Style.Opacity * 255)), IsAntialias = true })
                using (var noteBorder = new SKPaint { Style = SKPaintStyle.Stroke, Color = new SKColor(245, 127, 23), StrokeWidth = 1.5f * scale, IsAntialias = true })
                {
                    var noteRect = new SKRect(rect.Left, rect.Top, rect.Left + Math.Max(22 * scale, rect.Width), rect.Top + Math.Max(22 * scale, rect.Height));
                    canvas.DrawRoundRect(noteRect, 3 * scale, 3 * scale, noteFill);
                    canvas.DrawRoundRect(noteRect, 3 * scale, 3 * scale, noteBorder);
                }
                break;

            case AnnotationSubtype.TextBox:
            case AnnotationSubtype.Typewriter:
            case AnnotationSubtype.Callout:
                DrawCalloutBox(canvas, m, rect, strokePaint, fillPaint, scale, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
                break;

            case AnnotationSubtype.Stamp:
                if (fillColor.Alpha > 0) canvas.DrawRoundRect(rect, 4 * scale, 4 * scale, fillPaint);
                canvas.DrawRoundRect(rect, 4 * scale, 4 * scale, strokePaint);
                DrawCenteredText(canvas, string.IsNullOrWhiteSpace(m.Contents) ? "APPROVED" : m.Contents, rect, strokeColor, (float)(m.Style.FontSize * scale), true);
                break;

            case AnnotationSubtype.Image:
                if (m.ImageBytesPng is { Length: > 0 })
                {
                    using var skBmp = SKBitmap.Decode(m.ImageBytesPng);
                    if (skBmp is not null)
                        canvas.DrawBitmap(skBmp, rect);
                }
                else
                {
                    canvas.DrawRect(rect, strokePaint);
                }
                break;
        }

        canvas.Restore();

        if (isSelected)
        {
            DrawSelectionHandles(canvas, rect, isEffectivelyLocked);
        }
    }

    private static void DrawCalloutBox(
        SKCanvas canvas,
        AnnotationModel m,
        SKRect rect,
        SKPaint strokePaint,
        SKPaint fillPaint,
        float scale,
        double pw,
        double ph,
        double zoom,
        int rot)
    {
        if (m.CalloutPointsPdf.Count >= 2)
        {
            var p0 = ToScreen(m.CalloutPointsPdf[0], pw, ph, zoom, rot);
            var p1 = ToScreen(m.CalloutPointsPdf[1], pw, ph, zoom, rot);
            canvas.DrawLine(p0, p1, strokePaint);
            DrawLineEnding(canvas, p1, p0, LineEndingKind.ClosedArrow, strokePaint, scale);
            if (m.CalloutPointsPdf.Count >= 3)
            {
                var p2 = ToScreen(m.CalloutPointsPdf[2], pw, ph, zoom, rot);
                canvas.DrawLine(p1, p2, strokePaint);
            }
        }

        if (m.Subtype != AnnotationSubtype.Typewriter)
        {
            if (fillPaint.Color.Alpha > 0) canvas.DrawRect(rect, fillPaint);
            if (strokePaint.Color.Alpha > 0) canvas.DrawRect(rect, strokePaint);
        }

        var text = string.IsNullOrWhiteSpace(m.Contents) ? m.Subtype.ToString() : m.Contents;
        var textColor = ParseColor(m.Style.TextColorHex, m.Style.Opacity);
        using var font = new SKFont(SKTypeface.FromFamilyName(
            m.Style.FontFamily,
            m.Style.IsBold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal,
            SKFontStyleWidth.Normal,
            m.Style.IsItalic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright),
            Math.Max(6f, (float)(m.Style.FontSize * scale)));
        using var textPaint = new SKPaint { Color = textColor, IsAntialias = true };

        var x = m.Style.TextAlignment switch
        {
            TextAlignmentKind.Center => rect.MidX,
            TextAlignmentKind.Right => rect.Right - 4 * scale,
            _ => rect.Left + 4 * scale
        };
        var align = m.Style.TextAlignment switch
        {
            TextAlignmentKind.Center => SKTextAlign.Center,
            TextAlignmentKind.Right => SKTextAlign.Right,
            _ => SKTextAlign.Left
        };
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var y = rect.Top + font.Size + 4 * scale;
        foreach (var line in lines)
        {
            canvas.DrawText(line, x, y, align, font, textPaint);
            y += font.Size * 1.2f;
        }
    }

    private static void DrawCloud(
        SKCanvas canvas,
        AnnotationModel m,
        SKRect rect,
        SKPaint strokePaint,
        SKPaint fillPaint,
        bool hasFill,
        double pw,
        double ph,
        double zoom,
        int rot,
        float scale)
    {
        var pts = m.VerticesPdf.Count >= 3
            ? m.VerticesPdf.Select(v => ToScreen(v, pw, ph, zoom, rot)).ToList()
            : [new SKPoint(rect.Left, rect.Top), new SKPoint(rect.Right, rect.Top), new SKPoint(rect.Right, rect.Bottom), new SKPoint(rect.Left, rect.Bottom)];

        var arcSize = Math.Max(8f, (float)(m.Style.CloudArcSize * scale));
        using var path = new SKPath();
        path.MoveTo(pts[0]);

        for (var i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var len = MathF.Sqrt(dx * dx + dy * dy);
            if (len < 1f) continue;

            var steps = Math.Max(1, (int)MathF.Round(len / arcSize));
            var nx = dy / len;
            var ny = -dx / len;
            var bulge = Math.Min(arcSize * 0.45f, len / (steps * 2f));

            for (var s = 0; s < steps; s++)
            {
                var t0 = (float)s / steps;
                var t1 = (float)(s + 1) / steps;
                var pStart = new SKPoint(a.X + dx * t0, a.Y + dy * t0);
                var pEnd = new SKPoint(a.X + dx * t1, a.Y + dy * t1);
                var ctrl = new SKPoint((pStart.X + pEnd.X) / 2f + nx * bulge, (pStart.Y + pEnd.Y) / 2f + ny * bulge);
                path.QuadTo(ctrl, pEnd);
            }
        }
        path.Close();
        if (hasFill) canvas.DrawPath(path, fillPaint);
        canvas.DrawPath(path, strokePaint);
    }

    private static void DrawSquiggly(SKCanvas canvas, SKRect rect, SKPaint paint, float scale)
    {
        var step = Math.Max(3f, 4f * scale);
        using var path = new SKPath();
        path.MoveTo(rect.Left, rect.Bottom);
        var up = true;
        for (var x = rect.Left + step; x <= rect.Right; x += step)
        {
            path.LineTo(x, up ? rect.Bottom - 3f * scale : rect.Bottom);
            up = !up;
        }
        canvas.DrawPath(path, paint);
    }

    private static void DrawLineEnding(SKCanvas canvas, SKPoint from, SKPoint to, LineEndingKind kind, SKPaint paint, float scale)
    {
        if (kind == LineEndingKind.None) return;
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 1f) return;

        var ux = dx / len;
        var uy = dy / len;
        var size = Math.Max(8f, 10f * scale);
        var px = -uy;
        var py = ux;

        if (kind is LineEndingKind.ClosedArrow or LineEndingKind.OpenArrow)
        {
            var left = new SKPoint(to.X - ux * size + px * size * 0.45f, to.Y - uy * size + py * size * 0.45f);
            var right = new SKPoint(to.X - ux * size - px * size * 0.45f, to.Y - uy * size - py * size * 0.45f);
            using var path = new SKPath();
            path.MoveTo(left);
            path.LineTo(to);
            path.LineTo(right);
            if (kind == LineEndingKind.ClosedArrow)
            {
                path.Close();
                using var fill = new SKPaint { Style = SKPaintStyle.Fill, Color = paint.Color, IsAntialias = true };
                canvas.DrawPath(path, fill);
            }
            else
            {
                canvas.DrawPath(path, paint);
            }
        }
        else if (kind == LineEndingKind.Circle)
        {
            canvas.DrawCircle(to, size * 0.35f, paint);
        }
        else if (kind == LineEndingKind.Butt)
        {
            canvas.DrawLine(
                new SKPoint(to.X + px * size * 0.5f, to.Y + py * size * 0.5f),
                new SKPoint(to.X - px * size * 0.5f, to.Y - py * size * 0.5f),
                paint);
        }
    }

    private static void DrawCenteredText(SKCanvas canvas, string text, SKRect rect, SKColor color, float fontSize, bool bold)
    {
        using var font = new SKFont(SKTypeface.FromFamilyName("Arial", bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright), Math.Max(8f, fontSize));
        using var paint = new SKPaint { Color = color, IsAntialias = true };
        canvas.DrawText(text, rect.MidX, rect.MidY + font.Size * 0.35f, SKTextAlign.Center, font, paint);
    }

    private static void DrawSelectionHandles(SKCanvas canvas, SKRect rect, bool isLocked)
    {
        var accent = isLocked ? new SKColor(251, 140, 0) : new SKColor(30, 110, 235);
        using var border = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            Color = accent,
            StrokeWidth = 1.5f,
            PathEffect = SKPathEffect.CreateDash([4f, 3f], 0),
            IsAntialias = true
        };
        canvas.DrawRect(rect, border);

        if (isLocked) return;

        using var handleFill = new SKPaint { Style = SKPaintStyle.Fill, Color = SKColors.White, IsAntialias = true };
        using var handleStroke = new SKPaint { Style = SKPaintStyle.Stroke, Color = accent, StrokeWidth = 1.5f, IsAntialias = true };

        var pts = new SKPoint[]
        {
            new(rect.Left, rect.Top), new(rect.MidX, rect.Top), new(rect.Right, rect.Top),
            new(rect.Left, rect.MidY), new(rect.Right, rect.MidY),
            new(rect.Left, rect.Bottom), new(rect.MidX, rect.Bottom), new(rect.Right, rect.Bottom)
        };

        foreach (var p in pts)
        {
            var h = new SKRect(p.X - 4, p.Y - 4, p.X + 4, p.Y + 4);
            canvas.DrawRect(h, handleFill);
            canvas.DrawRect(h, handleStroke);
        }

        // Rotation handle above top-center
        var rotPt = new SKPoint(rect.MidX, rect.Top - 18);
        canvas.DrawLine(new SKPoint(rect.MidX, rect.Top), rotPt, handleStroke);
        canvas.DrawCircle(rotPt, 4.5f, handleFill);
        canvas.DrawCircle(rotPt, 4.5f, handleStroke);
    }

    private static IEnumerable<SKRect> GetTextMarkupScreenRects(
        AnnotationModel m,
        SKRect fallbackRect,
        double pageWidthPt,
        double pageHeightPt,
        double zoomPercent,
        int rotationDegrees)
    {
        if (m.QuadRectsPdf.Count == 0)
        {
            yield return fallbackRect;
            yield break;
        }

        foreach (var q in m.QuadRectsPdf)
        {
            var (qx, qy, qw, qh) = PdfCoordinateTransform.PdfRectToScreen(q, pageWidthPt, pageHeightPt, zoomPercent, rotationDegrees);
            yield return new SKRect((float)qx, (float)qy, (float)(qx + qw), (float)(qy + qh));
        }
    }

    private static SKPoint ToScreen(PdfPoint pt, double pw, double ph, double zoom, int rot)
    {
        var (x, y) = PdfCoordinateTransform.PdfToScreen(pt, pw, ph, zoom, rot);
        return new SKPoint((float)x, (float)y);
    }

    private static SKColor ParseColor(string hex, double opacity)
    {
        if (string.IsNullOrWhiteSpace(hex)) return SKColors.Transparent;
        var h = hex.TrimStart('#');
        byte a = (byte)Math.Clamp(Math.Round(opacity * 255), 0, 255);
        if (h.Length == 8)
        {
            var hexAlpha = Convert.ToByte(h[0..2], 16);
            if (hexAlpha == 0) return SKColors.Transparent;
            a = (byte)Math.Clamp(Math.Round((hexAlpha / 255.0) * opacity * 255), 0, 255);
            h = h[2..];
        }
        if (h.Length != 6) return new SKColor(229, 57, 53, a);
        return new SKColor(Convert.ToByte(h[0..2], 16), Convert.ToByte(h[2..4], 16), Convert.ToByte(h[4..6], 16), a);
    }
}
