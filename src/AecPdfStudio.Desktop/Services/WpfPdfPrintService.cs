using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;

namespace AecPdfStudio.Desktop.Services;

public sealed class WpfPdfPrintService : IPdfPrintService
{
    private readonly IPdfPersistenceService _persistence;
    private readonly IPdfEngineService _pdfEngine;

    public WpfPdfPrintService(IPdfPersistenceService persistence, IPdfEngineService pdfEngine)
    {
        _persistence = persistence;
        _pdfEngine = pdfEngine;
    }

    public async Task<bool> PrintDocumentAsync(
        string sourcePath,
        string documentName,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        CancellationToken cancellationToken = default)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return false;

        var printBytes = await _persistence.BuildLayerFilteredPdfBytesAsync(
            sourcePath,
            password: null,
            annotations,
            layers,
            forPrint: true,
            forExport: false,
            cancellationToken);

        using var session = await _pdfEngine.OpenMemoryDocumentAsync(printBytes, null, cancellationToken);
        var fixedDoc = new FixedDocument();

        for (var i = 0; i < session.PageCount; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var info = session.Pages[i];
            const double printDpi = 150.0;
            var pxW = Math.Clamp((int)Math.Round(info.WidthPoints * printDpi / 72.0), 1, 4096);
            var pxH = Math.Clamp((int)Math.Round(info.HeightPoints * printDpi / 72.0), 1, 4096);
            var rendered = await session.RenderPageAsync(i, pxW, pxH, 0, cancellationToken, renderAnnotations: true);

            var bmp = BitmapSource.Create(
                rendered.Width,
                rendered.Height,
                printDpi,
                printDpi,
                PixelFormats.Bgra32,
                null,
                rendered.BgraPixels,
                rendered.Stride);
            bmp.Freeze();

            var dipW = info.WidthPoints * (96.0 / 72.0);
            var dipH = info.HeightPoints * (96.0 / 72.0);

            var fixedPage = new FixedPage { Width = dipW, Height = dipH };
            var img = new Image { Source = bmp, Width = dipW, Height = dipH, Stretch = Stretch.Fill };
            fixedPage.Children.Add(img);
            fixedPage.Measure(new Size(dipW, dipH));
            fixedPage.Arrange(new Rect(new Size(dipW, dipH)));
            fixedPage.UpdateLayout();

            var pageContent = new PageContent();
            ((IAddChild)pageContent).AddChild(fixedPage);
            fixedDoc.Pages.Add(pageContent);
        }

        dialog.PrintDocument(fixedDoc.DocumentPaginator, $"AEC PDF Studio - {documentName}");
        return true;
    }
}
