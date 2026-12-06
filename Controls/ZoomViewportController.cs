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
    public Point Offset => PixelAligned(Viewport is IScrollInfo info ? new Point(info.HorizontalOffset, info.VerticalOffset) : new Point(_viewer.HorizontalOffset, _viewer.VerticalOffset));
    private Point PixelAligned(Point value)
    {
        var dpi = VisualTreeHelper.GetDpi(Viewport);
        return new Point(Math.Round(value.X * dpi.DpiScaleX) / dpi.DpiScaleX, Math.Round(value.Y * dpi.DpiScaleY) / dpi.DpiScaleY);
    }
    public void PanTo(double horizontalOffset, double verticalOffset)
    {
        var offset = PixelAligned(new Point(horizontalOffset, verticalOffset));
        if (Viewport is IScrollInfo info) { info.SetHorizontalOffset(offset.X); info.SetVerticalOffset(offset.Y); }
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
        double imageWidth = Math.Max(1, _surface.Width * scale), imageHeight = Math.Max(1, _surface.Height * scale);
        double width = Math.Max(1, _viewer.ActualWidth), height = Math.Max(1, _viewer.ActualHeight);
        double frameWidth = imageWidth + _frame.BorderThickness.Left + _frame.BorderThickness.Right;
        double frameHeight = imageHeight + _frame.BorderThickness.Top + _frame.BorderThickness.Bottom;
        bool horizontal = frameWidth > width, vertical = frameHeight > height;
        if (vertical) horizontal |= frameWidth > width - SystemParameters.VerticalScrollBarWidth;
        if (horizontal) vertical |= frameHeight > height - SystemParameters.HorizontalScrollBarHeight;
        _viewer.HorizontalScrollBarVisibility = horizontal ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
        _viewer.VerticalScrollBarVisibility = vertical ? ScrollBarVisibility.Auto : ScrollBarVisibility.Hidden;
        for (int pass = 0; pass < 3; pass++)
        {
            _viewer.UpdateLayout();
            width = Math.Max(1, Viewport.ActualWidth); height = Math.Max(1, Viewport.ActualHeight);
            // A viewport of space on every side lets the cursor stay anchored even for a small image.
            Canvas.SetLeft(_frame, width); Canvas.SetTop(_frame, height);
            _stage.Width = frameWidth + width * 2;
            _stage.Height = frameHeight + height * 2;
            _viewer.UpdateLayout();
        }
        Point anchor = documentAnchor ?? new Point(_surface.Width / 2, _surface.Height / 2);
        Point target = viewportAnchor ?? new Point(width / 2, height / 2);
        double x = width + _frame.BorderThickness.Left + anchor.X * scale - target.X;
        double y = height + _frame.BorderThickness.Top + anchor.Y * scale - target.Y;
        PanTo(x, y);
    }
}
