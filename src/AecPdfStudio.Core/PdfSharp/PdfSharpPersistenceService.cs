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
            var pageLabels = ReadPageLabels(doc);
            var threeDNodes = Read3DNodes(doc);
            var jsEntries = ReadJavaScriptEntries(doc);
            var customColumnNames = ReadCustomColumnNames(doc);
            var relationships = ReadAnnotationRelationships(doc, annotations);
            var pageCalibrations = ReadPageMeasurementCalibrations(doc);
            return new PdfLoadedReviewData(annotations, layers, pageLabels, threeDNodes, jsEntries, customColumnNames, relationships, pageCalibrations);
        }, ct);
    }

    public Task SaveReviewDataAsync(
        string sourcePath,
        string targetPath,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        CancellationToken ct = default)
        => SaveReviewDataAsync(sourcePath, targetPath, annotations, layers, [], ct);

    public Task SaveReviewDataAsync(
        string sourcePath,
        string targetPath,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        IReadOnlyList<PageMeasurementCalibration> pageCalibrations,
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
                    WritePageMeasurementCalibrations(doc, pageCalibrations);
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

    public Task<byte[]> BuildLayerFilteredPdfBytesAsync(
        string sourcePath,
        string? password,
        IReadOnlyList<AnnotationModel> annotations,
        IReadOnlyList<PdfLayerModel> layers,
        bool forPrint,
        bool forExport,
        CancellationToken ct = default)
    {
        return Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            using var doc = string.IsNullOrEmpty(password)
                ? PdfReader.Open(sourcePath, PdfDocumentOpenMode.Modify)
                : PdfReader.Open(sourcePath, password, PdfDocumentOpenMode.Modify);

            var effectiveLayers = layers.Select(l => new PdfLayerModel
            {
                Id = l.Id,
                Name = l.Name,
                IsVisible = forPrint ? l.AllowPrint : (forExport ? l.AllowExport : l.IsVisible),
                IsLocked = l.IsLocked,
                AllowPrint = l.AllowPrint,
                AllowExport = l.AllowExport,
                ParentId = l.ParentId,
                PdfObjectNumber = l.PdfObjectNumber
            }).ToList();

            var disabledIds = effectiveLayers
                .Where(l => !l.IsVisible)
                .Select(l => l.Id)
                .ToHashSet(StringComparer.Ordinal);

            var filteredAnnots = annotations
                .Where(a => string.IsNullOrEmpty(a.LayerId) || !disabledIds.Contains(a.LayerId))
                .ToList();

            var layerDicts = WriteLayers(doc, effectiveLayers);
            WriteAnnotations(doc, filteredAnnots, layerDicts);

            using var ms = new MemoryStream();
            doc.Save(ms, closeStream: false);
            return ms.ToArray();
        }, ct);
    }

    internal static byte[] BuildOcgVisibilityPdfBytes(
        string sourcePath,
        string? password,
        IReadOnlyList<PdfLayerModel> layers)
    {
        using var doc = string.IsNullOrEmpty(password)
            ? PdfReader.Open(sourcePath, PdfDocumentOpenMode.Modify)
            : PdfReader.Open(sourcePath, password, PdfDocumentOpenMode.Modify);

        WriteLayers(doc, layers);

        using var ms = new MemoryStream();
        doc.Save(ms, closeStream: false);
        return ms.ToArray();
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
                (a.ModifiedUtc ?? a.CreatedUtc)?.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? string.Empty,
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
                AllowExport = allowExport,
                PdfObjectNumber = pdfRef.ObjectNumber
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
            // Preserve existing /OCProperties so /OC references in page content streams
            // and annotations are not orphaned when a caller saves without passing layers.
            return map;
        }

        var existingOcProps = catalog.Elements.GetDictionary("/OCProperties");
        var existingOcgs = existingOcProps?.Elements.GetArray("/OCGs");
        var existingByObjNum = new Dictionary<int, PdfDictionary>();
        if (existingOcgs is not null)
        {
            foreach (var item in existingOcgs.Elements)
            {
                if (item is PdfReference r && r.Value is PdfDictionary d)
                    existingByObjNum[r.ObjectNumber] = d;
            }
        }

        var ocgsArray = new PdfArray(doc);
        var onArray = new PdfArray(doc);
        var offArray = new PdfArray(doc);
        var lockedArray = new PdfArray(doc);
        var activeRefs = new HashSet<PdfReference>();
        var newRefs = new List<PdfReference>();

        foreach (var layer in layers)
        {
            PdfDictionary ocgDict;
            if (layer.PdfObjectNumber.HasValue &&
                existingByObjNum.TryGetValue(layer.PdfObjectNumber.Value, out var existingOcg))
            {
                ocgDict = existingOcg;
                ocgDict.Elements["/Name"] = new PdfString(layer.Name);
                UpdateOcgUsage(doc, ocgDict, layer);
            }
            else
            {
                ocgDict = new PdfDictionary(doc);
                ocgDict.Elements["/Type"] = new PdfName("/OCG");
                ocgDict.Elements["/Name"] = new PdfString(layer.Name);
                UpdateOcgUsage(doc, ocgDict, layer);
                doc.Internals.AddObject(ocgDict);
                layer.PdfObjectNumber = ocgDict.Reference!.ObjectNumber;
                newRefs.Add(ocgDict.Reference!);
            }

            var ocgRef = ocgDict.Reference!;
            activeRefs.Add(ocgRef);
            ocgsArray.Elements.Add(ocgRef);
            if (layer.IsVisible) onArray.Elements.Add(ocgRef);
            else offArray.Elements.Add(ocgRef);
            if (layer.IsLocked) lockedArray.Elements.Add(ocgRef);

            map[layer.Id] = ocgDict;
        }

        var ocProps = existingOcProps ?? new PdfDictionary(doc);
        ocProps.Elements["/OCGs"] = ocgsArray;

        var dDict = ocProps.Elements.GetDictionary("/D") ?? new PdfDictionary(doc);
        if (!dDict.Elements.ContainsKey("/BaseState"))
            dDict.Elements["/BaseState"] = new PdfName("/ON");
        dDict.Elements["/ON"] = onArray;
        dDict.Elements["/OFF"] = offArray;
        dDict.Elements["/Locked"] = lockedArray;

        var existingOrder = dDict.Elements.GetArray("/Order");
        if (existingOrder is not null)
        {
            PruneOrderArray(existingOrder, activeRefs);
            foreach (var nr in newRefs) existingOrder.Elements.Add(nr);
        }
        else
        {
            var orderArray = new PdfArray(doc);
            foreach (var el in ocgsArray.Elements) orderArray.Elements.Add(el);
            dDict.Elements["/Order"] = orderArray;
        }

        ocProps.Elements["/D"] = dDict;
        catalog.Elements["/OCProperties"] = ocProps;

        return map;
    }

    private static void UpdateOcgUsage(PdfDocument doc, PdfDictionary ocgDict, PdfLayerModel layer)
    {
        var usage = ocgDict.Elements.GetDictionary("/Usage") ?? new PdfDictionary(doc);
        var printDict = usage.Elements.GetDictionary("/Print") ?? new PdfDictionary(doc);
        printDict.Elements["/PrintState"] = new PdfName(layer.AllowPrint ? "/ON" : "/OFF");
        usage.Elements["/Print"] = printDict;

        var exportDict = usage.Elements.GetDictionary("/Export") ?? new PdfDictionary(doc);
        exportDict.Elements["/ExportState"] = new PdfName(layer.AllowExport ? "/ON" : "/OFF");
        usage.Elements["/Export"] = exportDict;

        ocgDict.Elements["/Usage"] = usage;
    }

    private static void PruneOrderArray(PdfArray orderArray, HashSet<PdfReference> activeRefs)
    {
        for (var i = orderArray.Elements.Count - 1; i >= 0; i--)
        {
            var el = orderArray.Elements[i];
            if (el is PdfReference r)
            {
                if (!activeRefs.Contains(r))
                    orderArray.Elements.RemoveAt(i);
            }
            else if (el is PdfArray sub)
            {
                PruneOrderArray(sub, activeRefs);
            }
        }
    }

    private static IReadOnlyList<PageMeasurementCalibration> ReadPageMeasurementCalibrations(PdfDocument doc)
    {
        var result = new List<PageMeasurementCalibration>();
        var item = doc.Internals.Catalog.Elements["/AECPageMeasurementCalibrations"];
        var array = item switch
        {
            PdfReference reference => reference.Value as PdfArray,
            PdfArray a => a,
            _ => null
        };
        if (array is null) return result;
        foreach (var entry in array.Elements)
        {
            var dict = entry switch
            {
                PdfReference reference => reference.Value as PdfDictionary,
                PdfDictionary d => d,
                _ => null
            };
            if (dict is null) continue;
            Enum.TryParse<MeasurementUnit>(dict.Elements.GetString("/Unit"), true, out var unit);
            result.Add(new PageMeasurementCalibration
            {
                PageIndex = dict.Elements.GetInteger("/PageIndex"),
                ReferencePdfDistance = dict.Elements.GetReal("/ReferencePdfDistance"),
                KnownWorldDistance = dict.Elements.GetReal("/KnownWorldDistance"),
                Unit = unit,
                Precision = dict.Elements.GetInteger("/Precision")
            });
        }
        return result;
    }

    private static void WritePageMeasurementCalibrations(PdfDocument doc, IReadOnlyList<PageMeasurementCalibration> calibrations)
    {
        var array = new PdfArray(doc);
        foreach (var calibration in calibrations)
        {
            var dict = new PdfDictionary(doc);
            dict.Elements.SetInteger("/PageIndex", calibration.PageIndex);
            dict.Elements.SetReal("/ReferencePdfDistance", calibration.ReferencePdfDistance);
            dict.Elements.SetReal("/KnownWorldDistance", calibration.KnownWorldDistance);
            dict.Elements.SetString("/Unit", calibration.Unit.ToString());
            dict.Elements.SetInteger("/Precision", calibration.Precision);
            doc.Internals.AddObject(dict);
            array.Elements.Add(dict.Reference!);
        }
        doc.Internals.Catalog.Elements["/AECPageMeasurementCalibrations"] = array;
    }

    private static IReadOnlyList<string> ReadCustomColumnNames(PdfDocument doc)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var columnSchema = doc.Internals.Catalog.Elements["/BSIAnnotColumns"];
        var schemaArray = columnSchema switch
        {
            PdfReference reference => reference.Value as PdfArray,
            PdfArray array => array,
            _ => null
        };
        if (schemaArray is not null)
        {
            foreach (var item in schemaArray.Elements)
            {
                var value = item switch
                {
                    PdfReference reference => reference.Value,
                    _ => item
                };
                if (value is PdfDictionary dict)
                {
                    foreach (var key in new[] { "/Name", "/Title", "/Label", "/ColumnName" })
                    {
                        var name = dict.Elements.GetString(key);
                        if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                            names.Add(name);
                    }
                    if (names.Count == 0)
                    {
                        foreach (var key in dict.Elements.Keys)
                        {
                            var name = key.TrimStart('/');
                            if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                                names.Add(name);
                        }
                    }
                }
                else if (value is PdfString text && !string.IsNullOrWhiteSpace(text.Value) && seen.Add(text.Value))
                {
                    names.Add(text.Value);
                }
            }
        }

        void AddDictionary(PdfDictionary? dict)
        {
            if (dict is null) return;
            foreach (var key in dict.Elements.Keys)
            {
                var name = key.TrimStart('/');
                if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                    names.Add(name);
            }
        }

        for (var pageIndex = 0; pageIndex < doc.PageCount; pageIndex++)
        {
            var annots = doc.Pages[pageIndex].Elements.GetArray("/Annots");
            if (annots is null) continue;

            foreach (var item in annots.Elements)
            {
                var dict = item is PdfReference reference
                    ? reference.Value as PdfDictionary
                    : item as PdfDictionary;
                if (dict is null) continue;

                AddDictionary(dict.Elements.GetDictionary("/BSIColumnData"));
                var appExt = dict.Elements.GetDictionary("/AppExt");
                if (appExt is not null)
                    AddDictionary(appExt.Elements.GetDictionary("/CustomColumns"));
            }
        }

        return names;
    }

    private static IReadOnlyList<AnnotationRelationshipModel> ReadAnnotationRelationships(
        PdfDocument doc,
        IReadOnlyList<AnnotationModel> annotations)
    {
        var relationships = new List<AnnotationRelationshipModel>();
        var byRef = new Dictionary<PdfReference, (PdfDictionary Dict, PdfReference Ref)>();
        var byNm = new Dictionary<string, (PdfDictionary Dict, PdfReference? Ref)>(StringComparer.Ordinal);

        for (var pageIndex = 0; pageIndex < doc.PageCount; pageIndex++)
        {
            var annots = doc.Pages[pageIndex].Elements.GetArray("/Annots");
            if (annots is null) continue;
            foreach (var item in annots.Elements)
            {
                if (item is not PdfReference reference || reference.Value is not PdfDictionary dict) continue;
                byRef[reference] = (dict, reference);
                var nm = dict.Elements.GetString("/NM");
                if (!string.IsNullOrWhiteSpace(nm))
                    byNm[nm] = (dict, reference);
            }
        }

        var idByNm = annotations
            .Where(a => !string.IsNullOrWhiteSpace(a.Id))
            .GroupBy(a => a.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.Ordinal);

        foreach (var (reference, (dict, pdfRef)) in byRef)
        {
            if (!dict.Elements.ContainsKey("/IRT")) continue;
            var rt = dict.Elements.GetName("/RT");
            var sourceNm = dict.Elements.GetString("/NM");
            var targetRef = dict.Elements["/IRT"] as PdfReference;
            string? targetNm = targetRef is not null && targetRef.Value is PdfDictionary targetDict
                ? targetDict.Elements.GetString("/NM")
                : dict.Elements.GetString("/IRT");
            if (string.IsNullOrWhiteSpace(sourceNm) || string.IsNullOrWhiteSpace(targetNm)) continue;

            if (string.Equals(rt, "/R", StringComparison.OrdinalIgnoreCase))
            {
                if (idByNm.TryGetValue(targetNm, out var replyTargetId))
                    relationships.Add(new AnnotationRelationshipModel("Reply", sourceNm, replyTargetId, pdfRef.ObjectNumber.ToString(), targetRef?.ObjectNumber.ToString()));
                continue;
            }

            if (!string.Equals(rt, "/Group", StringComparison.OrdinalIgnoreCase)) continue;
            if (!idByNm.TryGetValue(sourceNm, out var sourceId) || !idByNm.TryGetValue(targetNm, out var targetId)) continue;

            var sourceGroupNesting = dict.Elements.GetArray("/GroupNesting");
            var targetAnnotationDict = targetRef?.Value as PdfDictionary;
            var targetGroupNesting = targetAnnotationDict?.Elements.GetArray("/GroupNesting");
            var sourceContainsTarget = PdfArrayContainsName(sourceGroupNesting, targetNm) || PdfArrayContainsName(sourceGroupNesting, targetRef?.ObjectNumber.ToString());
            var targetContainsSource = PdfArrayContainsName(targetGroupNesting, sourceNm) || PdfArrayContainsName(targetGroupNesting, pdfRef.ObjectNumber.ToString());

            var sourceSubject = dict.Elements.GetString("/Subj");
            var targetSubject = targetAnnotationDict?.Elements.GetString("/Subj");
            var targetNestingContainsParentContext =
                PdfArrayContainsName(targetGroupNesting, sourceSubject) &&
                PdfArrayContainsName(targetGroupNesting, targetNm);
            var sourceNestingContainsSelf =
                PdfArrayContainsName(sourceGroupNesting, sourceNm) &&
                string.Equals(sourceSubject, targetSubject, StringComparison.OrdinalIgnoreCase);

            if ((targetContainsSource || targetNestingContainsParentContext) && targetRef is not null)
                relationships.Add(new AnnotationRelationshipModel("GroupParentChild", sourceId, targetId, pdfRef.ObjectNumber.ToString(), targetRef.ObjectNumber.ToString()));
            else if ((sourceContainsTarget || sourceNestingContainsSelf) && targetRef is not null)
                relationships.Add(new AnnotationRelationshipModel("GroupChildParent", sourceId, targetId, pdfRef.ObjectNumber.ToString(), targetRef.ObjectNumber.ToString()));
            else
                relationships.Add(new AnnotationRelationshipModel("IrtGroup", sourceId, targetId, pdfRef.ObjectNumber.ToString(), targetRef?.ObjectNumber.ToString()));
        }

        return relationships;
    }

    private static bool PdfArrayContainsName(PdfArray? array, string? value)
    {
        if (array is null || string.IsNullOrWhiteSpace(value)) return false;
        foreach (var item in array.Elements)
        {
            var text = item switch
            {
                PdfReference reference => reference.Value?.ToString(),
                PdfString s => s.Value,
                _ => item?.ToString()
            };
            if (string.Equals(text?.TrimStart('/'), value.TrimStart('/'), StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static List<AnnotationModel> ReadAnnotations(PdfDocument doc, Dictionary<PdfReference, PdfLayerModel> refMap)
    {
        var result = new List<AnnotationModel>();
        for (var p = 0; p < doc.PageCount; p++)
        {
            var page = doc.Pages[p];
            var annots = page.Elements.GetArray("/Annots");
            if (annots is null) continue;

            var popupsByRef = new Dictionary<PdfReference, PdfDictionary>();
            var popupsByParentRef = new Dictionary<PdfReference, PdfDictionary>();
            var primaryByRef = new Dictionary<PdfReference, AnnotationModel>();
            var primaryByNm = new Dictionary<string, AnnotationModel>(StringComparer.Ordinal);
            var replyDicts = new List<(PdfDictionary Dict, PdfReference? Ref)>();
            var groupChildren = new List<(AnnotationModel Child, PdfReference? IrtRef, string? IrtNm)>();

            foreach (var item in annots.Elements)
            {
                var pdfRef = item as PdfReference;
                var dict = pdfRef?.Value as PdfDictionary ?? item as PdfDictionary;
                if (dict is null) continue;
                if (dict.Elements.GetName("/Subtype") == "/Popup")
                {
                    if (pdfRef is not null) popupsByRef[pdfRef] = dict;
                    if (dict.Elements["/Parent"] is PdfReference parentRef)
                        popupsByParentRef[parentRef] = dict;
                }
            }

            foreach (var item in annots.Elements)
            {
                var pdfRef = item as PdfReference;
                var dict = pdfRef?.Value as PdfDictionary ?? item as PdfDictionary;
                if (dict is null) continue;

                var pdfSubtype = dict.Elements.GetName("/Subtype");
                if (pdfSubtype is "/Popup" or "/Link" or "/Widget") continue;

                if (dict.Elements.ContainsKey("/IRT"))
                {
                    var rtName = dict.Elements.GetName("/RT");
                    if (!string.Equals(rtName, "/Group", StringComparison.OrdinalIgnoreCase))
                    {
                        replyDicts.Add((dict, pdfRef));
                        continue;
                    }
                }

                var model = ParseAnnotationDict(dict, p, refMap, pdfRef?.ObjectNumber);
                if (model is null) continue;

                if (dict.Elements.ContainsKey("/IRT"))
                {
                    var irtRef = dict.Elements["/IRT"] as PdfReference;
                    var irtStr = irtRef is null && dict.Elements["/IRT"] is PdfString ps ? ps.Value : null;
                    groupChildren.Add((model, irtRef, irtStr));
                }

                // Link /Popup if present via /Popup or /Parent
                PdfDictionary? popupDict = null;
                if (dict.Elements["/Popup"] is PdfReference popRef && popupsByRef.TryGetValue(popRef, out var p1))
                    popupDict = p1;
                else if (pdfRef is not null && popupsByParentRef.TryGetValue(pdfRef, out var p2))
                    popupDict = p2;

                if (popupDict is not null)
                {
                    model.HasPopup = true;
                    model.IsPopupOpen = popupDict.Elements.GetBoolean("/Open");
                    var pr = popupDict.Elements.GetArray("/Rect");
                    if (pr is { Elements.Count: >= 4 })
                        model.PopupBoundsPdf = NormalizeRect(GetNum(pr, 0), GetNum(pr, 1), GetNum(pr, 2), GetNum(pr, 3));
                }

                result.Add(model);
                if (pdfRef is not null) primaryByRef[pdfRef] = model;
                if (!string.IsNullOrEmpty(model.Id)) primaryByNm[model.Id] = model;
            }

            // Second pass: attach /IRT replies (or preserve as standalone if parent not found)
            foreach (var (rDict, rRef) in replyDicts)
            {
                AnnotationModel? parent = null;
                if (rDict.Elements["/IRT"] is PdfReference irtRef && primaryByRef.TryGetValue(irtRef, out var foundByRef))
                {
                    parent = foundByRef;
                }
                else
                {
                    var irtStr = rDict.Elements.GetString("/IRT");
                    if (!string.IsNullOrEmpty(irtStr) && primaryByNm.TryGetValue(irtStr, out var foundByNm))
                        parent = foundByNm;
                }

                if (parent is not null)
                {
                    var rt = rDict.Elements.GetName("/RT").TrimStart('/');
                    parent.Replies.Add(new AnnotationReply
                    {
                        Id = string.IsNullOrWhiteSpace(rDict.Elements.GetString("/NM")) ? Guid.NewGuid().ToString("N") : rDict.Elements.GetString("/NM"),
                        Author = rDict.Elements.GetString("/T") ?? string.Empty,
                        Contents = rDict.Elements.GetString("/Contents") ?? string.Empty,
                        CreatedUtc = ParsePdfDate(rDict.Elements.GetString("/CreationDate")),
                        ModifiedUtc = ParsePdfDate(rDict.Elements.GetString("/M")),
                        ReplyType = string.IsNullOrWhiteSpace(rt) ? "R" : rt
                    });
                }
                else
                {
                    var standalone = ParseAnnotationDict(rDict, p, refMap, rRef?.ObjectNumber);
                    if (standalone is not null) result.Add(standalone);
                }
            }

            // Link /RT /Group children to their parent with a shared GroupId
            foreach (var (child, irtRef, irtNm) in groupChildren)
            {
                AnnotationModel? parent = null;
                if (irtRef is not null && primaryByRef.TryGetValue(irtRef, out var pByRef))
                    parent = pByRef;
                else if (!string.IsNullOrEmpty(irtNm) && primaryByNm.TryGetValue(irtNm, out var pByNm))
                    parent = pByNm;

                if (parent is not null)
                {
                    parent.GroupId ??= parent.Id;
                    child.GroupId = parent.GroupId;
                }
            }
        }
        return result;
    }

    private static AnnotationModel? ParseAnnotationDict(
        PdfDictionary dict,
        int pageIndex,
        Dictionary<PdfReference, PdfLayerModel> refMap,
        int? pdfObjectNumber = null)
    {
        var pdfSubtype = dict.Elements.GetName("/Subtype");
        var intent = dict.Elements.GetName("/IT");
        var appExt = dict.Elements.GetDictionary("/AppExt");
        var subtypeEx = appExt?.Elements.GetString("/SubtypeEx");
        if (string.IsNullOrWhiteSpace(subtypeEx))
            subtypeEx = dict.Elements.GetString("/ITEx");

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

        // Parse /DS (Default Style CSS string, e.g. "font: bold Helvetica 18pt; text-align:center; color:#FFFFFF")
        var ds = dict.Elements.GetString("/DS");
        if (!string.IsNullOrWhiteSpace(ds))
        {
            ParseDefaultStyleString(ds, style);
        }

        // Inspect /AP/N/Resources/ExtGState for /ca opacity and /BM /Multiply when /CA is absent
        var hasAp = dict.Elements.ContainsKey("/AP");
        if (hasAp)
        {
            InspectAppearanceExtGState(dict, style, hasExplicitCa: dict.Elements.ContainsKey("/CA"));
        }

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
            Author = dict.Elements.GetString("/T") ?? string.Empty,
            Subject = dict.Elements.GetString("/Subj") ?? subtype.Value.ToString(),
            CreatedUtc = ParsePdfDate(dict.Elements.GetString("/CreationDate")),
            ModifiedUtc = ParsePdfDate(dict.Elements.GetString("/M")),
            IsLocked = (dict.Elements.GetInteger("/F") & 128) != 0,
            HasPdfAppearance = hasAp,
            IsAppearanceDirty = false,
            PdfObjectNumber = pdfObjectNumber
        };

        var quads = dict.Elements.GetArray("/QuadPoints");
        if (quads is not null)
        {
            for (var i = 0; i + 7 < quads.Elements.Count; i += 8)
            {
                var xs = new[] { GetNum(quads, i), GetNum(quads, i + 2), GetNum(quads, i + 4), GetNum(quads, i + 6) };
                var ys = new[] { GetNum(quads, i + 1), GetNum(quads, i + 3), GetNum(quads, i + 5), GetNum(quads, i + 7) };
                var minX = xs.Min();
                var maxX = xs.Max();
                var minY = ys.Min();
                var maxY = ys.Max();
                model.QuadRectsPdf.Add(new PdfRect(minX, minY, Math.Max(0.5, maxX - minX), Math.Max(0.5, maxY - minY)));
            }
        }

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
            if (Enum.TryParse<MeasurementUnit>(appExt.Elements.GetString("/MeasurementUnit"), true, out var measurementUnit))
                model.MeasurementUnit = measurementUnit;
            if (appExt.Elements.ContainsKey("/MeasurementPrecision"))
                model.MeasurementPrecision = appExt.Elements.GetInteger("/MeasurementPrecision");
            if (appExt.Elements.ContainsKey("/MeasurementValue"))
                model.MeasurementValue = appExt.Elements.GetReal("/MeasurementValue");
            if (appExt.Elements.ContainsKey("/GroupId")) model.GroupId = appExt.Elements.GetString("/GroupId");
            if (appExt.Elements.ContainsKey("/Rotation")) model.RotationDegrees = appExt.Elements.GetReal("/Rotation");
            if (appExt.Elements.ContainsKey("/ImagePng"))
            {
                try { model.ImageBytesPng = Convert.FromBase64String(appExt.Elements.GetString("/ImagePng")); }
                catch { /* ignore malformed base64 */ }
            }
            var cols = appExt.Elements.GetDictionary("/CustomColumns");
            if (cols is not null)
            {
                foreach (var key in cols.Elements.Keys)
                    model.CustomColumns[key.TrimStart('/')] = cols.Elements.GetString(key);
            }
        }

        // Bluebeam /BSIColumnData is positional in PDFs observed by this application.
        // Preserve slots without inventing names or requiring a /BSIAnnotColumns schema.
        var bsiColumns = dict.Elements["/BSIColumnData"] switch
        {
            PdfReference reference => reference.Value as PdfArray,
            PdfArray array => array,
            _ => null
        };
        if (bsiColumns is not null)
        {
            foreach (var item in bsiColumns.Elements)
            {
                var value = item switch
                {
                    PdfReference reference => reference.Value,
                    _ => item
                };
                model.PositionalCustomColumnValues.Add(value switch
                {
                    PdfString text => text.Value,
                    PdfName name => name.Value.TrimStart('/'),
                    PdfNumber number => number.ToString(),
                    _ => null
                });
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
            var existingByObjNum = new Dictionary<int, PdfDictionary>();
            var existing = page.Elements.GetArray("/Annots");
            if (existing is not null)
            {
                foreach (var item in existing.Elements)
                {
                    var r = item as PdfReference;
                    var d = r?.Value as PdfDictionary ?? item as PdfDictionary;
                    if (d is null) continue;
                    if (r is not null) existingByObjNum[r.ObjectNumber] = d;
                    var sub = d.Elements.GetName("/Subtype");
                    if (sub == "/Popup") continue; // regenerated with parent
                    if (sub is "/Link" or "/Widget" || MapFromPdfSubtype(sub, d.Elements.GetName("/IT"), d, null) is null)
                        preserved.Add(item);
                }
            }

            var newAnnots = new PdfArray(doc);
            foreach (var item in preserved) newAnnots.Elements.Add(item);

            if (byPage.TryGetValue(p, out var pageModels))
            {
                foreach (var m in pageModels)
                {
                    PdfDictionary annotDict;
                    if (m.PdfObjectNumber.HasValue &&
                        existingByObjNum.TryGetValue(m.PdfObjectNumber.Value, out var origDict))
                    {
                        annotDict = origDict;
                        if (!m.IsAppearanceDirty)
                        {
                            UpdateExistingAnnotationMetadata(doc, annotDict, m, layerDicts);
                        }
                        else
                        {
                            // Update the existing indirect dictionary in place so unknown vendor
                            // keys and incoming /IRT or /Parent object references are preserved.
                            PopulateAnnotationDict(doc, annotDict, m, layerDicts);
                        }
                        newAnnots.Elements.Add(annotDict.Reference!);
                    }
                    else
                    {
                        annotDict = BuildAnnotationDict(doc, m, layerDicts);
                        doc.Internals.AddObject(annotDict);
                        newAnnots.Elements.Add(annotDict.Reference!);
                    }

                    if (m.HasPopup)
                    {
                        var popupDict = new PdfDictionary(doc);
                        popupDict.Elements["/Type"] = new PdfName("/Annot");
                        popupDict.Elements["/Subtype"] = new PdfName("/Popup");
                        var pr = (m.PopupBoundsPdf ?? new PdfRect(m.BoundsPdf.Right + 10, m.BoundsPdf.Top - 120, 180, 120)).Normalized();
                        popupDict.Elements["/Rect"] = MakeRealArray(doc, pr.Left, pr.Bottom, pr.Right, pr.Top);
                        popupDict.Elements["/Open"] = new PdfBoolean(m.IsPopupOpen);
                        popupDict.Elements["/Parent"] = annotDict.Reference!;
                        doc.Internals.AddObject(popupDict);
                        annotDict.Elements["/Popup"] = popupDict.Reference!;
                        newAnnots.Elements.Add(popupDict.Reference!);
                    }

                    foreach (var reply in m.Replies)
                    {
                        var replyDict = new PdfDictionary(doc);
                        replyDict.Elements["/Type"] = new PdfName("/Annot");
                        replyDict.Elements["/Subtype"] = new PdfName("/Text");
                        var rect = m.BoundsPdf.Normalized();
                        replyDict.Elements["/Rect"] = MakeRealArray(doc, rect.Left, rect.Bottom, rect.Right, rect.Top);
                        replyDict.Elements["/NM"] = new PdfString(reply.Id);
                        replyDict.Elements["/T"] = new PdfString(reply.Author);
                        replyDict.Elements["/Contents"] = new PdfString(reply.Contents);
                        if (reply.CreatedUtc.HasValue)
                            replyDict.Elements["/CreationDate"] = new PdfString($"D:{reply.CreatedUtc.Value.ToUniversalTime():yyyyMMddHHmmss}Z");
                        if (reply.ModifiedUtc.HasValue)
                            replyDict.Elements["/M"] = new PdfString($"D:{reply.ModifiedUtc.Value.ToUniversalTime():yyyyMMddHHmmss}Z");
                        replyDict.Elements["/IRT"] = annotDict.Reference!;
                        replyDict.Elements["/RT"] = new PdfName($"/{(string.IsNullOrWhiteSpace(reply.ReplyType) ? "R" : reply.ReplyType)}");
                        replyDict.Elements["/F"] = new PdfInteger(4);
                        doc.Internals.AddObject(replyDict);
                        newAnnots.Elements.Add(replyDict.Reference!);
                    }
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
        PopulateAnnotationDict(doc, dict, m, layerDicts);
        return dict;
    }

    private static void PopulateAnnotationDict(
        PdfDocument doc,
        PdfDictionary dict,
        AnnotationModel m,
        Dictionary<string, PdfDictionary> layerDicts)
    {
        dict.Elements["/Type"] = new PdfName("/Annot");
        dict.Elements["/Subtype"] = new PdfName(MapToPdfSubtype(m.Subtype));

        var rect = m.BoundsPdf.Normalized();
        dict.Elements["/Rect"] = MakeRealArray(doc, rect.Left, rect.Bottom, rect.Right, rect.Top);
        dict.Elements["/NM"] = new PdfString(m.Id);
        dict.Elements["/T"] = new PdfString(m.Author);
        dict.Elements["/Subj"] = new PdfString(string.IsNullOrEmpty(m.Subject) ? m.Subtype.ToString() : m.Subject);
        dict.Elements["/Contents"] = new PdfString(m.Contents);
        if (m.CreatedUtc.HasValue)
            dict.Elements["/CreationDate"] = new PdfString($"D:{m.CreatedUtc.Value.ToUniversalTime():yyyyMMddHHmmss}Z");
        if (m.ModifiedUtc.HasValue)
            dict.Elements["/M"] = new PdfString($"D:{m.ModifiedUtc.Value.ToUniversalTime():yyyyMMddHHmmss}Z");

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

        if ((m.Subtype is AnnotationSubtype.Polygon or AnnotationSubtype.Polyline or AnnotationSubtype.Cloud or AnnotationSubtype.CloudPlus or AnnotationSubtype.Arc
            or AnnotationSubtype.Perimeter or AnnotationSubtype.Area or AnnotationSubtype.Distance or AnnotationSubtype.Count) && m.VerticesPdf.Count > 0)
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
            var quads = m.QuadRectsPdf.Count > 0 ? m.QuadRectsPdf : [rect];
            var qArr = new PdfArray(doc);
            foreach (var qr in quads)
            {
                var nq = qr.Normalized();
                qArr.Elements.Add(new PdfReal(nq.Left));
                qArr.Elements.Add(new PdfReal(nq.Top));
                qArr.Elements.Add(new PdfReal(nq.Right));
                qArr.Elements.Add(new PdfReal(nq.Top));
                qArr.Elements.Add(new PdfReal(nq.Left));
                qArr.Elements.Add(new PdfReal(nq.Bottom));
                qArr.Elements.Add(new PdfReal(nq.Right));
                qArr.Elements.Add(new PdfReal(nq.Bottom));
            }
            dict.Elements["/QuadPoints"] = qArr;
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
        appExt.Elements["/MeasurementUnit"] = new PdfString(m.MeasurementUnit.ToString());
        appExt.Elements["/MeasurementPrecision"] = new PdfInteger(m.MeasurementPrecision);
        appExt.Elements["/MeasurementValue"] = new PdfReal(m.MeasurementValue);
        if (!string.IsNullOrEmpty(m.GroupId)) appExt.Elements["/GroupId"] = new PdfString(m.GroupId);
        appExt.Elements["/Rotation"] = new PdfReal(m.RotationDegrees);
        appExt.Elements["/FontFamily"] = new PdfString(m.Style.FontFamily);
        appExt.Elements["/FontSize"] = new PdfReal(m.Style.FontSize);
        appExt.Elements["/TextColor"] = new PdfString(m.Style.TextColorHex);
        appExt.Elements["/Bold"] = new PdfBoolean(m.Style.IsBold);
        appExt.Elements["/Italic"] = new PdfBoolean(m.Style.IsItalic);
        appExt.Elements["/Underline"] = new PdfBoolean(m.Style.IsUnderline);
        appExt.Elements["/LineStyle"] = new PdfString(m.Style.LineStyle.ToString());
        if (m.ImageBytesPng is { Length: > 0 })
            appExt.Elements["/ImagePng"] = new PdfString(Convert.ToBase64String(m.ImageBytesPng));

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
        if (apForm.Reference is null) doc.Internals.AddObject(apForm);
        var apDict = new PdfDictionary(doc);
        apDict.Elements["/N"] = apForm.Reference!;
        dict.Elements["/AP"] = apDict;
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
        if (m.Subtype == AnnotationSubtype.Highlight || m.Style.UseMultiplyBlend)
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

        if (m.Subtype == AnnotationSubtype.Image && m.ImageBytesPng is { Length: > 0 })
        {
            try
            {
                using var ms = new MemoryStream(m.ImageBytesPng, writable: false);
                using var ximg = XImage.FromStream(ms);
                var pdfImg = new PdfImage(doc, ximg);
                doc.Internals.AddObject(pdfImg);
                var xobjDict = new PdfDictionary(doc);
                xobjDict.Elements["/Im0"] = pdfImg.Reference!;
                resources.Elements["/XObject"] = xobjDict;
            }
            catch
            {
                // Fall back to rectangle border if image bytes cannot be decoded
            }
        }

        form.Elements["/Resources"] = resources;

        var (sr, sg, sb) = HexToRgb01(m.Style.StrokeColorHex);
        var hasFill = HasVisibleColor(m.Style.FillColorHex);
        var (fr, fg, fb) = HexToRgb01(m.Style.FillColorHex);

        var ops = new StringBuilder();
        ops.AppendLine("q");
        ops.AppendLine("/GS0 gs");
        if (Math.Abs(m.RotationDegrees) > 0.01)
        {
            var rad = -m.RotationDegrees * Math.PI / 180.0;
            var cos = Math.Cos(rad);
            var sin = Math.Sin(rad);
            var cx = rect.Left + rect.Width / 2.0;
            var cy = rect.Bottom + rect.Height / 2.0;
            var tx = cx - cx * cos + cy * sin;
            var ty = cy - cx * sin - cy * cos;
            ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{cos:F5} {sin:F5} {-sin:F5} {cos:F5} {tx:F2} {ty:F2} cm"));
        }
        ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{sr:F3} {sg:F3} {sb:F3} RG {fr:F3} {fg:F3} {fb:F3} rg {m.Style.LineWidth:F2} w"));

        if (m.Style.LineStyle == LineStyleKind.Dashed) ops.AppendLine("[6 3] 0 d");
        else if (m.Style.LineStyle == LineStyleKind.Dotted) ops.AppendLine("[2 2] 0 d");

        switch (m.Subtype)
        {
            case AnnotationSubtype.Image:
                if (resources.Elements.ContainsKey("/XObject"))
                {
                    ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"q {Math.Max(1, rect.Width):F2} 0 0 {Math.Max(1, rect.Height):F2} {rect.Left:F2} {rect.Bottom:F2} cm /Im0 Do Q"));
                }
                else
                {
                    ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"{rect.Left:F2} {rect.Bottom:F2} {rect.Width:F2} {rect.Height:F2} re {(hasFill ? "B" : "S")}"));
                }
                break;
            case AnnotationSubtype.Rectangle:
            case AnnotationSubtype.Stamp:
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
                foreach (var q in (m.QuadRectsPdf.Count > 0 ? m.QuadRectsPdf : [rect]))
                {
                    var nq = q.Normalized();
                    ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"{sr:F3} {sg:F3} {sb:F3} rg {nq.Left:F2} {nq.Bottom:F2} {nq.Width:F2} {nq.Height:F2} re f"));
                }
                break;

            case AnnotationSubtype.Underline:
                foreach (var q in (m.QuadRectsPdf.Count > 0 ? m.QuadRectsPdf : [rect]))
                {
                    var nq = q.Normalized();
                    ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"{nq.Left:F2} {nq.Bottom + 1:F2} m {nq.Right:F2} {nq.Bottom + 1:F2} l S"));
                }
                break;

            case AnnotationSubtype.Strikeout:
                foreach (var q in (m.QuadRectsPdf.Count > 0 ? m.QuadRectsPdf : [rect]))
                {
                    var nq = q.Normalized();
                    ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"{nq.Left:F2} {nq.Bottom + nq.Height * 0.5:F2} m {nq.Right:F2} {nq.Bottom + nq.Height * 0.5:F2} l S"));
                }
                break;

            case AnnotationSubtype.Squiggly:
                foreach (var q in (m.QuadRectsPdf.Count > 0 ? m.QuadRectsPdf : [rect]))
                {
                    var nq = q.Normalized();
                    ops.Append(string.Create(CultureInfo.InvariantCulture, $"{nq.Left:F2} {nq.Bottom + 2:F2} m "));
                    for (var x = nq.Left + 4; x <= nq.Right; x += 4)
                    {
                        var yOff = ((int)((x - nq.Left) / 4) % 2 == 0) ? nq.Bottom + 2 : nq.Bottom + 5;
                        ops.Append(string.Create(CultureInfo.InvariantCulture, $"{x:F2} {yOff:F2} l "));
                    }
                    ops.AppendLine("S");
                }
                break;

            case AnnotationSubtype.Line:
            case AnnotationSubtype.Arrow:
                if (m.VerticesPdf.Count >= 2)
                {
                    var p0 = m.VerticesPdf[0];
                    var p1 = m.VerticesPdf[1];
                    ops.AppendLine(string.Create(CultureInfo.InvariantCulture, $"{p0.X:F2} {p0.Y:F2} m {p1.X:F2} {p1.Y:F2} l S"));
                    AppendLineEndingOps(ops, p1, p0, m.Style.StartEnding, sr, sg, sb);
                    var endKind = m.Subtype == AnnotationSubtype.Arrow && m.Style.EndEnding == LineEndingKind.None
                        ? LineEndingKind.ClosedArrow
                        : m.Style.EndEnding;
                    AppendLineEndingOps(ops, p0, p1, endKind, sr, sg, sb);
                }
                break;

            case AnnotationSubtype.Arc:
                if (m.VerticesPdf.Count >= 2)
                {
                    var p0 = m.VerticesPdf[0];
                    var p1 = m.VerticesPdf[1];
                    var ctrl = m.VerticesPdf.Count >= 3
                        ? m.VerticesPdf[2]
                        : new PdfPoint((p0.X + p1.X) / 2.0, Math.Max(p0.Y, p1.Y) + 40.0);
                    var c1 = new PdfPoint(p0.X + (2.0 / 3.0) * (ctrl.X - p0.X), p0.Y + (2.0 / 3.0) * (ctrl.Y - p0.Y));
                    var c2 = new PdfPoint(p1.X + (2.0 / 3.0) * (ctrl.X - p1.X), p1.Y + (2.0 / 3.0) * (ctrl.Y - p1.Y));
                    ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                        $"{p0.X:F2} {p0.Y:F2} m {c1.X:F2} {c1.Y:F2} {c2.X:F2} {c2.Y:F2} {p1.X:F2} {p1.Y:F2} c S"));
                }
                break;

            case AnnotationSubtype.Cloud:
            case AnnotationSubtype.CloudPlus:
                AppendCloudOps(ops, m, rect, hasFill);
                if (m.Subtype == AnnotationSubtype.CloudPlus)
                    AppendCalloutOps(ops, m, rect, hasFill, sr, sg, sb);
                break;

            case AnnotationSubtype.Polygon:
            case AnnotationSubtype.Polyline:
                if (m.VerticesPdf.Count >= 2)
                {
                    ops.Append(string.Create(CultureInfo.InvariantCulture, $"{m.VerticesPdf[0].X:F2} {m.VerticesPdf[0].Y:F2} m "));
                    for (var i = 1; i < m.VerticesPdf.Count; i++)
                        ops.Append(string.Create(CultureInfo.InvariantCulture, $"{m.VerticesPdf[i].X:F2} {m.VerticesPdf[i].Y:F2} l "));
                    if (m.Subtype == AnnotationSubtype.Polygon)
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
                AppendCalloutOps(ops, m, rect, hasFill, sr, sg, sb);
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

        var intentOrSubtypeEx = $"{intent} {subtypeEx}";
        if (intentOrSubtypeEx.Contains("CloudPlus", StringComparison.OrdinalIgnoreCase))
            return AnnotationSubtype.CloudPlus;
        if (intentOrSubtypeEx.Contains("PolygonCloud", StringComparison.OrdinalIgnoreCase))
            return AnnotationSubtype.Cloud;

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
        AnnotationSubtype.Distance or AnnotationSubtype.Perimeter or AnnotationSubtype.Area or AnnotationSubtype.Count => "/Line",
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

    private static DateTimeOffset? ParsePdfDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        if (s.StartsWith("D:", StringComparison.Ordinal)) s = s[2..];

        var digitStart = 0;
        while (digitStart < s.Length && !char.IsDigit(s[digitStart])) digitStart++;
        var digits = new StringBuilder();
        for (var i = digitStart; i < s.Length && digits.Length < 14 && char.IsDigit(s[i]); i++)
            digits.Append(s[i]);
        if (digits.Length < 4) return null;

        var year = int.Parse(digits.ToString()[0..4], CultureInfo.InvariantCulture);
        var month = digits.Length >= 6 ? Math.Clamp(int.Parse(digits.ToString()[4..6], CultureInfo.InvariantCulture), 1, 12) : 1;
        var day = digits.Length >= 8 ? Math.Clamp(int.Parse(digits.ToString()[6..8], CultureInfo.InvariantCulture), 1, DateTime.DaysInMonth(year, month)) : 1;
        var hour = digits.Length >= 10 ? Math.Clamp(int.Parse(digits.ToString()[8..10], CultureInfo.InvariantCulture), 0, 23) : 0;
        var minute = digits.Length >= 12 ? Math.Clamp(int.Parse(digits.ToString()[10..12], CultureInfo.InvariantCulture), 0, 59) : 0;
        var second = digits.Length >= 14 ? Math.Clamp(int.Parse(digits.ToString()[12..14], CultureInfo.InvariantCulture), 0, 59) : 0;

        var offset = TimeSpan.Zero;
        var tzMatch = System.Text.RegularExpressions.Regex.Match(s, @"([Zz]|([+\-])(\d{2})'?(\d{2})'?)\s*$");
        if (tzMatch.Success)
        {
            if (!tzMatch.Groups[1].Value.Equals("Z", StringComparison.OrdinalIgnoreCase))
            {
                var sign = tzMatch.Groups[2].Value == "-" ? -1 : 1;
                var tzHour = tzMatch.Groups[3].Success ? int.Parse(tzMatch.Groups[3].Value, CultureInfo.InvariantCulture) : 0;
                var tzMinute = tzMatch.Groups[4].Success ? int.Parse(tzMatch.Groups[4].Value, CultureInfo.InvariantCulture) : 0;
                offset = TimeSpan.FromMinutes(sign * (tzHour * 60 + tzMinute));
            }
        }

        try
        {
            return new DateTimeOffset(year, month, day, hour, minute, second, offset);
        }
        catch
        {
            return null;
        }
    }

    private static string Truncate(string? s, int max)
        => string.IsNullOrEmpty(s) ? string.Empty : (s.Length <= max ? s : s[..(max - 1)] + "…");

    private static void UpdateExistingAnnotationMetadata(
        PdfDocument doc,
        PdfDictionary dict,
        AnnotationModel m,
        Dictionary<string, PdfDictionary> layerDicts)
    {
        dict.Elements["/NM"] = new PdfString(m.Id);
        dict.Elements["/T"] = new PdfString(m.Author);
        dict.Elements["/Subj"] = new PdfString(string.IsNullOrEmpty(m.Subject) ? m.Subtype.ToString() : m.Subject);
        dict.Elements["/Contents"] = new PdfString(m.Contents);
        if (m.ModifiedUtc.HasValue)
            dict.Elements["/M"] = new PdfString($"D:{m.ModifiedUtc.Value.ToUniversalTime():yyyyMMddHHmmss}Z");

        var flags = dict.Elements.ContainsKey("/F") ? dict.Elements.GetInteger("/F") : 4;
        flags = m.IsLocked ? (flags | 128) : (flags & ~128);
        flags = !m.IsVisible ? (flags | 2) : (flags & ~2);
        dict.Elements["/F"] = new PdfInteger(flags);

        if (m.LayerId is not null && layerDicts.TryGetValue(m.LayerId, out var ocgDict) && ocgDict.Reference is not null)
            dict.Elements["/OC"] = ocgDict.Reference;
        else
            dict.Elements.Remove("/OC");
    }

    private static void ParseDefaultStyleString(string ds, AnnotationStyle style)
    {
        foreach (var part in ds.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var colon = part.IndexOf(':');
            if (colon <= 0) continue;
            var key = part[..colon].Trim().ToLowerInvariant();
            var val = part[(colon + 1)..].Trim();

            if (key == "color" && val.StartsWith('#'))
            {
                style.TextColorHex = val.Length == 7 ? val.ToUpperInvariant() : style.TextColorHex;
            }
            else if (key == "text-align")
            {
                style.TextAlignment = val.ToLowerInvariant() switch
                {
                    "center" => TextAlignmentKind.Center,
                    "right" => TextAlignmentKind.Right,
                    _ => TextAlignmentKind.Left
                };
            }
            else if (key == "font")
            {
                var tokens = val.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                var familyParts = new List<string>();
                foreach (var tok in tokens)
                {
                    if (tok.Equals("bold", StringComparison.OrdinalIgnoreCase)) { style.IsBold = true; continue; }
                    if (tok.Equals("italic", StringComparison.OrdinalIgnoreCase)) { style.IsItalic = true; continue; }
                    if (tok.EndsWith("pt", StringComparison.OrdinalIgnoreCase) &&
                        double.TryParse(tok[..^2], NumberStyles.Float, CultureInfo.InvariantCulture, out var pt))
                    {
                        style.FontSize = Math.Clamp(pt, 6, 144);
                        continue;
                    }
                    familyParts.Add(tok.Trim('\'', '"'));
                }
                if (familyParts.Count > 0)
                    style.FontFamily = string.Join(" ", familyParts);
            }
        }
    }

    private static void InspectAppearanceExtGState(PdfDictionary annotDict, AnnotationStyle style, bool hasExplicitCa)
    {
        var ap = annotDict.Elements.GetDictionary("/AP");
        var nRef = ap?.Elements["/N"] as PdfReference;
        var nDict = nRef?.Value as PdfDictionary ?? ap?.Elements.GetDictionary("/N");
        var gs = nDict?.Elements.GetDictionary("/Resources")?.Elements.GetDictionary("/ExtGState");
        if (gs is null) return;

        foreach (var key in gs.Elements.Keys)
        {
            var gsd = gs.Elements.GetDictionary(key);
            if (gsd is null) continue;

            if (gsd.Elements.GetName("/BM") == "/Multiply")
            {
                style.UseMultiplyBlend = true;
            }

            if (!hasExplicitCa && gsd.Elements.ContainsKey("/ca"))
            {
                var ca = gsd.Elements.GetReal("/ca");
                if (ca > 0.01 && ca < 0.99)
                    style.Opacity = Math.Clamp(ca, 0.05, 1.0);
            }
        }
    }

    private static void AppendLineEndingOps(
        StringBuilder ops,
        PdfPoint from,
        PdfPoint to,
        LineEndingKind kind,
        double r,
        double g,
        double b)
    {
        if (kind == LineEndingKind.None) return;
        var dx = to.X - from.X;
        var dy = to.Y - from.Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1.0) return;

        var ux = dx / len;
        var uy = dy / len;
        var px = -uy;
        var py = ux;
        const double size = 10.0;

        if (kind is LineEndingKind.ClosedArrow or LineEndingKind.OpenArrow)
        {
            var lx = to.X - ux * size + px * size * 0.45;
            var ly = to.Y - uy * size + py * size * 0.45;
            var rx = to.X - ux * size - px * size * 0.45;
            var ry = to.Y - uy * size - py * size * 0.45;
            if (kind == LineEndingKind.ClosedArrow)
            {
                ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"{r:F3} {g:F3} {b:F3} rg {lx:F2} {ly:F2} m {to.X:F2} {to.Y:F2} l {rx:F2} {ry:F2} l h f"));
            }
            else
            {
                ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                    $"{lx:F2} {ly:F2} m {to.X:F2} {to.Y:F2} l {rx:F2} {ry:F2} l S"));
            }
        }
        else if (kind == LineEndingKind.Butt)
        {
            ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{to.X + px * size * 0.5:F2} {to.Y + py * size * 0.5:F2} m {to.X - px * size * 0.5:F2} {to.Y - py * size * 0.5:F2} l S"));
        }
    }

    private static void AppendCloudOps(StringBuilder ops, AnnotationModel m, PdfRect rect, bool hasFill)
    {
        var pts = m.VerticesPdf.Count >= 3
            ? m.VerticesPdf
            : [new PdfPoint(rect.Left, rect.Bottom), new PdfPoint(rect.Right, rect.Bottom), new PdfPoint(rect.Right, rect.Top), new PdfPoint(rect.Left, rect.Top)];

        var arcSize = Math.Max(8.0, m.Style.CloudArcSize);
        ops.Append(string.Create(CultureInfo.InvariantCulture, $"{pts[0].X:F2} {pts[0].Y:F2} m "));
        for (var i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            var dx = b.X - a.X;
            var dy = b.Y - a.Y;
            var len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 1.0) continue;

            var steps = Math.Max(1, (int)Math.Round(len / arcSize));
            var nx = -dy / len;
            var ny = dx / len;
            var bulge = Math.Min(arcSize * 0.45, len / (steps * 2.0));

            for (var s = 0; s < steps; s++)
            {
                var t0 = (double)s / steps;
                var t1 = (double)(s + 1) / steps;
                var sx = a.X + dx * t0;
                var sy = a.Y + dy * t0;
                var ex = a.X + dx * t1;
                var ey = a.Y + dy * t1;
                var cx = (sx + ex) / 2.0 + nx * bulge;
                var cy = (sy + ey) / 2.0 + ny * bulge;
                var c1x = sx + (2.0 / 3.0) * (cx - sx);
                var c1y = sy + (2.0 / 3.0) * (cy - sy);
                var c2x = ex + (2.0 / 3.0) * (cx - ex);
                var c2y = ey + (2.0 / 3.0) * (cy - ey);
                ops.Append(string.Create(CultureInfo.InvariantCulture, $"{c1x:F2} {c1y:F2} {c2x:F2} {c2y:F2} {ex:F2} {ey:F2} c "));
            }
        }
        ops.AppendLine(hasFill ? "b" : "s");
    }

    private static void AppendCalloutOps(StringBuilder ops, AnnotationModel m, PdfRect rect, bool hasFill, double sr, double sg, double sb)
    {
        if (m.CalloutPointsPdf.Count >= 2)
        {
            var p0 = m.CalloutPointsPdf[0];
            var p1 = m.CalloutPointsPdf[1];
            ops.Append(string.Create(CultureInfo.InvariantCulture, $"{p0.X:F2} {p0.Y:F2} m {p1.X:F2} {p1.Y:F2} l "));
            if (m.CalloutPointsPdf.Count >= 3)
                ops.Append(string.Create(CultureInfo.InvariantCulture, $"{m.CalloutPointsPdf[2].X:F2} {m.CalloutPointsPdf[2].Y:F2} l "));
            ops.AppendLine("S");
            AppendLineEndingOps(ops, p1, p0, LineEndingKind.ClosedArrow, sr, sg, sb);
        }

        if (m.Subtype != AnnotationSubtype.Typewriter)
        {
            ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"{rect.Left:F2} {rect.Bottom:F2} {rect.Width:F2} {rect.Height:F2} re {(hasFill ? "B" : "S")}"));
        }

        var (tr, tg, tb) = HexToRgb01(m.Style.TextColorHex);
        var text = string.IsNullOrWhiteSpace(m.Contents) ? m.Subtype.ToString() : m.Contents;
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var lineY = rect.Top - m.Style.FontSize - 4;
        foreach (var line in lines)
        {
            ops.AppendLine(string.Create(CultureInfo.InvariantCulture,
                $"BT /F1 {m.Style.FontSize:F1} Tf {tr:F3} {tg:F3} {tb:F3} rg {rect.Left + 4:F2} {lineY:F2} Td ({EscapePdfText(line)}) Tj ET"));
            lineY -= m.Style.FontSize * 1.2;
        }
    }

    private static List<string> ReadPageLabels(PdfDocument doc)
    {
        var labels = Enumerable.Range(1, doc.PageCount).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToList();
        var plDict = doc.Internals.Catalog.Elements.GetDictionary("/PageLabels");
        var nums = plDict?.Elements.GetArray("/Nums");
        if (nums is null || nums.Elements.Count < 2) return labels;

        var ranges = new List<(int StartPage, string Style, string Prefix, int StartNum)>();
        for (var i = 0; i + 1 < nums.Elements.Count; i += 2)
        {
            if (nums.Elements[i] is not PdfInteger idxInt) continue;
            var rDict = (nums.Elements[i + 1] as PdfReference)?.Value as PdfDictionary ?? nums.Elements[i + 1] as PdfDictionary;
            if (rDict is null) continue;
            var style = rDict.Elements.GetName("/S").TrimStart('/');
            var prefix = rDict.Elements.ContainsKey("/P") ? rDict.Elements.GetString("/P") : string.Empty;
            var st = rDict.Elements.ContainsKey("/St") ? rDict.Elements.GetInteger("/St") : 1;
            ranges.Add((idxInt.Value, style, prefix, st));
        }

        if (ranges.Count == 0) return labels;
        ranges.Sort((a, b) => a.StartPage.CompareTo(b.StartPage));

        for (var p = 0; p < doc.PageCount; p++)
        {
            var active = ranges.LastOrDefault(r => r.StartPage <= p);
            if (active.StartPage > p) continue;
            var numVal = active.StartNum + (p - active.StartPage);
            var numText = active.Style switch
            {
                "D" => numVal.ToString(CultureInfo.InvariantCulture),
                "R" => ToRoman(numVal),
                "r" => ToRoman(numVal).ToLowerInvariant(),
                "A" => ToAlpha(numVal),
                "a" => ToAlpha(numVal).ToLowerInvariant(),
                _ => string.Empty
            };
            labels[p] = active.Prefix + numText;
        }
        return labels;
    }

    private static string ToRoman(int n)
    {
        if (n <= 0) return n.ToString(CultureInfo.InvariantCulture);
        (int V, string S)[] map = [(1000,"M"),(900,"CM"),(500,"D"),(400,"CD"),(100,"C"),(90,"XC"),(50,"L"),(40,"XL"),(10,"X"),(9,"IX"),(5,"V"),(4,"IV"),(1,"I")];
        var sb = new StringBuilder();
        foreach (var (v, s) in map) { while (n >= v) { sb.Append(s); n -= v; } }
        return sb.ToString();
    }

    private static string ToAlpha(int n)
    {
        if (n <= 0) return string.Empty;
        var c = (char)('A' + ((n - 1) % 26));
        return new string(c, ((n - 1) / 26) + 1);
    }

    private static List<Pdf3DNodeModel> Read3DNodes(PdfDocument doc)
    {
        var nodes = new List<Pdf3DNodeModel>();
        for (var p = 0; p < doc.PageCount; p++)
        {
            var annots = doc.Pages[p].Elements.GetArray("/Annots");
            if (annots is null) continue;
            var idx = 0;
            foreach (var item in annots.Elements)
            {
                var d = (item as PdfReference)?.Value as PdfDictionary ?? item as PdfDictionary;
                if (d?.Elements.GetName("/Subtype") != "/3D") continue;
                idx++;
                var name = d.Elements.ContainsKey("/T") ? d.Elements.GetString("/T") : $"3D Model {idx}";
                var d3d = d.Elements.GetDictionary("/3DD");
                var fmt = d3d?.Elements.GetName("/Subtype").TrimStart('/');
                nodes.Add(new Pdf3DNodeModel
                {
                    PageNumber = p + 1,
                    Name = string.IsNullOrWhiteSpace(name) ? $"3D Model {idx}" : name,
                    Format = string.IsNullOrWhiteSpace(fmt) ? "3D" : fmt
                });
            }
        }
        return nodes;
    }

    private static List<PdfJavaScriptEntry> ReadJavaScriptEntries(PdfDocument doc)
    {
        var list = new List<PdfJavaScriptEntry>();
        var names = doc.Internals.Catalog.Elements.GetDictionary("/Names");
        var jsTree = names?.Elements.GetDictionary("/JavaScript");
        if (jsTree is not null)
            CollectJsNameTree(jsTree, list);

        var openAction = doc.Internals.Catalog.Elements.GetDictionary("/OpenAction");
        if (openAction?.Elements.GetName("/S") == "/JavaScript")
        {
            list.Add(new PdfJavaScriptEntry
            {
                Scope = "Document",
                Name = "OpenAction",
                Trigger = "Document Open",
                ScriptPreview = ExtractJsString(openAction.Elements["/JS"])
            });
        }

        for (var p = 0; p < doc.PageCount; p++)
        {
            var page = doc.Pages[p];
            var pageAa = page.Elements.GetDictionary("/AA");
            if (pageAa is not null)
            {
                foreach (var k in pageAa.Elements.Keys)
                {
                    var act = pageAa.Elements.GetDictionary(k);
                    if (act?.Elements.GetName("/S") == "/JavaScript")
                    {
                        list.Add(new PdfJavaScriptEntry
                        {
                            Scope = $"Page {p + 1}",
                            Name = $"Page Action {k}",
                            Trigger = k.TrimStart('/'),
                            ScriptPreview = ExtractJsString(act.Elements["/JS"])
                        });
                    }
                }
            }

            var annots = page.Elements.GetArray("/Annots");
            if (annots is null) continue;
            foreach (var item in annots.Elements)
            {
                var d = (item as PdfReference)?.Value as PdfDictionary ?? item as PdfDictionary;
                if (d is null) continue;
                var act = d.Elements.GetDictionary("/A");
                if (act?.Elements.GetName("/S") == "/JavaScript")
                {
                    list.Add(new PdfJavaScriptEntry
                    {
                        Scope = $"Page {p + 1} Annot",
                        Name = d.Elements.ContainsKey("/NM") ? d.Elements.GetString("/NM") : d.Elements.GetName("/Subtype"),
                        Trigger = "Activate",
                        ScriptPreview = ExtractJsString(act.Elements["/JS"])
                    });
                }
            }
        }
        return list;
    }

    private static void CollectJsNameTree(PdfDictionary node, List<PdfJavaScriptEntry> list)
    {
        var names = node.Elements.GetArray("/Names");
        if (names is not null)
        {
            for (var i = 0; i + 1 < names.Elements.Count; i += 2)
            {
                var jsName = names.Elements[i] is PdfString ps ? ps.Value : $"Script {i / 2 + 1}";
                var act = (names.Elements[i + 1] as PdfReference)?.Value as PdfDictionary ?? names.Elements[i + 1] as PdfDictionary;
                if (act is not null)
                {
                    list.Add(new PdfJavaScriptEntry
                    {
                        Scope = "Document",
                        Name = jsName,
                        Trigger = "Document Script",
                        ScriptPreview = ExtractJsString(act.Elements["/JS"])
                    });
                }
            }
        }
        var kids = node.Elements.GetArray("/Kids");
        if (kids is not null)
        {
            foreach (var k in kids.Elements)
            {
                var kd = (k as PdfReference)?.Value as PdfDictionary ?? k as PdfDictionary;
                if (kd is not null) CollectJsNameTree(kd, list);
            }
        }
    }

    private static string ExtractJsString(PdfItem? item)
    {
        if (item is PdfString ps) return ps.Value;
        if (item is PdfReference r && r.Value is PdfDictionary d && d.Stream?.Value is not null)
            return Encoding.UTF8.GetString(d.Stream.UnfilteredValue);
        if (item is PdfDictionary dict && dict.Stream?.Value is not null)
            return Encoding.UTF8.GetString(dict.Stream.UnfilteredValue);
        return string.Empty;
    }
}
