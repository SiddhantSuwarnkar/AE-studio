using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AecPdfStudio.Core.Annotations;
using AecPdfStudio.Core.Models;
using AecPdfStudio.Desktop.Rendering;
using AecPdfStudio.Desktop.Services;
using AecPdfStudio.ViewModels;
using SkiaSharp;

namespace AecPdfStudio.Desktop.Controls;

/// <summary>
/// Interactive SkiaSharp overlay hosted per PDF page for creating, selecting, moving, resizing,
/// rotating, erasing, and dropping Tool Chest presets onto PDF coordinates.
/// </summary>
public sealed class PageOverlayCanvas : Image
{
    private enum DragMode { None, CreateRect, CreateInk, Move, Resize, Rotate, MarqueeSelect }

    private MainViewModel? _mainVm;
    private PageViewItemViewModel? _pageVm;
    private WriteableBitmap? _bitmap;

    private DragMode _dragMode = DragMode.None;
    private Point _dragStartDip;
    private PdfPoint _dragStartPdf;
    private AnnotationModel? _previewModel;
    private List<PdfPoint> _polyVertices = [];
    private readonly List<PdfPoint> _calibrationPoints = [];
    private List<AnnotationGeometrySnapshot> _transformBefore = [];
    private int _activeHandleIndex = -1;
    private PdfRect? _marqueePdf;

