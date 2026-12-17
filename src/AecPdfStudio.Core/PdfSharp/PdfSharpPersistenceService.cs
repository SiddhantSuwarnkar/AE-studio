using System.Globalization;
using System.Text;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Core.Services;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Advanced;
using PdfSharp.Pdf.IO;

namespace AecPdfStudio.Core.PdfSharp;

/// <summary>
/// Reads and writes genuine ISO 32000 annotations (/Annots + /AP) and OCG layers (/OCProperties)
/// using PDFsharp 6.2.4 (MIT), preserving existing page content and document structure.
/// </summary>
public sealed class PdfSharpPersistenceService : IPdfPersistenceService
{
    static PdfSharpPersistenceService()
    {
        GlobalFontSettings.UseWindowsFontsUnderWindows = true;
    }
    public Task<PdfLoadedReviewData> LoadReviewDataAsync(string filePath, string? password = null, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var doc = password is null
                ? PdfReader.Open(filePath, PdfDocumentOpenMode.Import)
                : PdfReader.Open(filePath, password, PdfDocumentOpenMode.Import);

            var layers = ReadLayers(doc, out var ocgRefToLayer);
            var annotations = ReadAnnotations(doc, ocgRefToLayer);
            return new PdfLoadedReviewData(annotations, layers);
        }, ct);
    }

    public Task SaveReviewDataAsync(
        string sourcePath,
        string targetPath,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            var tempPath = Path.Combine(
                Path.GetDirectoryName(targetPath) ?? Path.GetTempPath(),
                $".tmp_{Guid.NewGuid():N}_{Path.GetFileName(targetPath)}");

            try
            {
                using (var doc = PdfReader.Open(sourcePath, PdfDocumentOpenMode.Modify))
                {
                    var layerDicts = WriteLayers(doc, layers);
                    WriteAnnotations(doc, annotations, layerDicts);
                    doc.Save(tempPath);
                }

                File.Move(tempPath, targetPath, overwrite: true);
            }
            catch
            {
                if (File.Exists(tempPath)) File.Delete(tempPath);
                throw;
            }
        }, ct);
    }

    public async Task ExportMarkupsCsvAsync(string targetCsvPath, IReadOnlyList<AnnotationModel> annotations, CancellationToken ct = default)
    {
        var customKeys = annotations
            .SelectMany(a => a.CustomColumns.Keys)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var sb = new StringBuilder();
        var headers = new List<string>
        {
            "Id", "Subject", "Type", "Page", "Comments", "Author", "Date", "Status", "Color", "Layer", "Space"
        };
        headers.AddRange(customKeys);
        sb.AppendLine(string.Join(",", headers.Select(CsvEscape)));

        foreach (var a in annotations)
        {
            var row = new List<string>
            {
                a.Id,
                a.Subject,
                a.Subtype.ToString(),
                (a.PageIndex + 1).ToString(CultureInfo.InvariantCulture),
                a.Contents,
                a.Author,
                a.ModifiedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                a.Status,
                a.Style.StrokeColorHex,
                a.LayerName,
                a.Space
            };
            foreach (var key in customKeys)
            {
                row.Add(a.CustomColumns.TryGetValue(key, out var val) ? val : string.Empty);
            }
            sb.AppendLine(string.Join(",", row.Select(CsvEscape)));
        }

        await File.WriteAllTextAsync(targetCsvPath, sb.ToString(), Encoding.UTF8, ct);
    }

    public Task ExportMarkupSummaryPdfAsync(string targetPdfPath, string documentName, IReadOnlyList<AnnotationModel> annotations, CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var doc = new PdfDocument();
            doc.Info.Title = $"Markup Summary - {documentName}";
            doc.Info.Creator = "AEC PDF Studio";

            var titleFont = new XFont("Arial", 14, XFontStyleEx.Bold);
            var headerFont = new XFont("Arial", 9, XFontStyleEx.Bold);
            var bodyFont = new XFont("Arial", 8.5, XFontStyleEx.Regular);

            PdfPage? page = null;
            XGraphics? gfx = null;
            double y = 0;

            void StartNewPage()
            {
                gfx?.Dispose();
                page = doc.AddPage();
                page.Orientation = global::PdfSharp.PageOrientation.Landscape;
                gfx = XGraphics.FromPdfPage(page);
                y = 36;

                gfx.DrawString($"Markup Summary: {documentName}", titleFont, XBrushes.Black, 36, y);
                y += 18;
                gfx.DrawString($"Generated: {DateTimeOffset.Now:yyyy-MM-dd HH:mm}  |  Total Markups: {annotations.Count}", bodyFont, XBrushes.DimGray, 36, y);
                y += 20;

                gfx.DrawRectangle(XBrushes.LightGray, 36, y, page.Width.Point - 72, 18);
                gfx.DrawString("Page", headerFont, XBrushes.Black, 42, y + 12);
                gfx.DrawString("Subject", headerFont, XBrushes.Black, 82, y + 12);
                gfx.DrawString("Type", headerFont, XBrushes.Black, 200, y + 12);
                gfx.DrawString("Author", headerFont, XBrushes.Black, 280, y + 12);
                gfx.DrawString("Status", headerFont, XBrushes.Black, 370, y + 12);
                gfx.DrawString("Layer", headerFont, XBrushes.Black, 445, y + 12);
                gfx.DrawString("Comments", headerFont, XBrushes.Black, 535, y + 12);
                y += 22;
            }

            StartNewPage();

            foreach (var a in annotations)
            {
                ct.ThrowIfCancellationRequested();
                if (y > page!.Height.Point - 40)
                {
                    StartNewPage();
                }

                gfx!.DrawString((a.PageIndex + 1).ToString(CultureInfo.InvariantCulture), bodyFont, XBrushes.Black, 42, y + 10);
                gfx.DrawString(Truncate(a.Subject, 20), bodyFont, XBrushes.Black, 82, y + 10);
                gfx.DrawString(a.Subtype.ToString(), bodyFont, XBrushes.Black, 200, y + 10);
                gfx.DrawString(Truncate(a.Author, 16), bodyFont, XBrushes.Black, 280, y + 10);
                gfx.DrawString(Truncate(a.Status, 12), bodyFont, XBrushes.Black, 370, y + 10);
                gfx.DrawString(Truncate(a.LayerName, 14), bodyFont, XBrushes.Black, 445, y + 10);
                gfx.DrawString(Truncate(a.Contents.Replace('\n', ' '), 48), bodyFont, XBrushes.Black, 535, y + 10);
                y += 16;
            }

            gfx?.Dispose();
            doc.Save(targetPdfPath);
        }, ct);
    }

    private static List<PdfLayerModel> ReadLayers(PdfDocument doc, out Dictionary<PdfReference, PdfLayerModel> refMap)
    {
        refMap = [];
        var layers = new List<PdfLayerModel>();
        var catalog = doc.Internals.Catalog;
        if (!catalog.Elements.ContainsKey("/OCProperties")) return layers;

        var ocProps = catalog.Elements.GetDictionary("/OCProperties");
        if (ocProps is null) return layers;

        var ocgs = ocProps.Elements.GetArray("/OCGs");
        if (ocgs is null) return layers;

        var dDict = ocProps.Elements.GetDictionary("/D");
        var offRefs = GetRefSet(dDict?.Elements.GetArray("/OFF"));
        var lockedRefs = GetRefSet(dDict?.Elements.GetArray("/Locked"));

        foreach (var item in ocgs.Elements)
        {
            if (item is not PdfReference pdfRef || pdfRef.Value is not PdfDictionary ocgDict) continue;

            var name = ocgDict.Elements.GetString("/Name");
            if (string.IsNullOrWhiteSpace(name)) name = "Layer";

            var allowPrint = true;
            var allowExport = true;
            var usage = ocgDict.Elements.GetDictionary("/Usage");
            if (usage is not null)
            {
                var printDict = usage.Elements.GetDictionary("/Print");
                if (printDict?.Elements.GetName("/PrintState") == "/OFF") allowPrint = false;

                var exportDict = usage.Elements.GetDictionary("/Export");
                if (exportDict?.Elements.GetName("/ExportState") == "/OFF") allowExport = false;
            }

            var layer = new PdfLayerModel
            {
                Name = name,
                IsVisible = !offRefs.Contains(pdfRef),
                IsLocked = lockedRefs.Contains(pdfRef),
                AllowPrint = allowPrint,
                AllowExport = allowExport
            };

            layers.Add(layer);
            refMap[pdfRef] = layer;
        }

        return layers;
    }

    private static Dictionary<string, PdfDictionary> WriteLayers(PdfDocument doc, IReadOnlyList<PdfLayerModel> layers)
    {
        var map = new Dictionary<string, PdfDictionary>(StringComparer.Ordinal);
        var catalog = doc.Internals.Catalog;

        if (layers.Count == 0)
        {
            catalog.Elements.Remove("/OCProperties");
            return map;
        }

        var ocgsArray = new PdfArray(doc);
        var onArray = new PdfArray(doc);
        var offArray = new PdfArray(doc);
        var lockedArray = new PdfArray(doc);
        var orderArray = new PdfArray(doc);

        foreach (var layer in layers)
        {
            var ocgDict = new PdfDictionary(doc);
            ocgDict.Elements["/Type"] = new PdfName("/OCG");
            ocgDict.Elements["/Name"] = new PdfString(layer.Name);

            var usage = new PdfDictionary(doc);
            var printDict = new PdfDictionary(doc);
            printDict.Elements["/PrintState"] = new PdfName(layer.AllowPrint ? "/ON" : "/OFF");
            usage.Elements["/Print"] = printDict;

            var exportDict = new PdfDictionary(doc);
            exportDict.Elements["/ExportState"] = new PdfName(layer.AllowExport ? "/ON" : "/OFF");
            usage.Elements["/Export"] = exportDict;

            ocgDict.Elements["/Usage"] = usage;
            doc.Internals.AddObject(ocgDict);

            var ocgRef = ocgDict.Reference!;
            ocgsArray.Elements.Add(ocgRef);
            orderArray.Elements.Add(ocgRef);
            if (layer.IsVisible) onArray.Elements.Add(ocgRef);
            else offArray.Elements.Add(ocgRef);
            if (layer.IsLocked) lockedArray.Elements.Add(ocgRef);

            map[layer.Id] = ocgDict;
        }

        var dDict = new PdfDictionary(doc);
        dDict.Elements["/BaseState"] = new PdfName("/ON");
        dDict.Elements["/ON"] = onArray;
        dDict.Elements["/OFF"] = offArray;
        dDict.Elements["/Locked"] = lockedArray;
        dDict.Elements["/Order"] = orderArray;

        var ocProps = new PdfDictionary(doc);
        ocProps.Elements["/OCGs"] = ocgsArray;
        ocProps.Elements["/D"] = dDict;
        catalog.Elements["/OCProperties"] = ocProps;

        return map;
    }

    private static List<AnnotationModel> ReadAnnotations(PdfDocument doc, Dictionary<PdfReference, PdfLayerModel> refMap)
    {
        var result = new List<AnnotationModel>();
        for (var p = 0; p < doc.PageCount; p++)
        {
            var page = doc.Pages[p];
            var annots = page.Elements.GetArray("/Annots");
            if (annots is null) continue;

            foreach (var item in annots.Elements)
            {
                var dict = (item as PdfReference)?.Value as PdfDictionary ?? item as PdfDictionary;
                if (dict is null) continue;

                var pdfSubtype = dict.Elements.GetName("/Subtype");
                if (pdfSubtype is "/Link" or "/Widget" or "/Popup") continue;

                var model = ParseAnnotationDict(dict, p, refMap);
                if (model is not null) result.Add(model);
            }
        }
        return result;
    }

    private static AnnotationModel? ParseAnnotationDict(
        PdfDictionary dict,
        int pageIndex,
        Dictionary<PdfReference, PdfLayerModel> refMap)
    {
        var pdfSubtype = dict.Elements.GetName("/Subtype");
        var intent = dict.Elements.GetName("/IT");
        var appExt = dict.Elements.GetDictionary("/AppExt");
        var subtypeEx = appExt?.Elements.GetString("/SubtypeEx");

        var subtype = MapFromPdfSubtype(pdfSubtype, intent, dict, subtypeEx);
        if (subtype is null) return null;

        var rectArr = dict.Elements.GetArray("/Rect");
        var bounds = rectArr is { Elements.Count: >= 4 }
            ? NormalizeRect(
                GetNum(rectArr, 0), GetNum(rectArr, 1),
                GetNum(rectArr, 2), GetNum(rectArr, 3))
            : new PdfRect(72, 72, 100, 40);

        var style = new AnnotationStyle
        {
            StrokeColorHex = ParseColorHex(dict.Elements.GetArray("/C"), "#E53935"),
            FillColorHex = ParseColorHex(dict.Elements.GetArray("/IC"), "#00000000"),
            Opacity = dict.Elements.ContainsKey("/CA") ? Math.Clamp(dict.Elements.GetReal("/CA"), 0.05, 1.0) : 1.0
        };

        var bs = dict.Elements.GetDictionary("/BS");
        if (bs is not null)
        {
            if (bs.Elements.ContainsKey("/W")) style.LineWidth = Math.Max(0.5, bs.Elements.GetReal("/W"));
            var sName = bs.Elements.GetName("/S");
            if (sName == "/D") style.LineStyle = LineStyleKind.Dashed;
        }

        var le = dict.Elements.GetArray("/LE");
        if (le is { Elements.Count: >= 2 })
        {
            style.StartEnding = ParseLineEnding(le.Elements[0].ToString());
            style.EndEnding = ParseLineEnding(le.Elements[1].ToString());
        }

        if (appExt is not null)
        {
            if (appExt.Elements.ContainsKey("/FontFamily")) style.FontFamily = appExt.Elements.GetString("/FontFamily");
            if (appExt.Elements.ContainsKey("/FontSize")) style.FontSize = appExt.Elements.GetReal("/FontSize");
            if (appExt.Elements.ContainsKey("/TextColor")) style.TextColorHex = appExt.Elements.GetString("/TextColor");
            if (appExt.Elements.ContainsKey("/Bold")) style.IsBold = appExt.Elements.GetBoolean("/Bold");
            if (appExt.Elements.ContainsKey("/Italic")) style.IsItalic = appExt.Elements.GetBoolean("/Italic");
            if (appExt.Elements.ContainsKey("/Underline")) style.IsUnderline = appExt.Elements.GetBoolean("/Underline");
            if (appExt.Elements.ContainsKey("/LineStyle"))
                Enum.TryParse<LineStyleKind>(appExt.Elements.GetString("/LineStyle"), out var ls);
        }

        var nm = dict.Elements.GetString("/NM");
        var model = new AnnotationModel
        {
            Id = string.IsNullOrWhiteSpace(nm) ? Guid.NewGuid().ToString("N") : nm,
            PageIndex = pageIndex,
            Subtype = subtype.Value,
            BoundsPdf = bounds,
            Style = style,
            Contents = dict.Elements.GetString("/Contents") ?? string.Empty,
            Author = dict.Elements.GetString("/T") ?? Environment.UserName,
            Subject = dict.Elements.GetString("/Subj") ?? subtype.Value.ToString(),
            IsLocked = (dict.Elements.GetInteger("/F") & 128) != 0
        };

        var verts = dict.Elements.GetArray("/Vertices");
        if (verts is not null)
        {
            for (var i = 0; i + 1 < verts.Elements.Count; i += 2)
                model.VerticesPdf.Add(new PdfPoint(GetNum(verts, i), GetNum(verts, i + 1)));
        }

        var lineArr = dict.Elements.GetArray("/L");
        if (lineArr is { Elements.Count: >= 4 })
        {
            model.VerticesPdf.Add(new PdfPoint(GetNum(lineArr, 0), GetNum(lineArr, 1)));
            model.VerticesPdf.Add(new PdfPoint(GetNum(lineArr, 2), GetNum(lineArr, 3)));
        }

        var clArr = dict.Elements.GetArray("/CL");
        if (clArr is not null)
        {
            for (var i = 0; i + 1 < clArr.Elements.Count; i += 2)
                model.CalloutPointsPdf.Add(new PdfPoint(GetNum(clArr, i), GetNum(clArr, i + 1)));
        }

        var inkList = dict.Elements.GetArray("/InkList");
        if (inkList is not null)
        {
            foreach (var strokeItem in inkList.Elements)
            {
                var strokeArr = (strokeItem as PdfReference)?.Value as PdfArray ?? strokeItem as PdfArray;
                if (strokeArr is null) continue;
                var pts = new List<PdfPoint>();
                for (var i = 0; i + 1 < strokeArr.Elements.Count; i += 2)
                    pts.Add(new PdfPoint(GetNum(strokeArr, i), GetNum(strokeArr, i + 1)));
                if (pts.Count > 0) model.InkStrokesPdf.Add(pts);
            }
        }

        if (dict.Elements["/OC"] is PdfReference ocRef && refMap.TryGetValue(ocRef, out var layer))
        {
            model.LayerId = layer.Id;
            model.LayerName = layer.Name;
            model.IsVisible = layer.IsVisible;
        }

        if (appExt is not null)
        {
            if (appExt.Elements.ContainsKey("/Status")) model.Status = appExt.Elements.GetString("/Status");
            if (appExt.Elements.ContainsKey("/Space")) model.Space = appExt.Elements.GetString("/Space");
            if (appExt.Elements.ContainsKey("/GroupId")) model.GroupId = appExt.Elements.GetString("/GroupId");
            if (appExt.Elements.ContainsKey("/Rotation")) model.RotationDegrees = appExt.Elements.GetReal("/Rotation");
            var cols = appExt.Elements.GetDictionary("/CustomColumns");
            if (cols is not null)
            {
                foreach (var key in cols.Elements.Keys)
                    model.CustomColumns[key.TrimStart('/')] = cols.Elements.GetString(key);
            }
        }

        return model;
    }

    private static void WriteAnnotations(
        PdfDocument doc,
        IReadOnlyList<AnnotationModel> annotations,
        Dictionary<string, PdfDictionary> layerDicts)
    {
        var byPage = annotations.GroupBy(a => a.PageIndex).ToDictionary(g => g.Key, g => g.ToList());

        for (var p = 0; p < doc.PageCount; p++)
        {
            var page = doc.Pages[p];
            var preserved = new List<PdfItem>();
            var existing = page.Elements.GetArray("/Annots");
            if (existing is not null)
            {
                foreach (var item in existing.Elements)
                {
                    var d = (item as PdfReference)?.Value as PdfDictionary ?? item as PdfDictionary;
                    var sub = d?.Elements.GetName("/Subtype");
                    if (sub is "/Link" or "/Widget")
                        preserved.Add(item);
                }
            }

            var newAnnots = new PdfArray(doc);
            foreach (var item in preserved) newAnnots.Elements.Add(item);

            if (byPage.TryGetValue(p, out var pageModels))
            {
                foreach (var m in pageModels)
                {
                    var annotDict = BuildAnnotationDict(doc, m, layerDicts);
                    doc.Internals.AddObject(annotDict);
                    newAnnots.Elements.Add(annotDict.Reference!);
                }
            }

            if (newAnnots.Elements.Count > 0)
                page.Elements["/Annots"] = newAnnots;
            else
                page.Elements.Remove("/Annots");
        }
    }

    private static PdfDictionary BuildAnnotationDict(
        PdfDocument doc,
        AnnotationModel m,
        Dictionary<string, PdfDictionary> layerDicts)
    {
        var dict = new PdfDictionary(doc);
        dict.Elements["/Type"] = new PdfName("/Annot");
        dict.Elements["/Subtype"] = new PdfName(MapToPdfSubtype(m.Subtype));

        var rect = m.BoundsPdf.Normalized();
        dict.Elements["/Rect"] = MakeRealArray(doc, rect.Left, rect.Bottom, rect.Right, rect.Top);
        dict.Elements["/NM"] = new PdfString(m.Id);
        dict.Elements["/T"] = new PdfString(m.Author);
        dict.Elements["/Subj"] = new PdfString(string.IsNullOrEmpty(m.Subject) ? m.Subtype.ToString() : m.Subject);
        dict.Elements["/Contents"] = new PdfString(m.Contents);
        dict.Elements["/CreationDate"] = new PdfString($"D:{m.CreatedUtc:yyyyMMddHHmmss}Z");
        dict.Elements["/M"] = new PdfString($"D:{m.ModifiedUtc:yyyyMMddHHmmss}Z");

        var flags = 4; // Print
        if (m.IsLocked) flags |= 128; // Locked
        if (!m.IsVisible) flags |= 2; // Hidden
        dict.Elements["/F"] = new PdfInteger(flags);

        dict.Elements["/C"] = MakeColorArray(doc, m.Style.StrokeColorHex);
        if (HasVisibleColor(m.Style.FillColorHex))
            dict.Elements["/IC"] = MakeColorArray(doc, m.Style.FillColorHex);

        dict.Elements["/CA"] = new PdfReal(Math.Clamp(m.Style.Opacity, 0.05, 1.0));

        var bs = new PdfDictionary(doc);
        bs.Elements["/W"] = new PdfReal(m.Style.LineWidth);
        bs.Elements["/S"] = new PdfName(m.Style.LineStyle == LineStyleKind.Solid ? "/S" : "/D");
        if (m.Style.LineStyle == LineStyleKind.Dashed)
            bs.Elements["/D"] = MakeRealArray(doc, 6, 3);
        else if (m.Style.LineStyle == LineStyleKind.Dotted)
            bs.Elements["/D"] = MakeRealArray(doc, 2, 2);
        dict.Elements["/BS"] = bs;

        if (m.Subtype is AnnotationSubtype.Cloud or AnnotationSubtype.CloudPlus)
        {
            var be = new PdfDictionary(doc);
            be.Elements["/S"] = new PdfName("/C");
            be.Elements["/I"] = new PdfReal(1.5);
            dict.Elements["/BE"] = be;
        }

        if (m.Subtype is AnnotationSubtype.Typewriter)
            dict.Elements["/IT"] = new PdfName("/FreeTextTypeWriter");
        else if (m.Subtype is AnnotationSubtype.Callout or AnnotationSubtype.CloudPlus)
            dict.Elements["/IT"] = new PdfName("/FreeTextCallout");

        if (m.Subtype is AnnotationSubtype.Line or AnnotationSubtype.Arrow)
        {
            if (m.VerticesPdf.Count >= 2)
                dict.Elements["/L"] = MakeRealArray(doc, m.VerticesPdf[0].X, m.VerticesPdf[0].Y, m.VerticesPdf[1].X, m.VerticesPdf[1].Y);

            var le = new PdfArray(doc);
            le.Elements.Add(new PdfName($"/{m.Style.StartEnding}"));
            le.Elements.Add(new PdfName($"/{(m.Subtype == AnnotationSubtype.Arrow && m.Style.EndEnding == LineEndingKind.None ? LineEndingKind.ClosedArrow : m.Style.EndEnding)}"));
            dict.Elements["/LE"] = le;
        }

        if (m.Subtype is AnnotationSubtype.Polygon or AnnotationSubtype.Polyline or AnnotationSubtype.Cloud or AnnotationSubtype.CloudPlus or AnnotationSubtype.Arc && m.VerticesPdf.Count > 0)
        {
            var vArr = new PdfArray(doc);
            foreach (var pt in m.VerticesPdf)
            {
                vArr.Elements.Add(new PdfReal(pt.X));
                vArr.Elements.Add(new PdfReal(pt.Y));
            }
            dict.Elements["/Vertices"] = vArr;
        }

        if (m.Subtype is AnnotationSubtype.Callout or AnnotationSubtype.CloudPlus && m.CalloutPointsPdf.Count > 0)
        {
            var clArr = new PdfArray(doc);
            foreach (var pt in m.CalloutPointsPdf)
            {
                clArr.Elements.Add(new PdfReal(pt.X));
                clArr.Elements.Add(new PdfReal(pt.Y));
            }
            dict.Elements["/CL"] = clArr;
        }

        if (m.Subtype == AnnotationSubtype.Pen && m.InkStrokesPdf.Count > 0)
        {
            var inkArr = new PdfArray(doc);
            foreach (var stroke in m.InkStrokesPdf)
            {
                var sArr = new PdfArray(doc);
                foreach (var pt in stroke)
                {
                    sArr.Elements.Add(new PdfReal(pt.X));
                    sArr.Elements.Add(new PdfReal(pt.Y));
                }
                inkArr.Elements.Add(sArr);
            }
            dict.Elements["/InkList"] = inkArr;
        }

        if (AnnotationModel.IsTextMarkup(m.Subtype))
        {
            dict.Elements["/QuadPoints"] = MakeRealArray(
                doc,
                rect.Left, rect.Top,
                rect.Right, rect.Top,
                rect.Left, rect.Bottom,
                rect.Right, rect.Bottom);
        }

        if (m.LayerId is not null && layerDicts.TryGetValue(m.LayerId, out var ocgDict) && ocgDict.Reference is not null)
        {
            dict.Elements["/OC"] = ocgDict.Reference;
        }

        // Custom extension dictionary preserving AEC review fields without breaking PDF viewers
        var appExt = new PdfDictionary(doc);
        appExt.Elements["/SubtypeEx"] = new PdfString(m.Subtype.ToString());
        appExt.Elements["/Status"] = new PdfString(m.Status);
        appExt.Elements["/Space"] = new PdfString(m.Space);
        if (!string.IsNullOrEmpty(m.GroupId)) appExt.Elements["/GroupId"] = new PdfString(m.GroupId);
        appExt.Elements["/Rotation"] = new PdfReal(m.RotationDegrees);
        appExt.Elements["/FontFamily"] = new PdfString(m.Style.FontFamily);
        appExt.Elements["/FontSize"] = new PdfReal(m.Style.FontSize);
        appExt.Elements["/TextColor"] = new PdfString(m.Style.TextColorHex);
        appExt.Elements["/Bold"] = new PdfBoolean(m.Style.IsBold);
        appExt.Elements["/Italic"] = new PdfBoolean(m.Style.IsItalic);
        appExt.Elements["/Underline"] = new PdfBoolean(m.Style.IsUnderline);
        appExt.Elements["/LineStyle"] = new PdfString(m.Style.LineStyle.ToString());

        if (m.CustomColumns.Count > 0)
        {
            var cols = new PdfDictionary(doc);
            foreach (var (k, v) in m.CustomColumns)
                cols.Elements[$"/{k}"] = new PdfString(v);
            appExt.Elements["/CustomColumns"] = cols;
        }
        dict.Elements["/AppExt"] = appExt;

        // Generate standard /AP Normal appearance stream for cross-viewer compatibility
        var apForm = BuildAppearanceStream(doc, m, rect);
        doc.Internals.AddObject(apForm);
        var apDict = new PdfDictionary(doc);
        apDict.Elements["/N"] = apForm.Reference!;
        dict.Elements["/AP"] = apDict;

        return dict;
    }

    private static PdfDictionary BuildAppearanceStream(PdfDocument doc, AnnotationModel m, PdfRect rect)
    {
        var form = new PdfDictionary(doc);
        form.Elements["/Type"] = new PdfName("/XObject");
        form.Elements["/Subtype"] = new PdfName("/Form");
        form.Elements["/FormType"] = new PdfInteger(1);
        form.Elements["/BBox"] = MakeRealArray(doc, rect.Left, rect.Bottom, rect.Right, rect.Top);

        var resources = new PdfDictionary(doc);
        var extGState = new PdfDictionary(doc);
        var gs0 = new PdfDictionary(doc);
        var alpha = Math.Clamp(m.Style.Opacity, 0.05, 1.0);
        if (m.Subtype == AnnotationSubtype.Highlight) alpha = Math.Min(alpha, 0.45);
        gs0.Elements["/CA"] = new PdfReal(alpha);
        gs0.Elements["/ca"] = new PdfReal(alpha);
        if (m.Subtype == AnnotationSubtype.Highlight)
            gs0.Elements["/BM"] = new PdfName("/Multiply");
        extGState.Elements["/GS0"] = gs0;
        resources.Elements["/ExtGState"] = extGState;

        var fontDict = new PdfDictionary(doc);
        var f1 = new PdfDictionary(doc);
        f1.Elements["/Type"] = new PdfName("/Font");
        f1.Elements["/Subtype"] = new PdfName("/Type1");
        f1.Elements["/BaseFont"] = new PdfName("/Helvetica");
        fontDict.Elements["/F1"] = f1;
        resources.Elements["/Font"] = fontDict;
        form.Elements["/Resources"] = resources;

        var (sr, sg, sb) = HexToRgb01(m.Style.StrokeColorHex);
        var hasFill = HasVisibleColor(m.Style.FillColorHex);
        var (fr, fg, fb) = HexToRgb01(m.Style.FillColorHex);

        var ops = new StringBuilder();
        ops.AppendLine("q");
        ops.AppendLine("/GS0 gs");
        ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{sr:F3} {sg:F3} {sb:F3} RG {fr:F3} {fg:F3} {fb:F3} rg {m.Style.LineWidth:F2} w"));

        if (m.Style.LineStyle == LineStyleKind.Dashed) ops.AppendLine("[6 3] 0 d");
        else if (m.Style.LineStyle == LineStyleKind.Dotted) ops.AppendLine("[2 2] 0 d");

        switch (m.Subtype)
        {
            case AnnotationSubtype.Rectangle:
            case AnnotationSubtype.Stamp:
            case AnnotationSubtype.Image:
                ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"{rect.Left:F2} {rect.Bottom:F2} {rect.Width:F2} {rect.Height:F2} re {(hasFill ? "B" : "S")}"));
                if (!string.IsNullOrWhiteSpace(m.Contents) && m.Subtype == AnnotationSubtype.Stamp)
                {
                    ops.AppendLine($"BT /F1 {Math.Max(10, m.Style.FontSize):F1} Tf {sr:F3} {sg:F3} {sb:F3} rg {rect.Left + 6:F2} {rect.Bottom + rect.Height * 0.4:F2} Td ({EscapePdfText(m.Contents)}) Tj ET");
                }
                break;

            case AnnotationSubtype.Ellipse:
                AppendEllipseOps(ops, rect, hasFill);
                break;

            case AnnotationSubtype.Highlight:
                ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"{sr:F3} {sg:F3} {sb:F3} rg {rect.Left:F2} {rect.Bottom:F2} {rect.Width:F2} {rect.Height:F2} re f"));
                break;

            case AnnotationSubtype.Underline:
                ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"{rect.Left:F2} {rect.Bottom + 1:F2} m {rect.Right:F2} {rect.Bottom + 1:F2} l S"));
                break;

            case AnnotationSubtype.Strikeout:
                ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"{rect.Left:F2} {rect.Bottom + rect.Height * 0.5:F2} m {rect.Right:F2} {rect.Bottom + rect.Height * 0.5:F2} l S"));
                break;

            case AnnotationSubtype.Squiggly:
                ops.Append(string.Create(CultureInfo.InvariantCulture, $"{rect.Left:F2} {rect.Bottom + 2:F2} m "));
                for (var x = rect.Left + 4; x <= rect.Right; x += 4)
                {
                    var yOff = ((int)((x - rect.Left) / 4) % 2 == 0) ? rect.Bottom + 2 : rect.Bottom + 5;
                    ops.Append(string.Create(CultureInfo.InvariantCulture, $"{x:F2} {yOff:F2} l "));
                }
                ops.AppendLine("S");
                break;

            case AnnotationSubtype.Line:
            case AnnotationSubtype.Arrow:
                if (m.VerticesPdf.Count >= 2)
                {
                    var p0 = m.VerticesPdf[0];
                    var p1 = m.VerticesPdf[1];
                    ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{p0.X:F2} {p0.Y:F2} m {p1.X:F2} {p1.Y:F2} l S"));
                }
                break;

            case AnnotationSubtype.Polygon:
            case AnnotationSubtype.Cloud:
            case AnnotationSubtype.CloudPlus:
            case AnnotationSubtype.Polyline:
            case AnnotationSubtype.Arc:
                if (m.VerticesPdf.Count >= 2)
                {
                    ops.Append(string.Create(CultureInfo.InvariantCulture, $"{m.VerticesPdf[0].X:F2} {m.VerticesPdf[0].Y:F2} m "));
                    for (var i = 1; i < m.VerticesPdf.Count; i++)
                        ops.Append(string.Create(CultureInfo.InvariantCulture, $"{m.VerticesPdf[i].X:F2} {m.VerticesPdf[i].Y:F2} l "));
                    if (m.Subtype is AnnotationSubtype.Polygon or AnnotationSubtype.Cloud or AnnotationSubtype.CloudPlus)
                        ops.AppendLine(hasFill ? "b" : "s");
                    else
                        ops.AppendLine("S");
                }
                break;

            case AnnotationSubtype.Pen:
                foreach (var stroke in m.InkStrokesPdf)
                {
                    if (stroke.Count < 2) continue;
                    ops.Append(string.Create(CultureInfo.InvariantCulture, $"{stroke[0].X:F2} {stroke[0].Y:F2} m "));
                    for (var i = 1; i < stroke.Count; i++)
                        ops.Append(string.Create(CultureInfo.InvariantCulture, $"{stroke[i].X:F2} {stroke[i].Y:F2} l "));
                    ops.AppendLine("S");
                }
                break;

            case AnnotationSubtype.TextBox:
            case AnnotationSubtype.Typewriter:
            case AnnotationSubtype.Callout:
            case AnnotationSubtype.Note:
                if (m.Subtype != AnnotationSubtype.Typewriter)
                {
                    ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"{rect.Left:F2} {rect.Bottom:F2} {rect.Width:F2} {rect.Height:F2} re {(hasFill ? "B" : "S")}"));
                }
                var (tr, tg, tb) = HexToRgb01(m.Style.TextColorHex);
                var text = string.IsNullOrWhiteSpace(m.Contents) ? m.Subtype.ToString() : m.Contents;
                ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"BT /F1 {m.Style.FontSize:F1} Tf {tr:F3} {tg:F3} {tb:F3} rg {rect.Left + 4:F2} {rect.Top - m.Style.FontSize - 4:F2} Td ({EscapePdfText(text)}) Tj ET"));
                break;
        }

        ops.AppendLine("Q");
        form.CreateStream(Encoding.ASCII.GetBytes(ops.ToString()));
        return form;
    }

    private static void AppendEllipseOps(StringBuilder ops, PdfRect rect, bool fill)
    {
        const double k = 0.5522847498;
        var cx = rect.Left + rect.Width / 2.0;
        var cy = rect.Bottom + rect.Height / 2.0;
        var rx = rect.Width / 2.0;
        var ry = rect.Height / 2.0;
        var ox = rx * k;
        var oy = ry * k;

        ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{cx + rx:F2} {cy:F2} m"));
        ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{cx + rx:F2} {cy + oy:F2} {cx + ox:F2} {cy + ry:F2} {cx:F2} {cy + ry:F2} c"));
        ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{cx - ox:F2} {cy + ry:F2} {cx - rx:F2} {cy + oy:F2} {cx - rx:F2} {cy:F2} c"));
        ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{cx - rx:F2} {cy - oy:F2} {cx - ox:F2} {cy - ry:F2} {cx:F2} {cy - ry:F2} c"));
        ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{cx + ox:F2} {cy - ry:F2} {cx + rx:F2} {cy - oy:F2} {cx + rx:F2} {cy:F2} c"));
        ops.AppendLine(fill ? "B" : "S");
    }

    private static AnnotationSubtype? MapFromPdfSubtype(string pdfSubtype, string intent, PdfDictionary dict, string? subtypeEx)
    {
        if (!string.IsNullOrWhiteSpace(subtypeEx) && Enum.TryParse<AnnotationSubtype>(subtypeEx, out var parsed))
            return parsed;

        return pdfSubtype switch
        {
            "/Text" => AnnotationSubtype.Note,
            "/FreeText" => intent switch
            {
                "/FreeTextTypeWriter" => AnnotationSubtype.Typewriter,
                "/FreeTextCallout" => AnnotationSubtype.Callout,
                _ => AnnotationSubtype.TextBox
            },
            "/Ink" => AnnotationSubtype.Pen,
            "/Highlight" => AnnotationSubtype.Highlight,
            "/Underline" => AnnotationSubtype.Underline,
            "/StrikeOut" => AnnotationSubtype.Strikeout,
            "/Squiggly" => AnnotationSubtype.Squiggly,
            "/Line" => dict.Elements.GetArray("/LE")?.Elements.Count >= 2 && dict.Elements.GetArray("/LE")!.Elements[1].ToString()!.Contains("Arrow")
                ? AnnotationSubtype.Arrow
                : AnnotationSubtype.Line,
            "/PolyLine" => AnnotationSubtype.Polyline,
            "/Square" => AnnotationSubtype.Rectangle,
            "/Circle" => AnnotationSubtype.Ellipse,
            "/Polygon" => dict.Elements.GetDictionary("/BE")?.Elements.GetName("/S") == "/C"
                ? AnnotationSubtype.Cloud
                : AnnotationSubtype.Polygon,
            "/Stamp" => AnnotationSubtype.Stamp,
            _ => null
        };
    }

    private static string MapToPdfSubtype(AnnotationSubtype s) => s switch
    {
        AnnotationSubtype.TextBox or AnnotationSubtype.Typewriter or AnnotationSubtype.Callout => "/FreeText",
        AnnotationSubtype.Note => "/Text",
        AnnotationSubtype.Pen => "/Ink",
        AnnotationSubtype.Highlight => "/Highlight",
        AnnotationSubtype.Underline => "/Underline",
        AnnotationSubtype.Strikeout => "/StrikeOut",
        AnnotationSubtype.Squiggly => "/Squiggly",
        AnnotationSubtype.Line or AnnotationSubtype.Arrow => "/Line",
        AnnotationSubtype.Polyline or AnnotationSubtype.Arc => "/PolyLine",
        AnnotationSubtype.Rectangle => "/Square",
        AnnotationSubtype.Ellipse => "/Circle",
        AnnotationSubtype.Polygon or AnnotationSubtype.Cloud or AnnotationSubtype.CloudPlus => "/Polygon",
        AnnotationSubtype.Stamp or AnnotationSubtype.Image => "/Stamp",
        _ => "/Square"
    };

    private static HashSet<PdfReference> GetRefSet(PdfArray? arr)
    {
        var set = new HashSet<PdfReference>();
        if (arr is null) return set;
        foreach (var el in arr.Elements)
        {
            if (el is PdfReference r) set.Add(r);
        }
        return set;
    }

    private static double GetNum(PdfArray arr, int idx)
    {
        var el = arr.Elements[idx];
        return el switch
        {
            PdfReal r => r.Value,
            PdfInteger i => i.Value,
            _ => double.TryParse(el.ToString(), CultureInfo.InvariantCulture, out var v) ? v : 0
        };
    }

    private static PdfRect NormalizeRect(double x1, double y1, double x2, double y2)
        => new(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));

    private static PdfArray MakeRealArray(PdfDocument doc, params double[] vals)
    {
        var arr = new PdfArray(doc);
        foreach (var v in vals) arr.Elements.Add(new PdfReal(v));
        return arr;
    }

    private static PdfArray MakeColorArray(PdfDocument doc, string hex)
    {
        var (r, g, b) = HexToRgb01(hex);
        return MakeRealArray(doc, r, g, b);
    }

    private static string ParseColorHex(PdfArray? arr, string fallback)
    {
        if (arr is null || arr.Elements.Count < 3) return fallback;
        var r = (byte)Math.Clamp(Math.Round(GetNum(arr, 0) * 255), 0, 255);
        var g = (byte)Math.Clamp(Math.Round(GetNum(arr, 1) * 255), 0, 255);
        var b = (byte)Math.Clamp(Math.Round(GetNum(arr, 2) * 255), 0, 255);
        return $"#{r:X2}{g:X2}{b:X2}";
    }

    private static bool HasVisibleColor(string hex)
        => !string.IsNullOrWhiteSpace(hex) && !hex.StartsWith("#00", StringComparison.OrdinalIgnoreCase);

    private static (double R, double G, double B) HexToRgb01(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return (0.9, 0.2, 0.2);
        var h = hex.TrimStart('#');
        if (h.Length == 8) h = h[2..];
        if (h.Length != 6) return (0.9, 0.2, 0.2);
        var r = Convert.ToByte(h[0..2], 16) / 255.0;
        var g = Convert.ToByte(h[2..4], 16) / 255.0;
        var b = Convert.ToByte(h[4..6], 16) / 255.0;
        return (r, g, b);
    }

    private static LineEndingKind ParseLineEnding(string? raw)
    {
        var clean = raw?.TrimStart('/') ?? "None";
        return Enum.TryParse<LineEndingKind>(clean, out var res) ? res : LineEndingKind.None;
    }

    private static string EscapePdfText(string text)
        => text.Replace("\\", "\\\\").Replace("(", "\\(").Replace(")", "\\)").Replace("\r", " ").Replace("\n", " ");

    private static string CsvEscape(string? value)
    {
        var s = value ?? string.Empty;
        return s.Contains(',') || s.Contains('"') || s.Contains('\n')
            ? $"\"{s.Replace("\"", "\"\"")}\""
            : s;
    }

    private static string Truncate(string? s, int max)
        => string.IsNullOrEmpty(s) ? string.Empty : (s.Length <= max ? s : s[..(max - 1)] + "…");
}
