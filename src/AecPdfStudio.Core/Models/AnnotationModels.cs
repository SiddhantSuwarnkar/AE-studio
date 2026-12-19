namespace AecPdfStudio.Core.Models;

public enum AnnotationSubtype
{
    TextBox,
    Typewriter,
    Note,
    Callout,
    Pen,
    Highlight,
    Underline,
    Strikeout,
    Squiggly,
    Eraser,
    Line,
    Arrow,
    Arc,
    Polyline,
    Rectangle,
    Ellipse,
    Polygon,
    Cloud,
    CloudPlus,
    Image,
    Stamp,
    Distance,
    Perimeter,
    Area,
    Count
}

public enum MeasurementUnit
{
    Feet,
    Inches,
    Meters,
    Millimeters,
    Centimeters
}

public sealed class PageMeasurementCalibration
{
    public int PageIndex { get; set; }
    public double ReferencePdfDistance { get; set; }
    public double KnownWorldDistance { get; set; }
    public MeasurementUnit Unit { get; set; } = MeasurementUnit.Feet;
    public int Precision { get; set; } = 2;
    public double PointsPerUnit => KnownWorldDistance > 0
        ? ReferencePdfDistance / KnownWorldDistance
        : 72;
}

public sealed class MeasurementValue
{
    public double Distance { get; set; }
    public double Area { get; set; }
    public int Count { get; set; }
}

public enum LineStyleKind
{
    Solid,
    Dashed,
    Dotted
}

public enum LineEndingKind
{
    None,
    ClosedArrow,
    OpenArrow,
    Diamond,
    Circle,
    Butt
}

public enum TextAlignmentKind
{
    Left,
    Center,
    Right
}

public readonly record struct PdfPoint(double X, double Y);

public readonly record struct PdfRect(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Bottom => Y;
    public double Right => X + Width;
    public double Top => Y + Height;
    public PdfPoint Center => new(X + Width / 2.0, Y + Height / 2.0);

    public PdfRect Normalized()
    {
        var nx = Width < 0 ? X + Width : X;
        var ny = Height < 0 ? Y + Height : Y;
        return new PdfRect(nx, ny, Math.Abs(Width), Math.Abs(Height));
    }

    public bool Contains(PdfPoint p, double tolerance = 0)
    {
        var n = Normalized();
        return p.X >= n.Left - tolerance && p.X <= n.Right + tolerance &&
               p.Y >= n.Bottom - tolerance && p.Y <= n.Top + tolerance;
    }

    public bool Intersects(PdfRect other)
    {
        var a = Normalized();
        var b = other.Normalized();
        return a.Left <= b.Right && a.Right >= b.Left &&
               a.Bottom <= b.Top && a.Top >= b.Bottom;
    }
}

public sealed class AnnotationStyle
{
    public string StrokeColorHex { get; set; } = "#E53935";
    public string FillColorHex { get; set; } = "#00000000";
    public double Opacity { get; set; } = 1.0;
    public double LineWidth { get; set; } = 2.0;
    public LineStyleKind LineStyle { get; set; } = LineStyleKind.Solid;
    public LineEndingKind StartEnding { get; set; } = LineEndingKind.None;
    public LineEndingKind EndEnding { get; set; } = LineEndingKind.None;
    public double CloudArcSize { get; set; } = 12.0;

    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 12.0;
    public bool IsBold { get; set; }
    public bool IsItalic { get; set; }
    public bool IsUnderline { get; set; }
    public string TextColorHex { get; set; } = "#1B1F24";
    public TextAlignmentKind TextAlignment { get; set; } = TextAlignmentKind.Left;
    public bool UseMultiplyBlend { get; set; }

    public AnnotationStyle Clone() => new()
    {
        StrokeColorHex = StrokeColorHex,
        FillColorHex = FillColorHex,
        Opacity = Opacity,
        LineWidth = LineWidth,
        LineStyle = LineStyle,
        StartEnding = StartEnding,
        EndEnding = EndEnding,
        CloudArcSize = CloudArcSize,
        FontFamily = FontFamily,
        FontSize = FontSize,
        IsBold = IsBold,
        IsItalic = IsItalic,
        IsUnderline = IsUnderline,
        TextColorHex = TextColorHex,
        TextAlignment = TextAlignment,
        UseMultiplyBlend = UseMultiplyBlend
    };
}

public sealed class AnnotationReply
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Author { get; set; } = Environment.UserName;
    public string Contents { get; set; } = string.Empty;
    public DateTimeOffset? CreatedUtc { get; init; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ModifiedUtc { get; set; } = DateTimeOffset.UtcNow;
    public string ReplyType { get; set; } = "R";
}

public sealed record AnnotationRelationshipModel(
    string RelationshipType,
    string SourceAnnotationId,
    string TargetAnnotationId,
    string? SourcePdfObjectNumber = null,
    string? TargetPdfObjectNumber = null);