    public PageOverlayCanvas()
    {
        Stretch = Stretch.Fill;
        AllowDrop = true;
        IsHitTestVisible = true;
        BackgroundHitFix();

        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => Redraw();
        SizeChanged += (_, _) => Redraw();

        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        MouseRightButtonDown += OnMouseRightButtonDown;
        Drop += OnDrop;
        DragOver += (_, e) => e.Effects = e.Data.GetDataPresent(typeof(ToolChestPresetModel)) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void BackgroundHitFix()
    {
        // Image with Source != null receives hit-tests across its full rect when Stretch=Fill.
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        _pageVm = DataContext as PageViewItemViewModel;
        if (_mainVm is null)
        {
            _mainVm = FindMainViewModel();
            if (_mainVm is not null)
                _mainVm.OverlayInvalidated += Redraw;
        }
        Redraw();
    }

    private MainViewModel? FindMainViewModel()
    {
        DependencyObject? cur = this;
        while (cur is not null)
        {
            if (cur is FrameworkElement fe && fe.DataContext is MainViewModel mvm)
                return mvm;
            cur = VisualTreeHelper.GetParent(cur);
        }
        return Application.Current?.MainWindow?.DataContext as MainViewModel;
    }

    public void Redraw()
    {
        _mainVm ??= FindMainViewModel();
        if (_pageVm is null || _mainVm?.SelectedTab is null) return;

        var tab = _mainVm.SelectedTab;
        var wDip = Math.Max(1, _pageVm.DisplayWidth);
        var hDip = Math.Max(1, _pageVm.DisplayHeight);
        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var pxW = Math.Clamp((int)Math.Round(wDip * dpi), 1, 4096);
        var pxH = Math.Clamp((int)Math.Round(hDip * dpi), 1, 4096);

        if (_bitmap is null || _bitmap.PixelWidth != pxW || _bitmap.PixelHeight != pxH)
        {
            _bitmap = new WriteableBitmap(pxW, pxH, 96 * dpi, 96 * dpi, PixelFormats.Pbgra32, null);
            Source = _bitmap;
        }

        _bitmap.Lock();
        try
        {
            var info = new SKImageInfo(pxW, pxH, SKColorType.Bgra8888, SKAlphaType.Premul);
            using var surface = SKSurface.Create(info, _bitmap.BackBuffer, _bitmap.BackBufferStride);
            if (surface is not null)
            {
                var pageAnnots = tab.Annotations.Where(a => a.PageIndex == _pageVm.PageIndex);
                SkiaAnnotationRenderer.RenderPageOverlay(
                    surface.Canvas,
                    pxW,
                    pxH,
                    _pageVm.Info.WidthPoints,
                    _pageVm.Info.HeightPoints,
                    tab.ZoomPercent,
                    tab.RotationDegrees,
                    dpi,
                    pageAnnots,
                    _previewModel,
                    _marqueePdf);
            }
            _bitmap.AddDirtyRect(new Int32Rect(0, 0, pxW, pxH));
        }
        finally
        {
            _bitmap.Unlock();
        }
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _mainVm ??= FindMainViewModel();
        if (_mainVm?.SelectedTab is null || _pageVm is null) return;

        var tab = _mainVm.SelectedTab;
        if (_mainVm.ActiveCursorTool == "Pan") return;

        var pos = e.GetPosition(this);
        var pdfPt = ScreenToPdf(pos);

        if (_mainVm.IsCalibratingMeasurement)
        {
            _calibrationPoints.Add(pdfPt);
            if (_calibrationPoints.Count == 1)
            {
                _mainVm.StatusMessage = "Select the second calibration point.";
                e.Handled = true;
                return;
            }

            var pdfDistance = MeasurementCalculator.PointDistance(_calibrationPoints[0], _calibrationPoints[1]);
            _mainVm.CalibrationPdfDistance = pdfDistance;
            var pageIndex = _mainVm.SelectedTab.CurrentPage - 1;
            var existing = _mainVm.SelectedTab.PageMeasurementCalibrations.FirstOrDefault(c => c.PageIndex == pageIndex);
            if (existing is null)
            {
                _mainVm.SelectedTab.PageMeasurementCalibrations.Add(new PageMeasurementCalibration
                {
                    PageIndex = pageIndex,
                    ReferencePdfDistance = pdfDistance,
                    KnownWorldDistance = _mainVm.CalibrationWorldDistance,
                    Unit = _mainVm.CalibrationUnit,
                    Precision = _mainVm.MeasurementPrecision
                });
            }
            else
            {
                existing.ReferencePdfDistance = pdfDistance;
                existing.KnownWorldDistance = _mainVm.CalibrationWorldDistance;
                existing.Unit = _mainVm.CalibrationUnit;
                existing.Precision = _mainVm.MeasurementPrecision;
            }
            _mainVm.SelectedTab.IsModified = true;
            _mainVm.IsCalibratingMeasurement = false;
            _mainVm.StatusMessage = $"Page calibration set from {pdfDistance:F2} PDF points.";
            _calibrationPoints.Clear();
            e.Handled = true;
            return;
        }

        // Multi-click polygon/cloud/polyline/arc completion on double-click
        if (e.ClickCount == 2 && _polyVertices.Count >= 2 && _mainVm.ActiveToolSubtype is AnnotationSubtype.Polygon or AnnotationSubtype.Polyline or AnnotationSubtype.Cloud or AnnotationSubtype.CloudPlus or AnnotationSubtype.Arc
            or AnnotationSubtype.Perimeter or AnnotationSubtype.Area or AnnotationSubtype.Count)
        {
            FinishPolyAnnotation();
            e.Handled = true;
            return;
        }

        // Double-click in Select mode edits text contents
        if (e.ClickCount == 2 && _mainVm.ActiveCursorTool == "Select")
        {
            var hitEdit = HitTest(pdfPt);
            if (hitEdit is not null && !hitEdit.IsEffectivelyLocked)
            {
                var dlg = new TextInputDialog("Edit Markup Text", "Contents:", hitEdit.Contents)
                {
                    Owner = Application.Current?.MainWindow
                };
                if (dlg.ShowDialog() == true && dlg.ResultText != hitEdit.Contents)
                {
                    var oldContents = hitEdit.Contents;
                    var styleSnap = hitEdit.Model.Style.Clone();
                    tab.UndoRedo.Execute(new UpdateAnnotationStyleCommand(
                        hitEdit.Model,
                        styleSnap,
                        styleSnap,
                        oldContents: oldContents,
                        newContents: dlg.ResultText));
                    hitEdit.NotifyAllChanged();
                    tab.IsModified = true;
                    _ = tab.SuppressAndInvalidatePagesAsync([hitEdit]);
                    _mainVm.MarkupsList.RefreshFilter();
                    Redraw();
                }
                e.Handled = true;
                return;
            }
        }

        // Format Painter mode
        if (_mainVm.ActiveCursorTool == "FormatPainter")
        {
            var target = HitTest(pdfPt);
            if (target is not null)
                _mainVm.HandleCanvasClickForFormatPainter(target);
            e.Handled = true;
            return;
        }

        // Eraser tool
        if (_mainVm.ActiveToolSubtype == AnnotationSubtype.Eraser)
        {
            var hitErase = HitTest(pdfPt);
            if (hitErase is not null && !hitErase.IsEffectivelyLocked)
            {
                tab.SelectSingleAnnotation(hitErase, includeGroup: false);
                tab.DeleteSelectedAnnotations();
                Redraw();
            }
            e.Handled = true;
            return;
        }

        // Select / Transform mode
        if (_mainVm.ActiveToolSubtype is null)
        {
            if (tab.SelectedAnnotations.Count == 1 && !tab.SelectedAnnotations[0].IsEffectivelyLocked)
            {
                var sel = tab.SelectedAnnotations[0];
                if (IsRotationHandleHit(pos, sel.Model))
                {
                    _dragMode = DragMode.Rotate;
                    _dragStartDip = pos;
                    _transformBefore = [AnnotationGeometrySnapshot.Capture(sel.Model)];
                    CaptureMouse();
                    e.Handled = true;
                    return;
                }

                var hIdx = HitTestHandle(pos, sel.Model);
                if (hIdx >= 0)
                {
                    _dragMode = DragMode.Resize;
                    _activeHandleIndex = hIdx;
                    _dragStartDip = pos;
                    _dragStartPdf = pdfPt;
                    _transformBefore = [AnnotationGeometrySnapshot.Capture(sel.Model)];
                    CaptureMouse();
                    e.Handled = true;
                    return;
                }
            }

            var hit = HitTest(pdfPt);
            if (hit is not null)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
                    tab.ToggleAnnotationSelection(hit);
                else if (!hit.IsSelected)
                    tab.SelectSingleAnnotation(hit);

                if (tab.SelectedAnnotations.Any(a => !a.IsEffectivelyLocked))
                {
                    _dragMode = DragMode.Move;
                    _dragStartDip = pos;
                    _dragStartPdf = pdfPt;
                    _transformBefore = tab.SelectedAnnotations.Where(a => !a.IsEffectivelyLocked).Select(a => AnnotationGeometrySnapshot.Capture(a.Model)).ToList();
                    CaptureMouse();
                }
            }
            else
            {
                tab.ClearSelection();
                _dragMode = DragMode.MarqueeSelect;
                _dragStartPdf = pdfPt;
                _marqueePdf = new PdfRect(pdfPt.X, pdfPt.Y, 1, 1);
                CaptureMouse();
            }

            _mainVm.SyncDynamicPropertiesFromSelection();
            Redraw();
            e.Handled = true;
            return;
        }

        // Active annotation creation tool
        var subtype = _mainVm.ActiveToolSubtype.Value;
        if (subtype == AnnotationSubtype.Note)
        {
            var note = CreateBaseModel(subtype, new PdfRect(pdfPt.X - 12, pdfPt.Y - 12, 24, 24));
            var dlg = new TextInputDialog("Sticky Note", "Note text:", note.Contents) { Owner = Application.Current?.MainWindow };
            if (dlg.ShowDialog() == true) note.Contents = dlg.ResultText;
            tab.AddAnnotation(note);
            Redraw();
            e.Handled = true;
            return;
        }

        if (subtype is AnnotationSubtype.Polygon or AnnotationSubtype.Polyline or AnnotationSubtype.Cloud or AnnotationSubtype.CloudPlus or AnnotationSubtype.Arc
            or AnnotationSubtype.Distance or AnnotationSubtype.Perimeter or AnnotationSubtype.Area or AnnotationSubtype.Count)
        {
            _polyVertices.Add(pdfPt);
            _previewModel = CreateBaseModel(subtype, ComputeBounds(_polyVertices));
            _previewModel.VerticesPdf = [.. _polyVertices];
            if (subtype == AnnotationSubtype.Distance && _polyVertices.Count >= 2)
                FinishPolyAnnotation();
            else if (subtype == AnnotationSubtype.Count)
            {
                _previewModel.MeasurementValue = _polyVertices.Count;
            }
            if (subtype == AnnotationSubtype.Arc && _polyVertices.Count >= 3)
                FinishPolyAnnotation();
            Redraw();
            e.Handled = true;
            return;
        }

        if (subtype == AnnotationSubtype.Pen)
        {
            _dragMode = DragMode.CreateInk;
            _previewModel = CreateBaseModel(subtype, new PdfRect(pdfPt.X, pdfPt.Y, 1, 1));
            _previewModel.InkStrokesPdf = [[pdfPt]];
            CaptureMouse();
            Redraw();
            e.Handled = true;
            return;
        }

        // Drag-to-place shapes, lines, arrows, callouts, text boxes, highlights, stamps, images
        _dragMode = DragMode.CreateRect;
        _dragStartDip = pos;
        _dragStartPdf = pdfPt;
        _previewModel = CreateBaseModel(subtype, new PdfRect(pdfPt.X, pdfPt.Y, 1, 1));
        if (subtype is AnnotationSubtype.Line or AnnotationSubtype.Arrow)
            _previewModel.VerticesPdf = [pdfPt, pdfPt];
        CaptureMouse();
        Redraw();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_mainVm?.SelectedTab is null || _pageVm is null) return;
        var tab = _mainVm.SelectedTab;
        var pos = e.GetPosition(this);
        var pdfPt = ScreenToPdf(pos);

