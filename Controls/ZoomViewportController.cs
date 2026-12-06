using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Screenshots.Controls;

public sealed class ZoomViewportController
{
    private readonly ScrollViewer _viewer;
    private readonly Canvas _stage;
    private readonly Border _frame;
    private readonly FrameworkElement _surface;
    public ZoomViewportController(ScrollViewer viewer, Canvas stage, Border frame, FrameworkElement surface) { _viewer = viewer; _stage = stage; _frame = frame; _surface = surface; }
    public FrameworkElement Viewport
    {
        get { _viewer.ApplyTemplate(); return _viewer.Template.FindName("PART_ScrollContentPresenter", _viewer) as FrameworkElement ?? _viewer; }
    }
    public Point Center => Viewport.TranslatePoint(new Point(Viewport.ActualWidth / 2, Viewport.ActualHeight / 2), _surface);
    public Point Offset => Viewport is IScrollInfo info ? new Point(info.HorizontalOffset, info.VerticalOffset) : new Point(_viewer.HorizontalOffset, _viewer.VerticalOffset);
    private Point PixelAligned(Point value)
    {
        var dpi = VisualTreeHelper.GetDpi(Viewport);
        return new Point(Math.Round(value.X * dpi.DpiScaleX) / dpi.DpiScaleX, Math.Round(value.Y * dpi.DpiScaleY) / dpi.DpiScaleY);
    }
    public void PanTo(double horizontalOffset, double verticalOffset)
    {
        var offset = PixelAligned(new Point(horizontalOffset, verticalOffset));
        if (Viewport is IScrollInfo info)
        {
            info.SetHorizontalOffset(Math.Clamp(offset.X, 0, Math.Max(0, info.ExtentWidth - info.ViewportWidth)));
            info.SetVerticalOffset(Math.Clamp(offset.Y, 0, Math.Max(0, info.ExtentHeight - info.ViewportHeight)));
        }
        else { _viewer.ScrollToHorizontalOffset(offset.X); _viewer.ScrollToVerticalOffset(offset.Y); }
        _viewer.UpdateLayout();
    }
    public void Reset()
    {
        _stage.Width = _stage.Height = 1; Canvas.SetLeft(_frame, 0); Canvas.SetTop(_frame, 0);
        _viewer.HorizontalScrollBarVisibility = _viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
    }
    public void ZoomTo(double scale, Point? documentAnchor = null, Point? viewportAnchor = null)
    {
        _surface.LayoutTransform = new ScaleTransform(scale, scale);
        var border = _frame.BorderThickness;
        double frameWidth = Math.Max(1, _surface.Width * scale) + border.Left + border.Right;
        double frameHeight = Math.Max(1, _surface.Height * scale) + border.Top + border.Bottom;
        var viewport = Viewport;
        // Measure the image extent first so the two automatic scrollbars are sized together.
        _stage.Width = frameWidth;
        _stage.Height = frameHeight;
        _viewer.HorizontalScrollBarVisibility = _viewer.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        _viewer.UpdateLayout();
        double width = viewport.ActualWidth, height = viewport.ActualHeight;
        var gap = PixelAligned(new Point(Math.Max(0, (width - frameWidth) / 2), Math.Max(0, (height - frameHeight) / 2)));
        _stage.Width = Math.Max(frameWidth, width);
        _stage.Height = Math.Max(frameHeight, height);
        Canvas.SetLeft(_frame, gap.X);
        Canvas.SetTop(_frame, gap.Y);
        _viewer.UpdateLayout();

        Point anchor = documentAnchor ?? new Point(_surface.Width / 2, _surface.Height / 2);
        Point target = viewportAnchor ?? new Point(width / 2, height / 2);
        PanTo(gap.X + border.Left + anchor.X * scale - target.X, gap.Y + border.Top + anchor.Y * scale - target.Y);
    }
}
