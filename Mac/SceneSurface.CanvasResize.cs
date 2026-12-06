using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class SceneSurface
{
    private const int RotationGrip = 8;
    private int canvasGrip = -1;
    private bool transformScreenshot;
    private Pt gripOffset;
    private Box? canvasPreview;
    private Affine resizeTransform = new();
    private Box resizeOriginal;
    private double resizeStartAngle;
    private double resizeTurn;
    private Point lastResizePoint;
    private byte[]? measuredScreenshot;
    private RenderEngine.ScreenshotContent screenshotContent;
    private Mark? screenshotDraft;
    private Box CanvasBounds => new(0, 0, Document.Width, Document.Height);
    private Mark? ScreenshotLayer => Document.ScreenshotLayer;
    private byte[]? ScreenshotPixels => ScreenshotLayer?.ImagePng ?? Document.ImagePng;
    public bool HasScreenshot => ScreenshotPixels != null;

    private (Box Bounds, Affine Transform) ResizeFrame()
    {
        if (!transformScreenshot || ScreenshotPixels is not byte[] image) return (CanvasBounds, new());
        if (image != measuredScreenshot)
        {
            screenshotContent = RenderEngine.GetScreenshotContent(image);
            measuredScreenshot = image;
        }

        var layer = ScreenshotLayer;
        var bounds = layer?.Bounds() ?? new Box(0, 0, screenshotContent.PixelWidth, screenshotContent.PixelHeight);
        return (screenshotContent.VisibleBounds(bounds), layer?.FullTransform() ?? new());
    }

    public void EnterResizeMode(bool transform)
    {
        CancelCanvasResize();
        Tool = Tool.CanvasResize;
        transformScreenshot = transform;
        if (transform && HasScreenshot) ResizeFrame();
        InvalidateVisual();
    }

    private static Pt Grip(Box box, int index) => index switch
    {
        0 => new(box.X, box.Y), 1 => new(box.Center.X, box.Y), 2 => new(box.X + box.Width, box.Y),
        3 => new(box.X + box.Width, box.Center.Y), 4 => new(box.X + box.Width, box.Y + box.Height),
        5 => new(box.Center.X, box.Y + box.Height), 6 => new(box.X, box.Y + box.Height),
        _ => new(box.X, box.Center.Y)
    };

    private Pt RotationPoint(Box bounds, Affine transform)
    {
        var top = transform.Map(Grip(bounds, 1));
        var outward = top - transform.Map(bounds.Center);
        if (outward.Length < .01) outward = transform.Map(new(bounds.Center.X, bounds.Y - 1)) - top;
        var offset = outward * (21 / (Zoom * Math.Max(.01, outward.Length)));
        return CanvasBounds.Contains(top + offset) ? top + offset : top - offset;
    }

    private static double Direction(Pt center, Pt point) =>
        Math.Atan2(point.Y - center.Y, point.X - center.X) * 180 / Math.PI;

    private static double Turn(double angle, bool snap) => snap ? Math.Round(angle / 15) * 15 : angle;

    private void DrawCanvasResize(DrawingContext context)
    {
        if (Tool != Tool.CanvasResize || transformScreenshot && !HasScreenshot) return;
        var (bounds, transform) = ResizeFrame();
        bounds = canvasPreview ?? screenshotDraft?.Bounds() ?? bounds;
        transform = screenshotDraft?.Transform ?? transform;
        for (int i = 0; i < 8; i++)
            Dot(context, ViewPoint(transform.Map(Grip(bounds, i))), 4);
        if (transformScreenshot) DrawRotationGrip(context, bounds, transform);
    }

    private void DrawRotationGrip(DrawingContext context, Box bounds, Affine transform)
    {
        var rotation = ViewPoint(RotationPoint(bounds, transform));
        context.DrawLine(SelectionWhite, ViewPoint(transform.Map(Grip(bounds, 1))), rotation);
        Dot(context, rotation, 4);
    }

    private Pt CanvasPoint(Point view) => new(view.X / Zoom, view.Y / Zoom);

    private void BeginCanvasResize(PointerPressedEventArgs e)
    {
        if (transformScreenshot && !HasScreenshot) return;
        var pointer = CanvasPoint(e.GetPosition(this));
        (resizeOriginal, resizeTransform) = ResizeFrame();
        double nearest = 10 / Zoom;
        for (int i = 0; i <= (transformScreenshot ? RotationGrip : 7); i++)
        {
            var handle = i == RotationGrip ? RotationPoint(resizeOriginal, resizeTransform) :
                resizeTransform.Map(Grip(resizeOriginal, i));
            double distance = (pointer - handle).Length;
            if (distance >= nearest) continue;
            nearest = distance;
            canvasGrip = i;
        }
        if (canvasGrip >= 0)
        {
            resizeStartAngle = Direction(resizeTransform.Map(resizeOriginal.Center), pointer);
            resizeTurn = 0;
            lastResizePoint = e.GetPosition(this);
            if (canvasGrip != RotationGrip)
                gripOffset = resizeTransform.Unmap(pointer) - Grip(resizeOriginal, canvasGrip);
            e.Pointer.Capture(this);
        }
        e.Handled = true;
    }

    private void UpdateCanvasResize(Point point, KeyModifiers modifiers)
    {
        lastResizePoint = point;
        var pointer = CanvasPoint(point);
        bool shift = modifiers.HasFlag(KeyModifiers.Shift);
        var target = resizeOriginal;
        var transform = resizeTransform;
        if (canvasGrip == RotationGrip)
        {
            var center = transform.Map(target.Center);
            resizeTurn = Turn(Direction(center, pointer) - resizeStartAngle, shift);
            if (Math.Abs(resizeTurn) < .00001 && screenshotDraft == null) return;
            transform = Affine.Rotate(center, resizeTurn).After(resizeTransform);
        }
        else
        {
            target = ResizeGeometry.Drag(resizeOriginal, canvasGrip, resizeTransform.Unmap(pointer) - gripOffset, shift);
            if (target == resizeOriginal && screenshotDraft == null && canvasPreview == null) return;
        }

        if (transformScreenshot)
        {
            screenshotDraft ??= RenderEngine.CreateScreenshotLayer(Document, screenshotContent);
            screenshotDraft.SetImageBounds(target);
            screenshotDraft.Transform = transform;
            DrawBitmap();
        }
        else canvasPreview = target;
        InvalidateVisual();
    }

    private void CompleteCanvasResize(PointerReleasedEventArgs e)
    {
        // A mouse-up without movement must commit the preview the user just saw.
        var point = e.GetPosition(this);
        if (point != lastResizePoint) UpdateCanvasResize(point, e.KeyModifiers);
        var draft = screenshotDraft;
        var bounds = canvasPreview;
        bool rotated = canvasGrip == RotationGrip && Math.Abs(Math.IEEERemainder(resizeTurn, 360)) > .00001;
        CancelCanvasResize();
        e.Pointer.Capture(null);
        try
        {
            if (draft != null && (rotated || draft.Bounds() != resizeOriginal))
                RenderEngine.TransformScreenshot(Document, draft);
            else if (bounds is Box box && box != resizeOriginal)
            {
                int left = (int)Math.Round(box.X), top = (int)Math.Round(box.Y);
                int width = (int)Math.Round(box.X + box.Width) - left;
                int height = (int)Math.Round(box.Y + box.Height) - top;
                if (!RenderEngine.ResizeCanvas(Document, width, height, -left, -top, Document.CanvasColor)) return;
            }
            else return;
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
        if (screenshotDraft != null)
        {
            screenshotDraft = null;
            DrawBitmap();
        }
        InvalidateVisual();
    }
}