        if (_dragMode == DragMode.CreateInk && _previewModel is not null)
        {
            _previewModel.InkStrokesPdf[0].Add(pdfPt);
            _previewModel.BoundsPdf = ComputeBounds(_previewModel.InkStrokesPdf[0]);
            Redraw();
            return;
        }

        if (_dragMode == DragMode.CreateRect && _previewModel is not null)
        {
            var r = new PdfRect(
                Math.Min(_dragStartPdf.X, pdfPt.X),
                Math.Min(_dragStartPdf.Y, pdfPt.Y),
                Math.Max(4, Math.Abs(pdfPt.X - _dragStartPdf.X)),
                Math.Max(4, Math.Abs(pdfPt.Y - _dragStartPdf.Y)));
            _previewModel.BoundsPdf = r;
            if (_previewModel.Subtype is AnnotationSubtype.Line or AnnotationSubtype.Arrow)
                _previewModel.VerticesPdf = [_dragStartPdf, pdfPt];
            else if (_previewModel.Subtype == AnnotationSubtype.Callout)
                _previewModel.CalloutPointsPdf = [_dragStartPdf, new PdfPoint((_dragStartPdf.X + r.Left) / 2.0, r.Center.Y), new PdfPoint(r.Left, r.Center.Y)];
            Redraw();
            return;
        }

