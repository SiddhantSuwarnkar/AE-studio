namespace AecPdfStudio.Core.Models;

public sealed record PdfPageInfo(int PageIndex, double WidthPoints, double HeightPoints)
{
    public double WidthInches => WidthPoints / 72.0;
    public double HeightInches => HeightPoints / 72.0;
    public string DimensionsDisplay => $"{WidthInches:F2} × {HeightInches:F2} in";
}

public sealed record RenderedPageBitmap(int Width, int Height, int Stride, byte[] BgraPixels);

public enum PdfErrorKind
{
    FileNotFound,
    InvalidFormat,
    PasswordRequired,
    IncorrectPassword,
    UnsupportedSecurity,
    DamagedFile,
    Unknown
}

public sealed class PdfOpenException : Exception
{
    public PdfErrorKind ErrorKind { get; }

    public PdfOpenException(PdfErrorKind errorKind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        ErrorKind = errorKind;
    }
}
