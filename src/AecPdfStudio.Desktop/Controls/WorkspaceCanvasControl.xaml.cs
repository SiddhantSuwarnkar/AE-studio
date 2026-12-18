using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AecPdfStudio.Core.Annotations;
using AecPdfStudio.ViewModels;

namespace AecPdfStudio.Desktop.Controls;

public partial class WorkspaceCanvasControl : UserControl
{
    private MainViewModel? _vm;
    private DocumentTabViewModel? _observedTab;
    private bool _isPanning;
    private Point _panStartPoint;
    private double _panStartHOffset;
    private double _panStartVOffset;
    private bool _suppressScrollPageUpdate;

    public WorkspaceCanvasControl()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => TriggerVisiblePageRenders();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.PropertyChanged -= OnViewModelPropertyChanged;
            _vm.ScrollToPageRequested -= OnScrollToPageRequested;
            _vm.NavigateToMarkupRequested -= OnNavigateToMarkupRequested;
            _vm.ViewportSizeRequested -= OnViewportSizeRequested;
        }

        _vm = DataContext as MainViewModel;
        if (_vm is not null)
        {
            _vm.PropertyChanged += OnViewModelPropertyChanged;
            _vm.ScrollToPageRequested += OnScrollToPageRequested;
            _vm.NavigateToMarkupRequested += OnNavigateToMarkupRequested;
            _vm.ViewportSizeRequested += OnViewportSizeRequested;
            AttachSelectedTab(_vm.SelectedTab);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedTab) && _vm is not null)
        {
            AttachSelectedTab(_vm.SelectedTab);
            Dispatcher.BeginInvoke(TriggerVisiblePageRenders);
        }
        else if (e.PropertyName == nameof(MainViewModel.ActiveCursorTool) && _vm is not null)
        {
            PageScrollViewer.Cursor = _vm.ActiveCursorTool == "Pan" ? Cursors.Hand : Cursors.Arrow;
        }
    }

    private void AttachSelectedTab(DocumentTabViewModel? tab)
    {
        if (_observedTab is not null)
        {
            _observedTab.PropertyChanged -= OnTabPropertyChanged;
        }

        _observedTab = tab;
        if (_observedTab is not null)
        {
            _observedTab.PropertyChanged += OnTabPropertyChanged;
        }
    }

    private void OnTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DocumentTabViewModel.ZoomPercent) or nameof(DocumentTabViewModel.RotationDegrees) or nameof(DocumentTabViewModel.LayerRenderVersion))
        {
            Dispatcher.BeginInvoke(TriggerVisiblePageRenders);
        }
    }

    private (double Width, double Height) OnViewportSizeRequested()
        => (PageScrollViewer.ViewportWidth, PageScrollViewer.ViewportHeight);

    private void OnScrollToPageRequested(int pageIndex)
    {
        if (_observedTab is null || pageIndex < 0 || pageIndex >= _observedTab.Pages.Count) return;

        double targetY = 0;
        for (var i = 0; i < pageIndex; i++)
        {
            targetY += _observedTab.Pages[i].DisplayHeight + 14;
        }

        _suppressScrollPageUpdate = true;
        PageScrollViewer.ScrollToVerticalOffset(targetY);
        Dispatcher.BeginInvoke(() =>
        {
            _suppressScrollPageUpdate = false;
            TriggerVisiblePageRenders();
        });
    }

    private void OnNavigateToMarkupRequested(AnnotationItemViewModel item)
    {
        if (_observedTab is null || item.PageIndex < 0 || item.PageIndex >= _observedTab.Pages.Count) return;

        double pageTopY = 0;
        for (var i = 0; i < item.PageIndex; i++)
            pageTopY += _observedTab.Pages[i].DisplayHeight + 14;

        var pageVm = _observedTab.Pages[item.PageIndex];
        var (sx, sy, sw, sh) = PdfCoordinateTransform.PdfRectToScreen(
            item.Model.BoundsPdf,
            pageVm.Info.WidthPoints,
            pageVm.Info.HeightPoints,
            _observedTab.ZoomPercent,
            _observedTab.RotationDegrees);

        var targetX = Math.Max(0, sx + sw / 2.0 - PageScrollViewer.ViewportWidth / 2.0);
        var targetY = Math.Max(0, pageTopY + sy + sh / 2.0 - PageScrollViewer.ViewportHeight / 2.0);

        _suppressScrollPageUpdate = true;
        PageScrollViewer.ScrollToHorizontalOffset(targetX);
        PageScrollViewer.ScrollToVerticalOffset(targetY);
        Dispatcher.BeginInvoke(() =>
        {
            _suppressScrollPageUpdate = false;
            TriggerVisiblePageRenders();
        });
    }

    private void OnScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (_observedTab is null || _observedTab.Pages.Count == 0) return;

        if (!_suppressScrollPageUpdate && (e.VerticalChange != 0 || e.ViewportHeightChange != 0))
        {
            UpdateCurrentPageFromScroll();
        }

        TriggerVisiblePageRenders();
    }

    private void UpdateCurrentPageFromScroll()
    {
        if (_observedTab is null || _observedTab.Pages.Count == 0) return;

        var centerY = PageScrollViewer.VerticalOffset + (PageScrollViewer.ViewportHeight / 2.0);
        double y = 20;
        for (var i = 0; i < _observedTab.Pages.Count; i++)
        {
            var h = _observedTab.Pages[i].DisplayHeight + 14;
            if (centerY <= y + h || i == _observedTab.Pages.Count - 1)
            {
                if (_observedTab.CurrentPage != i + 1)
                {
                    _observedTab.CurrentPage = i + 1;
                }
                break;
            }
            y += h;
        }
    }

    private void TriggerVisiblePageRenders()
    {
        if (_observedTab is null || _observedTab.Pages.Count == 0) return;

        var dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        var viewTop = PageScrollViewer.VerticalOffset;
        var viewBottom = viewTop + Math.Max(PageScrollViewer.ViewportHeight, 600);

        double y = 20;
        int firstVisible = -1;
        int lastVisible = -1;

        for (var i = 0; i < _observedTab.Pages.Count; i++)
        {
            var pageH = _observedTab.Pages[i].DisplayHeight;
            var pageBottom = y + pageH;

            if (pageBottom >= viewTop && y <= viewBottom)
            {
                if (firstVisible < 0) firstVisible = i;
                lastVisible = i;
            }

            y = pageBottom + 14;
        }

        if (firstVisible < 0)
        {
            firstVisible = Math.Clamp(_observedTab.CurrentPage - 1, 0, _observedTab.Pages.Count - 1);
            lastVisible = firstVisible;
        }

        var start = Math.Max(0, firstVisible - 1);
        var end = Math.Min(_observedTab.Pages.Count - 1, lastVisible + 1);

        for (var i = start; i <= end; i++)
        {
            _ = _observedTab.RenderPageIfNeededAsync(i, dpi);
        }

        _observedTab.EvictDistantPageBitmaps((firstVisible + lastVisible) / 2, keepRadius: 3);
    }

    private void OnPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_vm is null || !_vm.HasOpenDocument) return;

        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            e.Handled = true;
            var factor = e.Delta > 0 ? 1.15 : (1.0 / 1.15);
            _vm.SetZoom(_vm.SelectedTab!.ZoomPercent * factor);
        }
    }

    private void OnPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (_vm is null || _vm.ActiveCursorTool != "Pan") return;

        _isPanning = true;
        _panStartPoint = e.GetPosition(PageScrollViewer);
        _panStartHOffset = PageScrollViewer.HorizontalOffset;
        _panStartVOffset = PageScrollViewer.VerticalOffset;
        PageScrollViewer.CaptureMouse();
        e.Handled = true;
    }

    private void OnPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_isPanning) return;

        var current = e.GetPosition(PageScrollViewer);
        var delta = current - _panStartPoint;
        PageScrollViewer.ScrollToHorizontalOffset(_panStartHOffset - delta.X);
        PageScrollViewer.ScrollToVerticalOffset(_panStartVOffset - delta.Y);
    }

    private void OnPreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_isPanning) return;

        _isPanning = false;
        PageScrollViewer.ReleaseMouseCapture();
        e.Handled = true;
    }
}