        if (_dragMode == DragMode.Move && _transformBefore.Count > 0)
        {
            var dx = pdfPt.X - _dragStartPdf.X;
            var dy = pdfPt.Y - _dragStartPdf.Y;
            foreach (var snap in _transformBefore)
            {
                snap.Target.BoundsPdf = new PdfRect(snap.Bounds.X + dx, snap.Bounds.Y + dy, snap.Bounds.Width, snap.Bounds.Height);
                snap.Target.VerticesPdf = snap.Vertices.Select(v => new PdfPoint(v.X + dx, v.Y + dy)).ToList();
                snap.Target.CalloutPointsPdf = snap.CalloutPoints.Select(v => new PdfPoint(v.X + dx, v.Y + dy)).ToList();
                snap.Target.InkStrokesPdf = snap.InkStrokes.Select(s => s.Select(v => new PdfPoint(v.X + dx, v.Y + dy)).ToList()).ToList();
                snap.Target.QuadRectsPdf = snap.QuadRects.Select(q => new PdfRect(q.X + dx, q.Y + dy, q.Width, q.Height)).ToList();
            }
            Redraw();
            return;
        }

        if (_dragMode == DragMode.MarqueeSelect)
        {
            _marqueePdf = new PdfRect(
                Math.Min(_dragStartPdf.X, pdfPt.X),
                Math.Min(_dragStartPdf.Y, pdfPt.Y),
                Math.Abs(pdfPt.X - _dragStartPdf.X),
                Math.Abs(pdfPt.Y - _dragStartPdf.Y));
            Redraw();
            return;
        }

