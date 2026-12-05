using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class SceneSurface
{
    private int canvasGrip = -1;
    private Rect? canvasPreview;
    private bool transformScreenshot;
    private Point gripOffset;
    private byte[]? measuredScreenshot;
    private RenderEngine.ScreenshotContent screenshotContent;
    private Bitmap? transformedPreview;
    private Rect CanvasBounds => new(0, 0, Document.Width * Zoom, Document.Height * Zoom);
    private Mark? ScreenshotLayer => Document.Objects.FirstOrDefault(mark => mark.Tool == Tool.Image && mark.IsScreenshotLayer);
    private byte[]? ScreenshotPixels => ScreenshotLayer?.ImagePng ?? Document.ImagePng;
    public bool HasScreenshot => ScreenshotPixels != null;

    private RenderEngine.ScreenshotContent ScreenshotBounds()
    {
        var image = ScreenshotPixels!;
        if (image != measuredScreenshot)
        {
            screenshotContent = RenderEngine.GetScreenshotContent(image);
            measuredScreenshot = image;
        }
        return screenshotContent;
    }

    private Rect ResizeBounds
    {
        get
        {
            if (!transformScreenshot || !HasScreenshot) return CanvasBounds;
            var content = ScreenshotBounds();
            var layer = ScreenshotLayer?.Bounds() ?? new Box(0, 0, content.PixelWidth, content.PixelHeight);
            double scaleX = layer.Width * Zoom / content.PixelWidth, scaleY = layer.Height * Zoom / content.PixelHeight;
            var area = content.Area;
            return new Rect(layer.X * Zoom + area.Left * scaleX, layer.Y * Zoom + area.Top * scaleY,
                area.Width * scaleX, area.Height * scaleY);
        }
    }

    private void DrawTransformedScreenshot(DrawingContext context, Bitmap image)
    {
        var content = ScreenshotBounds();
        var area = content.Area;
        double scaleX = image.Size.Width / content.PixelWidth, scaleY = image.Size.Height / content.PixelHeight;
        var source = new Rect(area.Left * scaleX, area.Top * scaleY, area.Width * scaleX, area.Height * scaleY);
        context.DrawImage(image, source, canvasPreview ?? ResizeBounds);
    }

    public void EnterResizeMode(bool transform)
    {
        CancelCanvasResize();
        Tool = Tool.CanvasResize;
        transformScreenshot = transform;
        if (transform && HasScreenshot) ScreenshotBounds();
        InvalidateVisual();
    }

    private static Point Grip(Rect box, int index) => index switch
    {
        0 => box.TopLeft, 1 => new(box.Center.X, box.Top), 2 => box.TopRight,
        3 => new(box.Right, box.Center.Y), 4 => box.BottomRight,
        5 => new(box.Center.X, box.Bottom), 6 => box.BottomLeft,
        _ => new(box.Left, box.Center.Y)
    };

    private void DrawCanvasResize(DrawingContext context)
    {
        if (Tool != Tool.CanvasResize || transformScreenshot && !HasScreenshot) return;
        var box = canvasPreview ?? ResizeBounds;
        for (int i = 0; i < 8; i++)
            Dot(context, Grip(box, i), 4);
    }

    private void BeginCanvasResize(PointerPressedEventArgs e)
    {
        if (transformScreenshot && !HasScreenshot) return;
        var point = e.GetPosition(this);
        var bounds = ResizeBounds;
        for (int i = 0; i < 8; i++)
        {
            var handle = Grip(bounds, i);
            var delta = point - handle;
            if (delta.X * delta.X + delta.Y * delta.Y > 100) continue;
            canvasGrip = i;
            gripOffset = new Point(delta.X, delta.Y);
            e.Pointer.Capture(this);
            if (transformScreenshot && ScreenshotPixels is byte[] bytes)
            {
                using var stream = new MemoryStream(bytes);
                transformedPreview = new Bitmap(stream);
                Rebuild();
            }
            break;
        }
        e.Handled = true;
    }

    private void UpdateCanvasResize(Point point, KeyModifiers modifiers)
    {
        var box = ResizeBounds;
        var result = ResizeGeometry.Drag(new Box(box.X, box.Y, box.Width, box.Height), canvasGrip,
            new Pt(point.X - gripOffset.X, point.Y - gripOffset.Y), modifiers.HasFlag(KeyModifiers.Shift), Zoom);
        canvasPreview = new Rect(result.X, result.Y, result.Width, result.Height);
        InvalidateVisual();
    }

    private void CompleteCanvasResize(PointerReleasedEventArgs e)
    {
        UpdateCanvasResize(e.GetPosition(this), e.KeyModifiers);
        var box = canvasPreview!.Value;
        var oldBounds = ResizeBounds;
        CancelCanvasResize();
        e.Pointer.Capture(null);
        if (box == oldBounds) return;
        var target = new Box(box.X / Zoom, box.Y / Zoom, box.Width / Zoom, box.Height / Zoom);
        try
        {
            if (transformScreenshot) RenderEngine.TransformScreenshot(Document, target, ScreenshotBounds());
            else
            {
                int left = (int)Math.Round(target.X), top = (int)Math.Round(target.Y);
                int width = (int)Math.Round(target.X + target.Width) - left;
                int height = (int)Math.Round(target.Y + target.Height) - top;
                if (!RenderEngine.ResizeCanvas(Document, width, height, -left, -top, Document.CanvasColor)) return;
            }
        }
        catch (InvalidDataException)
        {
            ResizeRejected?.Invoke();
            return;
        }
        Region = null;
        Rebuild();
        Changed?.Invoke();
    }

    public Action? ResizeRejected;
    public event Action<Box>? RegionSelected;

    private void CancelCanvasResize()
    {
        if (canvasGrip < 0) return;
        canvasGrip = -1;
        canvasPreview = null;
        if (transformedPreview != null)
        {
            transformedPreview.Dispose();
            transformedPreview = null;
            Rebuild();
        }
        InvalidateVisual();
    }
}
