using System;
using System.Windows;
using System.Windows.Controls;
using Screenshots.Controls;

namespace Screenshots;

public partial class MainWindow
{
    private ZoomViewportController? _viewport;
    private bool _viewportChanging;
    private Size _viewportImageSize;
    private ZoomViewportController ImageViewport => _viewport ??= new ZoomViewportController(CanvasScroll, CanvasStage, CanvasFrame, Surface);
    private void ZoomAround(double zoom, Point? documentAnchor = null, Point? viewportAnchor = null)
    {
        _zoom = Math.Clamp(zoom, 0.05, 8); Surface.Zoom = _zoom;
        _viewportChanging = true;
        try
        {
            if (Surface.Image != null) { ImageViewport.ZoomTo(_zoom, documentAnchor, viewportAnchor); _viewportImageSize = new Size(Surface.Width, Surface.Height); }
            else { ImageViewport.Reset(); _viewportImageSize = default; }
        }
        finally { _viewportChanging = false; }
        Surface.InvalidateVisual();
        PositionToolIsland();
        UpdateZoomCaption();
        UpdateDocumentDisplay(); RememberViewport();
    }
    private string ZoomCaption => Surface.Image == null ? "—" : (_zoom * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "%";
    private void UpdateZoomCaption()
    {
        bool sync = _sync;
        _sync = true;
        ZoomCombo.Text = ZoomCaption;
        _sync = sync;
    }
    private void RememberViewport()
    {
        if (_changingTab || _viewportChanging || _workspace.Active == null || Surface.Image == null || CanvasScroll.ViewportWidth <= 0) return;
        _workspace.Active.Zoom = _zoom; _workspace.Active.Fit = _fit; _workspace.Active.ViewCenter = ImageViewport.Center; QueueWorkspaceSave();
    }
    private void CanvasScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (!_viewportChanging) PositionToolIsland();
        RememberViewport();
    }
    private void PositionToolIsland()
    {
        if (ToolIslandOffset == null || CanvasFrame == null || CanvasScroll == null) return;
        if (Surface?.Image == null || CanvasFrame.Visibility != Visibility.Visible || ToolIslandRow.Visibility != Visibility.Visible)
        {
            ToolIslandOffset.X = ToolIslandOffset.Y = 0;
            return;
        }
        var viewport = ImageViewport.Viewport;
        var viewTopLeft = viewport.TranslatePoint(new Point(), Workspace);
        var imageTopLeft = CanvasFrame.TranslatePoint(new Point(), Workspace);
        double left = Math.Max(viewTopLeft.X, imageTopLeft.X);
        double right = Math.Min(viewTopLeft.X + viewport.ActualWidth, imageTopLeft.X + CanvasFrame.ActualWidth);
        ToolIslandOffset.X = right > left ? (left + right - Workspace.ActualWidth) / 2 : 0;
        double islandClearance = ToolIslandRow.Margin.Top + ToolIslandRow.ActualHeight + ToolIslandRow.Margin.Bottom;
        ToolIslandOffset.Y = Math.Max(0, imageTopLeft.Y - viewTopLeft.Y - islandClearance);
    }
}