        if (_dragMode == DragMode.Resize && _transformBefore.Count == 1)
        {
            var snap = _transformBefore[0];
            var b = snap.Bounds;
            var newBounds = PdfCoordinateTransform.ResizeRectByScreenHandle(
                b,
                _activeHandleIndex,
                pos.X,
                pos.Y,
                _pageVm.Info.WidthPoints,
                _pageVm.Info.HeightPoints,
                tab.ZoomPercent,
                tab.RotationDegrees,
                minPdfSizePt: 8.0);
            snap.Target.BoundsPdf = newBounds;

            var oldW = Math.Max(1e-3, b.Width);
            var oldH = Math.Max(1e-3, b.Height);
            var sx = newBounds.Width / oldW;
            var sy = newBounds.Height / oldH;
            PdfPoint ScalePt(PdfPoint p) => new(newBounds.Left + (p.X - b.Left) * sx, newBounds.Bottom + (p.Y - b.Bottom) * sy);

            snap.Target.VerticesPdf = snap.Vertices.Select(ScalePt).ToList();
            snap.Target.CalloutPointsPdf = snap.CalloutPoints.Select(ScalePt).ToList();
            snap.Target.InkStrokesPdf = snap.InkStrokes.Select(s => s.Select(ScalePt).ToList()).ToList();
            snap.Target.QuadRectsPdf = snap.QuadRects.Select(q =>
                new PdfRect(
                    newBounds.Left + (q.Left - b.Left) * sx,
                    newBounds.Bottom + (q.Bottom - b.Bottom) * sy,
                    q.Width * sx,
                    q.Height * sy)).ToList();
            Redraw();
            return;
        }