public sealed class AnnotationModel
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public int PageIndex { get; set; }
    public AnnotationSubtype Subtype { get; set; }
    public PdfRect BoundsPdf { get; set; }
    public List<PdfRect> QuadRectsPdf { get; set; } = [];
    public List<PdfPoint> VerticesPdf { get; set; } = [];
    public List<List<PdfPoint>> InkStrokesPdf { get; set; } = [];
    public List<PdfPoint> CalloutPointsPdf { get; set; } = [];
    public double RotationDegrees { get; set; }
    public AnnotationStyle Style { get; set; } = new();

    public string Contents { get; set; } = string.Empty;
    public string Author { get; set; } = Environment.UserName;
    public string Subject { get; set; } = string.Empty;
    public string Status { get; set; } = "None";
    public DateTimeOffset? CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ModifiedUtc { get; set; } = DateTimeOffset.UtcNow;

    public string? LayerId { get; set; }
    public string LayerName { get; set; } = string.Empty;
    public string Space { get; set; } = string.Empty;
    public string? GroupId { get; set; }
    public bool IsLocked { get; set; }
    public bool IsVisible { get; set; } = true;
    public bool HasPopup { get; set; }
    public bool IsPopupOpen { get; set; }
    public PdfRect? PopupBoundsPdf { get; set; }
    public bool HasPdfAppearance { get; set; }
    public bool IsAppearanceDirty { get; set; }
    public int? PdfObjectNumber { get; set; }
    public byte[]? ImageBytesPng { get; set; }
    public Dictionary<string, string> CustomColumns { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string?> PositionalCustomColumnValues { get; set; } = [];
    public List<AnnotationReply> Replies { get; set; } = [];
    public MeasurementUnit MeasurementUnit { get; set; } = MeasurementUnit.Feet;
    public int MeasurementPrecision { get; set; } = 2;
    public double MeasurementValue { get; set; }

    public static bool IsTextMarkup(AnnotationSubtype subtype) => subtype is
        AnnotationSubtype.Highlight or AnnotationSubtype.Underline or
        AnnotationSubtype.Strikeout or AnnotationSubtype.Squiggly;

    public static bool IsTextBoxLike(AnnotationSubtype subtype) => subtype is
        AnnotationSubtype.TextBox or AnnotationSubtype.Typewriter or
        AnnotationSubtype.Note or AnnotationSubtype.Callout or AnnotationSubtype.CloudPlus;

    public AnnotationModel Clone(bool newId = true, int? targetPageIndex = null, double offsetX = 0, double offsetY = 0)
    {
        return new AnnotationModel
        {
            Id = newId ? Guid.NewGuid().ToString("N") : Id,
            PageIndex = targetPageIndex ?? PageIndex,
            Subtype = Subtype,
            BoundsPdf = new PdfRect(BoundsPdf.X + offsetX, BoundsPdf.Y + offsetY, BoundsPdf.Width, BoundsPdf.Height),
            QuadRectsPdf = [.. QuadRectsPdf.Select(q => new PdfRect(q.X + offsetX, q.Y + offsetY, q.Width, q.Height))],
            VerticesPdf = [.. VerticesPdf.Select(p => new PdfPoint(p.X + offsetX, p.Y + offsetY))],
            InkStrokesPdf = [.. InkStrokesPdf.Select(s => s.Select(p => new PdfPoint(p.X + offsetX, p.Y + offsetY)).ToList())],
            CalloutPointsPdf = [.. CalloutPointsPdf.Select(p => new PdfPoint(p.X + offsetX, p.Y + offsetY))],
            RotationDegrees = RotationDegrees,
            Style = Style.Clone(),
            Contents = Contents,
            Author = Author,
            Subject = Subject,
            Status = Status,
            CreatedUtc = newId ? DateTimeOffset.UtcNow : CreatedUtc,
            ModifiedUtc = DateTimeOffset.UtcNow,
            LayerId = LayerId,
            LayerName = LayerName,
            Space = Space,
            GroupId = newId ? null : GroupId,
            IsLocked = IsLocked,
            IsVisible = IsVisible,
            HasPopup = HasPopup,
            IsPopupOpen = IsPopupOpen,
            PopupBoundsPdf = PopupBoundsPdf is { } pb ? new PdfRect(pb.X + offsetX, pb.Y + offsetY, pb.Width, pb.Height) : null,
            ImageBytesPng = ImageBytesPng is null ? null : [.. ImageBytesPng],
            CustomColumns = new Dictionary<string, string>(CustomColumns, StringComparer.OrdinalIgnoreCase),
            Replies = [.. Replies.Select(r => new AnnotationReply { Id = r.Id, Author = r.Author, Contents = r.Contents, CreatedUtc = r.CreatedUtc, ModifiedUtc = r.ModifiedUtc, ReplyType = r.ReplyType })]
        };
    }
}
