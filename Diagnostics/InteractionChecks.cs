using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class InteractionChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Resize dialog keeps Apply and Cancel visible in a short window and with larger text", () =>
        {
            var dialog = new ResizeDialog(1843, 1117);
            try
            {
                var content = (FrameworkElement)dialog.Content;
                foreach (var (width, height, font) in new[] { (480, 405, 13), (400, 230, 13), (480, 290, 19) })
                {
                    dialog.FontSize = font; Layout(content, width, height);
                    var apply = Find<Button>(content, b => b.Name == "ResizeApplyButton")!;
                    var cancel = Find<Button>(content, b => b.Name == "ResizeCancelButton")!;
                    Require(apply != null && cancel != null && apply.IsDefault && cancel.IsCancel, "Dialog completion or cancellation buttons missing");
                    foreach (var button in new[] { apply!, cancel! })
                    {
                        var bounds = button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize));
                        Require(button.ActualHeight >= 28 && bounds.Bottom <= height && bounds.Right <= width && bounds.Top >= 0, "Resize footer clipped: " + bounds);
                    }
                    if (height == 405) SaveVisual(content, width, height, Path.Combine(root, "resize-dialog-preview.png"));
                }
            }
            finally { dialog.Close(); }
        });
        check("Zoom keeps the pointer anchor within the image and scroll stops at the canvas edges", () =>
        {
            var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(1600, 1000));
            var frame = new Border { BorderThickness = new Thickness(1), Child = surface };
            var stage = new Canvas { Width = 1, Height = 1 }; stage.Children.Add(frame);
            var viewer = new ScrollViewer { Content = stage, CanContentScroll = false };
            var host = new Grid(); host.Children.Add(viewer);
            var window = new Window { Content = host };
            try
            {
                Layout(host, 720, 500); var controller = new ZoomViewportController(viewer, stage, frame, surface);
                foreach (var (initial, zoom, x, y, vx, vy) in new[] { (0.25, 0.6, 120.0, 80.0, 32.0, 48.0), (0.6, 1.5, 150.0, 170.0, 650.0, 430.0), (1.5, 0.15, 780.0, 420.0, 90.0, 415.0), (0.15, 4.0, 1580.0, 980.0, 625.0, 45.0), (4.0, 1.0, 30.0, 30.0, 400.0, 300.0) })
                {
                    var point = new Point(x, y);
                    controller.ZoomTo(initial, point, new Point(vx, vy));
                    Point pointer = surface.TranslatePoint(point, controller.Viewport);
                    controller.ZoomTo(zoom, point, pointer);
                    Point after = surface.TranslatePoint(point, controller.Viewport);
                    Point unscrolled = new(Canvas.GetLeft(frame) + 1 + point.X * zoom, Canvas.GetTop(frame) + 1 + point.Y * zoom);
                    double maxX = Math.Max(0, frame.ActualWidth - controller.Viewport.ActualWidth);
                    double maxY = Math.Max(0, frame.ActualHeight - controller.Viewport.ActualHeight);
                    var expected = new Point(unscrolled.X - Math.Clamp(unscrolled.X - pointer.X, 0, maxX),
                        unscrolled.Y - Math.Clamp(unscrolled.Y - pointer.Y, 0, maxY));
                    Require((after - expected).Length < 1, $"Cursor anchoring overshot the canvas: {initial}→{zoom}: {expected}→{after}");
                    Require(double.IsFinite(controller.Center.X) && double.IsFinite(controller.Center.Y), "Invalid viewport centre");
                }
                var offCentre = new Point(1370, 850); controller.ZoomTo(2, offCentre);
                Require((controller.Center - offCentre).Length < 0.75, "Per-tab viewport centre was not restored");
                foreach (double zoom in new[] { .15, .48, 1.5, 4.0 })
                {
                    controller.ZoomTo(zoom);
                    var viewport = controller.Viewport;
                    controller.PanTo(-1e6, -1e6);
                    var first = frame.TranslatePoint(new Point(), viewport);
                    controller.PanTo(1e6, 1e6);
                    var last = frame.TranslatePoint(new Point(frame.ActualWidth, frame.ActualHeight), viewport);
                    double left = Math.Max(0, (viewport.ActualWidth - frame.ActualWidth) / 2);
                    double top = Math.Max(0, (viewport.ActualHeight - frame.ActualHeight) / 2);
                    Require((first - new Point(left, top)).Length < 1 && (last - new Point(viewport.ActualWidth - left, viewport.ActualHeight - top)).Length < 1,
                        $"Panning reached outside the canvas at {zoom * 100}%: {first}→{last}");
                    Require(Math.Abs(viewer.ScrollableWidth - Math.Max(0, frame.ActualWidth - viewport.ActualWidth)) <= 1 &&
                        Math.Abs(viewer.ScrollableHeight - Math.Max(0, frame.ActualHeight - viewport.ActualHeight)) <= 1,
                        "Scroll extent includes empty padding");
                }
            }
            finally { window.Close(); }
        });


    }
    private static void Layout(FrameworkElement element, double width, double height)
    { element.Measure(new Size(width, height)); element.Arrange(new Rect(0, 0, width, height)); element.UpdateLayout(); }
    private static T? Find<T>(DependencyObject parent, Func<T, bool> match) where T : DependencyObject
    {
        if (parent is T value && match(value)) return value;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        { var result = Find(VisualTreeHelper.GetChild(parent, i), match); if (result != null) return result; }
        return null;
    }
    private static void SaveVisual(Visual visual, int width, int height, string path)
    { var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual); bitmap.Freeze(); Storage.SaveImage(bitmap, path); }
}