        if (_dragMode == DragMode.Rotate && _transformBefore.Count == 1)
        {
            var snap = _transformBefore[0];
            var (sx, sy, sw, sh) = PdfCoordinateTransform.PdfRectToScreen(snap.Bounds, _pageVm.Info.WidthPoints, _pageVm.Info.HeightPoints, tab.ZoomPercent, tab.RotationDegrees);
            var cx = sx + sw / 2.0;
            var cy = sy + sh / 2.0;
            var angle = Math.Atan2(pos.Y - cy, pos.X - cx) * (180.0 / Math.PI) + 90.0;
            snap.Target.RotationDegrees = Math.Round(angle, 1);
            Redraw();
        }
    }

    private async void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_dragMode == DragMode.None || _mainVm?.SelectedTab is null) return;
        var tab = _mainVm.SelectedTab;
        ReleaseMouseCapture();

        if (_dragMode == DragMode.MarqueeSelect)
        {
            if (_marqueePdf is { Width: > 4, Height: > 4 } mr)
            {
                var hits = tab.Annotations
                    .Where(a => a.PageIndex == _pageVm!.PageIndex && a.IsVisible && a.Model.BoundsPdf.Intersects(mr))
                    .ToList();
                tab.ClearSelection();
                foreach (var h in hits)
                {
                    h.IsSelected = true;
                    tab.SelectedAnnotations.Add(h);
                }
                _mainVm.SyncDynamicPropertiesFromSelection();
                _mainVm.MarkupsList.SyncSelectionFromCanvas(tab.SelectedAnnotations.FirstOrDefault());
            }
            _marqueePdf = null;
            _dragMode = DragMode.None;
            Redraw();
            return;
        }

        if (_dragMode is DragMode.Move or DragMode.Resize or DragMode.Rotate && _transformBefore.Count > 0)
        {
            var editedItems = new List<AnnotationItemViewModel>();
            foreach (var s in _transformBefore)
            {
                s.Target.IsAppearanceDirty = true;
                var vmItem = tab.Annotations.FirstOrDefault(a => ReferenceEquals(a.Model, s.Target));
                if (vmItem is not null) editedItems.Add(vmItem);
            }
            var after = _transformBefore.Select(s => AnnotationGeometrySnapshot.Capture(s.Target)).ToList();
            tab.UndoRedo.Execute(new TransformAnnotationsCommand(_transformBefore, after, _dragMode.ToString()));
            _ = tab.SuppressAndInvalidatePagesAsync(editedItems);
            _transformBefore = [];
            _dragMode = DragMode.None;
            Redraw();
            return;
        }

        if (_dragMode is DragMode.CreateRect or DragMode.CreateInk && _previewModel is not null)
        {
            var created = _previewModel;
            _previewModel = null;
            _dragMode = DragMode.None;

            if (created.Subtype == AnnotationSubtype.Image)
            {
                var imgDlg = new Microsoft.Win32.OpenFileDialog { Filter = "Images (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
                if (imgDlg.ShowDialog() == true)
                    created.ImageBytesPng = File.ReadAllBytes(imgDlg.FileName);
                else
                {
                    Redraw();
                    return;
                }
            }
            else if (AnnotationModel.IsTextBoxLike(created.Subtype) || created.Subtype == AnnotationSubtype.Stamp)
            {
                if (string.IsNullOrWhiteSpace(created.Contents))
                {
                    var defaultTxt = created.Subtype == AnnotationSubtype.Stamp ? "APPROVED" : string.Empty;
                    var txtDlg = new TextInputDialog($"{created.Subtype} Text", "Enter text:", defaultTxt) { Owner = Application.Current?.MainWindow };
                    if (txtDlg.ShowDialog() == true) created.Contents = txtDlg.ResultText;
                }
            }

            if (created.BoundsPdf.Width < 10 && created.BoundsPdf.Height < 10)
            {
                created.BoundsPdf = new PdfRect(created.BoundsPdf.X, created.BoundsPdf.Y - 24, 120, 32);
            }

            if (AnnotationModel.IsTextMarkup(created.Subtype) && tab.Model.Session is not null)
            {
                var quads = await tab.Model.Session.GetTextQuadsInRectAsync(_pageVm!.PageIndex, created.BoundsPdf);
                if (quads.Count > 0)
                {
                    created.QuadRectsPdf = [.. quads];
                    var minX = quads.Min(q => q.Left);
                    var minY = quads.Min(q => q.Bottom);
                    var maxX = quads.Max(q => q.Right);
                    var maxY = quads.Max(q => q.Top);
                    created.BoundsPdf = new PdfRect(minX, minY, maxX - minX, maxY - minY);
                }
                else
                {
                    created.QuadRectsPdf = [created.BoundsPdf.Normalized()];
                }
            }

            tab.AddAnnotation(created);
            _mainVm.SetCursorToolCommand.Execute("Select");
            Redraw();
        }
    }

    private void OnMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_polyVertices.Count >= 2 ||
            (_mainVm?.ActiveToolSubtype == AnnotationSubtype.Count && _polyVertices.Count >= 1))
        {
            FinishPolyAnnotation();
            e.Handled = true;
        }
    }

    private void FinishPolyAnnotation()
    {
        if (_mainVm?.SelectedTab is null || _mainVm.ActiveToolSubtype is null ||
            (_mainVm.ActiveToolSubtype != AnnotationSubtype.Count && _polyVertices.Count < 2) ||
            (_mainVm.ActiveToolSubtype == AnnotationSubtype.Count && _polyVertices.Count < 1))
        {
            _polyVertices.Clear();
            _previewModel = null;
            return;
        }

        var subtype = _mainVm.ActiveToolSubtype.Value;
        var model = CreateBaseModel(subtype, ComputeBounds(_polyVertices));
        model.VerticesPdf = [.. _polyVertices];

        if (subtype is AnnotationSubtype.Distance or AnnotationSubtype.Perimeter or AnnotationSubtype.Area or AnnotationSubtype.Count)
        {
            var calibration = _mainVm.GetPageMeasurementCalibration(_pageVm?.PageIndex ?? model.PageIndex);
            switch (subtype)
            {
                case AnnotationSubtype.Distance:
                    model.MeasurementValue = MeasurementCalculator.ConvertPdfPointsToWorld(
                        MeasurementCalculator.Distance(_polyVertices), calibration);
                    model.Contents = MeasurementCalculator.Format(model.MeasurementValue,
                        calibration?.Unit ?? model.MeasurementUnit, calibration?.Precision ?? model.MeasurementPrecision);
                    break;
                case AnnotationSubtype.Perimeter:
                    model.MeasurementValue = MeasurementCalculator.ConvertPdfPointsToWorld(
                        MeasurementCalculator.Distance([.. _polyVertices, _polyVertices[0]]), calibration);
                    model.Contents = MeasurementCalculator.Format(model.MeasurementValue,
                        calibration?.Unit ?? model.MeasurementUnit, calibration?.Precision ?? model.MeasurementPrecision);
                    break;
                case AnnotationSubtype.Area:
                    model.MeasurementValue = MeasurementCalculator.ConvertPdfAreaToWorld(
                        MeasurementCalculator.ClosedArea(_polyVertices), calibration);
                    model.MeasurementUnit = calibration?.Unit ?? model.MeasurementUnit;
                    model.Contents = MeasurementCalculator.Format(model.MeasurementValue,
                        model.MeasurementUnit, calibration?.Precision ?? model.MeasurementPrecision) + "²";
                    break;
                case AnnotationSubtype.Count:
                    model.MeasurementValue = _polyVertices.Count;
                    model.Contents = _polyVertices.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    break;
            }
        }

        if (subtype == AnnotationSubtype.CloudPlus)
        {
            var dlg = new TextInputDialog("Cloud+ Comment", "Enter callout text:", "Verify detail") { Owner = Application.Current?.MainWindow };
            if (dlg.ShowDialog() == true) model.Contents = dlg.ResultText;
        }

        _polyVertices.Clear();
        _previewModel = null;
        _mainVm.SelectedTab.AddAnnotation(model);
        _mainVm.SetCursorToolCommand.Execute("Select");
        Redraw();
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (_mainVm?.SelectedTab is null || _pageVm is null) return;
        if (e.Data.GetData(typeof(ToolChestPresetModel)) is not ToolChestPresetModel preset) return;

        var pos = e.GetPosition(this);
        var pdfPt = ScreenToPdf(pos);
        var activeLayer = _mainVm.SelectedTab.ActiveMarkupLayer;
        var model = new AnnotationModel
        {
            PageIndex = _pageVm.PageIndex,
            Subtype = preset.Subtype,
            BoundsPdf = new PdfRect(pdfPt.X - 50, pdfPt.Y - 20, 100, 40),
            Style = preset.Style.Clone(),
            Subject = preset.Subject,
            Contents = preset.DefaultContents,
            LayerId = activeLayer?.Id,
            LayerName = activeLayer?.Name ?? string.Empty,
            IsVisible = activeLayer?.IsVisible ?? true
        };
        if (model.Subtype is AnnotationSubtype.Line or AnnotationSubtype.Arrow)
            model.VerticesPdf = [new PdfPoint(pdfPt.X - 50, pdfPt.Y), new PdfPoint(pdfPt.X + 50, pdfPt.Y)];

        _mainVm.SelectedTab.AddAnnotation(model);
        Redraw();
    }

    private AnnotationModel CreateBaseModel(AnnotationSubtype subtype, PdfRect bounds)
    {
        var preset = _mainVm!.ActivePreset;
        var activeLayer = _mainVm.SelectedTab?.ActiveMarkupLayer;
        return new AnnotationModel
        {
            PageIndex = _pageVm!.PageIndex,
            Subtype = subtype,
            BoundsPdf = bounds,
            Style = _mainVm.ActiveStyle.Clone(),
            Subject = preset?.Subject ?? subtype.ToString(),
            Contents = preset?.DefaultContents ?? string.Empty,
            LayerId = activeLayer?.Id,
            LayerName = activeLayer?.Name ?? string.Empty,
            IsVisible = activeLayer?.IsVisible ?? true
        };
    }

    private AnnotationItemViewModel? HitTest(PdfPoint pt)
    {
        if (_mainVm?.SelectedTab is null || _pageVm is null) return null;
        var scale = Math.Max(0.1, (_mainVm.SelectedTab.ZoomPercent / 100.0) * PdfCoordinateTransform.PointsToDip);
        var pdfTolerance = 6.0 / scale; // Consistent 6 DIP screen hit tolerance across all zoom levels
        return _mainVm.SelectedTab.Annotations
            .Where(a => a.PageIndex == _pageVm.PageIndex && a.IsVisible)
            .Reverse()
            .FirstOrDefault(a => a.Model.BoundsPdf.Contains(pt, tolerance: pdfTolerance));
    }

    private int HitTestHandle(Point screenPos, AnnotationModel m)
    {
        if (_mainVm?.SelectedTab is null || _pageVm is null) return -1;
        var (sx, sy, sw, sh) = PdfCoordinateTransform.PdfRectToScreen(m.BoundsPdf, _pageVm.Info.WidthPoints, _pageVm.Info.HeightPoints, _mainVm.SelectedTab.ZoomPercent, _mainVm.SelectedTab.RotationDegrees);
        var pts = new Point[]
        {
            new(sx, sy), new(sx + sw / 2, sy), new(sx + sw, sy),
            new(sx, sy + sh / 2), new(sx + sw, sy + sh / 2),
            new(sx, sy + sh), new(sx + sw / 2, sy + sh), new(sx + sw, sy + sh)
        };
        for (var i = 0; i < pts.Length; i++)
        {
            if (Math.Abs(screenPos.X - pts[i].X) <= 6 && Math.Abs(screenPos.Y - pts[i].Y) <= 6)
                return i;
        }
        return -1;
    }

    private bool IsRotationHandleHit(Point screenPos, AnnotationModel m)
    {
        if (_mainVm?.SelectedTab is null || _pageVm is null) return false;
        var (sx, sy, sw, _) = PdfCoordinateTransform.PdfRectToScreen(m.BoundsPdf, _pageVm.Info.WidthPoints, _pageVm.Info.HeightPoints, _mainVm.SelectedTab.ZoomPercent, _mainVm.SelectedTab.RotationDegrees);
        var rotX = sx + sw / 2;
        var rotY = sy - 18;
        return Math.Abs(screenPos.X - rotX) <= 7 && Math.Abs(screenPos.Y - rotY) <= 7;
    }

    private PdfPoint ScreenToPdf(Point pos)
    {
        var tab = _mainVm!.SelectedTab!;
        return PdfCoordinateTransform.ScreenToPdf(pos.X, pos.Y, _pageVm!.Info.WidthPoints, _pageVm.Info.HeightPoints, tab.ZoomPercent, tab.RotationDegrees);
    }

    private static PdfRect ComputeBounds(IReadOnlyList<PdfPoint> pts)
    {
        var minX = pts.Min(p => p.X);
        var maxX = pts.Max(p => p.X);
        var minY = pts.Min(p => p.Y);
        var maxY = pts.Max(p => p.Y);
        return new PdfRect(minX, minY, Math.Max(10, maxX - minX), Math.Max(10, maxY - minY));
    }
}
