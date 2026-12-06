using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private int _canvasGrip = -1;
    private Rect _canvasPreview = Rect.Empty;
    private Brush? _canvasBackgroundPreview;
    public event Action? CanvasResizeStarting;
    public event Action<Vector>? CanvasResized;
    public Point CanvasHandle(int grip) => Grip(new Rect(0, 0, Width, Height), grip);
    internal int HitCanvasHandle(Point point)
    {
        if (Tool != EditorTool.CanvasResize || Image == null) return -1;
        for (int i = 0; i < 8; i++) if ((point - CanvasHandle(i)).Length <= 8 / Math.Max(0.05, Zoom)) return i;
        return -1;
    }
    internal bool BeginCanvasInteraction(Point point, bool capture = true)
    {
        int grip = HitCanvasHandle(point); if (grip < 0) return false;
        _canvasGrip = grip; _canvasPreview = new Rect(0, 0, Width, Height);
        if (capture) { Focus(); CaptureMouse(); } InvalidateVisual(); return true;
    }
    internal void UpdateCanvasInteraction(Point point)
    {
        if (_canvasGrip < 0 || Image == null) return;
        double left = 0, top = 0, right = Image.PixelWidth, bottom = Image.PixelHeight;
        if (_canvasGrip is 0 or 6 or 7) left = Math.Min(right - 1, Math.Max(right - 24000, point.X));
        if (_canvasGrip is 2 or 3 or 4) right = Math.Max(left + 1, Math.Min(left + 24000, point.X));
        if (_canvasGrip is 0 or 1 or 2) top = Math.Min(bottom - 1, Math.Max(bottom - 24000, point.Y));
        if (_canvasGrip is 4 or 5 or 6) bottom = Math.Max(top + 1, Math.Min(top + 24000, point.Y));
        _canvasPreview = new Rect(new Point(left, top), new Point(right, bottom)); InvalidateVisual();
    }
    internal void CompleteCanvasInteraction()
    {
        if (_canvasGrip < 0) return;
        Rect rectangle = _canvasPreview; _canvasGrip = -1; _canvasPreview = Rect.Empty; ReleasePointer();
        int left = (int)Math.Floor(rectangle.Left), top = (int)Math.Floor(rectangle.Top);
        int width = Math.Max(1, (int)Math.Ceiling(rectangle.Right) - left), height = Math.Max(1, (int)Math.Ceiling(rectangle.Bottom) - top);
        if ((long)width * height > 90_000_000) { InvalidateVisual(); return; }
        ResizeCanvas(width, height, -left, -top);
    }
    private void DrawCanvasOverlay(DrawingContext dc, double line)
    {
        if (Tool != EditorTool.CanvasResize) return;
        Rect rectangle = _canvasPreview.IsEmpty ? new Rect(0, 0, Width, Height) : _canvasPreview;
        if (_canvasGrip >= 0)
        {
            dc.DrawRectangle(null, new Pen(Brushes.White, 2 * line), rectangle);
            dc.DrawRectangle(null, new Pen(HandleStroke, line) { DashStyle = DashStyles.Dash }, rectangle);
        }
        for (int i = 0; i < 8; i++) DrawTransformPoint(dc, Grip(rectangle, i), line);
    }
    internal void PreviewCanvasBackground(string? colour)
    {
        _canvasBackgroundPreview = colour == null ? null : Brush(colour);
        ResetEffectPass();
        InvalidateVisual();
    }

    private Annotation? ScreenshotLayer => _objects.FirstOrDefault(a => a is { Tool: EditorTool.Image, IsScreenshotLayer: true });

    private Rect ScreenshotContentBounds(Annotation layer)
    {
        Rect target = PrimitiveBounds(layer);
        if (layer.ImagePng is not byte[] bytes) return target;
        var bitmap = GetLayerBitmap(bytes);
        var visible = bitmap.VisiblePixels;
        if (visible.IsEmpty) return target;
        double sx = target.Width / bitmap.Source.PixelWidth, sy = target.Height / bitmap.Source.PixelHeight;
        return new Rect(target.X + visible.X * sx, target.Y + visible.Y * sy, visible.Width * sx, visible.Height * sy);
    }

    private static Annotation? CreateScreenshotLayer(BitmapSource image)
    {
        var bounds = ImageOperations.VisiblePixelBounds(image);
        if (bounds.IsEmpty) return null;
        var content = bounds.Width == image.PixelWidth && bounds.Height == image.PixelHeight ? image : new CroppedBitmap(image, bounds);
        return new Annotation
        {
            Tool = EditorTool.Image, IsScreenshotLayer = true,
            X = bounds.X, Y = bounds.Y, EndX = bounds.X + bounds.Width, EndY = bounds.Y + bounds.Height,
            ImagePng = AnnotationAssets.Encode(content)
        };
    }

    internal bool SelectScreenshotLayer()
    {
        if (Image == null) return false;
        if (ScreenshotLayer is { } screenshot)
        {
            Select(screenshot);
            return true;
        }
        if (CanvasColor != null)
        {
            var image = _objects.LastOrDefault(a => a.Tool == EditorTool.Image);
            if (image == null) return false;
            Select(image);
            return true;
        }

        var layer = CreateScreenshotLayer(Image);
        if (layer == null) return false;
        var background = ImageOperations.Render(Image.PixelWidth, Image.PixelHeight, _ => { });
        Remember();
        Image = background;
        _objects.Insert(0, layer);
        Selected = layer;
        Changed();
        SelectionChanged?.Invoke();
        return true;
    }

    public void ResizeCanvas(int width, int height, int offsetX = 0, int offsetY = 0, string? colour = null)
    {
        FinishInlineText(true);
        if (Image == null) return;
        ImageOperations.ValidateSize(width, height);
        string background = colour ?? CanvasColor ?? "#00000000";
        if (width == Image.PixelWidth && height == Image.PixelHeight && offsetX == 0 && offsetY == 0 && (colour == null || background == (CanvasColor ?? "#00000000"))) return;
        var brush = Brush(background); var original = Image;
        // Keep a coloured canvas behind the screenshot so it cannot become part of the image layer.
        bool separateBackground = CanvasColor != null || brush.Color.A != 0;
        var layer = separateBackground && CanvasColor == null && ScreenshotLayer == null ? CreateScreenshotLayer(original) : null;
        var canvas = ImageOperations.Render(width, height, dc =>
        {
            dc.DrawRectangle(brush, null, new Rect(0, 0, width, height));
            if (!separateBackground) dc.DrawImage(original, new Rect(offsetX, offsetY, original.PixelWidth, original.PixelHeight));
        });
        CanvasResizeStarting?.Invoke(); Remember(); Image = canvas;
        if (separateBackground) CanvasColor = background;
        if (layer != null) _objects.Insert(0, layer);
        foreach (var annotation in _objects) annotation.Move(offsetX, offsetY);
        Width = width; Height = height; _obscured.Clear(); InvalidateSelectionFrame(); Changed(); SelectionChanged?.Invoke();
        CanvasResized?.Invoke(new Vector(offsetX, offsetY));
    }
}
