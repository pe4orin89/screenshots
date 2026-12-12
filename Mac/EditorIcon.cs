using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace Screenshots.Mac;

// One 24-point grid for the editor, native menus and menu bar.
internal sealed class EditorIcon : Control
{
    internal static readonly StyledProperty<IBrush?> ForegroundProperty = TextElement.ForegroundProperty.AddOwner<EditorIcon>();
    private const float IconStroke = 1.85f;
    private readonly Geometry geometry;
    private readonly bool half;
    private static readonly Dictionary<string, string> Paths = new()
    {
        ["grip"] = "M8.5,5 H9.4 M14.6,5 H15.5 M8.5,12 H9.4 M14.6,12 H15.5 M8.5,19 H9.4 M14.6,19 H15.5",
        ["erase"] = "M3,15 L12,4 Q13,3 14,4 L21,10 Q22,11 21,12 L13,21 H8 Z M7,10 L16,18 M13,21 H22",
        ["check"] = "M5,12 L10,17 20,7",
        ["styles"] = "M3,7 H6 M11,7 H21 M3,17 H13 M18,17 H21 M8.5,4.5 A2.5,2.5 0 1 1 8.49,4.5 M15.5,14.5 A2.5,2.5 0 1 1 15.49,14.5",
        ["capture"] = "M5,7 H7 L9,4 H15 L17,7 H19 Q22,7 22,10 V17 Q22,20 19,20 H5 Q2,20 2,17 V10 Q2,7 5,7 Z M12,9 A4,4 0 1 1 11.99,9",
        ["copy"] = "M10,8 H18.5 Q21,8 21,10.5 V18.5 Q21,21 18.5,21 H10 Q7.5,21 7.5,18.5 V10.5 Q7.5,8 10,8 Z M4.5,16 Q2.5,16 2.5,13.5 V5.5 Q2.5,3 5,3 H13.5 Q16,3 16,5",
        ["save"] = "M12,3 V15 M7.5,10.5 L12,15 16.5,10.5 M3.5,15.5 V18 Q3.5,21 6.5,21 H17.5 Q20.5,21 20.5,18 V15.5",
        ["open"] = "M2.5,17.5 V6.5 Q2.5,4.5 4.5,4.5 H9 L11.5,7 H18 Q20,7 20,9 V10 M3,18 L5.5,11 Q5.9,10 7,10 H20 Q22,10 21.5,12 L19.5,18 Q19,20 17,20 H5 Q2.5,20 2.5,17.5",
        ["paste"] = "M8,5 H7 Q4,5 4,8 V18 Q4,21 7,21 H17 Q20,21 20,18 V8 Q20,5 17,5 H16 M10,3 H14 Q16,3 16,5 Q16,7 14,7 H10 Q8,7 8,5 Q8,3 10,3 Z M8,12 H16 M8,16 H13",
        ["image"] = "M6,4 H18 Q21,4 21,7 V17 Q21,20 18,20 H6 Q3,20 3,17 V7 Q3,4 6,4 Z M3,16 L8,11 13,16 16,13 21,18 M15.5,7.5 A1.4,1.4 0 1 1 15.49,7.5",
        ["stitch"] = "M3,3 H21 V21 H3 Z M3,12 H21 M6,9 L9,6 12,9 M12,18 L15,15 18,18",
        ["clock"] = "M12,3 A9,9 0 1 1 11.99,3 M12,7 V12 L16,14",
        ["window"] = "M3,4 H21 V20 H3 Z M3,9 H21 M6,6.5 H7",
        ["monitor"] = "M3,4 H21 V16 H3 Z M12,16 V21 M7,21 H17",
        ["pin"] = "M8,4 H16 M9,4 V9 L6,13 V15 H18 V13 L15,9 V4 M12,15 V21",
        ["power"] = "M12,3 V11 M7,6 A8,8 0 1 0 17,6",
        ["theme"] = "M12,3 A9,9 0 1 1 11.99,3",
        ["more"] = "M5,11 A1,1 0 1 1 4.99,11 M12,11 A1,1 0 1 1 11.99,11 M19,11 A1,1 0 1 1 18.99,11",
        ["trash"] = "M4,6 H20 M9,6 V3 H15 V6 M6,6 L7,21 H17 L18,6 M10,10 V17 M14,10 V17",
        ["restore"] = "M4,10 V4 M4,10 H10 M4,10 C7,1 20,3 20,12 C20,20 10,24 5,17",
        ["undo"] = "M8.5,4.5 L3,10 8.5,15.5 M3,10 H15.5 A5,5 0 0 1 15.5,20 H13",
        ["redo"] = "M15.5,4.5 L21,10 15.5,15.5 M21,10 H8.5 A5,5 0 0 0 8.5,20 H11",
        ["fit"] = "M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M9,21 H3 V15 M8,8 H16 V16 H8 Z",
        ["properties"] = "M3,4 H21 V20 H3 Z M15,4 V20 M18,8 H19 M18,12 H19 M18,16 H19",
        ["focus"] = "M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M9,21 H3 V15",
        ["info"] = "M12,3 A9,9 0 1 1 11.99,3 M12,10 V17 M12,6 V7",
        ["close"] = "M6,6 L18,18 M18,6 L6,18",
        ["plus"] = "M5,12 H19 M12,5 V19",
        ["select"] = "M5,3 L5,20 9,15 13,21 16,19 12,13 20,13 Z",
        ["regionselect"] = "M3,8 V3 H8 M11,3 H14 M17,3 H21 V8 M21,11 V14 M21,17 V21 H16 M13,21 H10 M7,21 H3 V16 M3,13 V11",
        ["arrow"] = "M4,20 L20,4 M13,4 H20 V11",
        ["line"] = "M4,20 L20,4",
        ["rectangle"] = "M5,5 H19 Q21,5 21,7 V17 Q21,19 19,19 H5 Q3,19 3,17 V7 Q3,5 5,5 Z",
        ["processblock"] = "M6,5 H18 Q21,5 21,8 V17 Q21,20 18,20 H6 Q3,20 3,17 V8 Q3,5 6,5 M7,10 H17 M7,14 H14",
        ["ellipse"] = "M12,3 A9,9 0 1 1 11.99,3",
        ["pen"] = "M4,20 L5,15 16,4 20,8 9,19 Z M13,7 L17,11 M5,15 L9,19",
        ["highlight"] = "M4,15 L13,4 20,10 11,20 Z M3,22 H19 M7,12 L14,18",
        ["text"] = "M4.5,8 V4.5 H19.5 V8 M12,4.5 V20 M8.5,20 H15.5",
        ["pixelate"] = "M3,3 H8 V8 H3 Z M10,3 H15 V8 H10 Z M17,3 H22 V8 H17 Z M3,10 H8 V15 H3 Z M10,10 H15 V15 H10 Z M17,10 H22 V15 H17 Z M3,17 H8 V22 H3 Z M10,17 H15 V22 H10 Z M17,17 H22 V22 H17 Z",
        ["blur"] = "M4,6 C8,2 16,2 20,6 M2,10 C7,6 17,6 22,10 M2,14 C7,18 17,18 22,14 M4,18 C8,22 16,22 20,18",
        ["step"] = "M12,3 A9,9 0 1 1 11.99,3 M9,10 L12,8 V17 M9,17 H15",
        ["spotlight"] = "M3,3 H21 V21 H3 Z M8,8 H16 V16 H8 Z M3,3 L8,8 M21,21 L16,16 M21,3 L16,8 M3,21 L8,16",
        ["magnify"] = "M10,3 A7,7 0 1 1 9.99,3 M15,15 L22,22 M6,10 H14 M10,6 V14",
        ["crop"] = "M7,2 V17 H22 M2,7 H17 V22",
        ["eyedropper"] = "M4,20 L5,15 16,4 20,8 9,19 Z M13,4 L20,11 M4,20 L2,22",
        ["removestrip"] = "M4,3 H20 V8 H4 Z M4,16 H20 V21 H4 Z M2,12 H22",
        ["chevron"] = "M7,9 L12,14 17,9",
        ["connector"] = "M3,6 H8 V18 H20 M15,13 L20,18 15,23",
        ["layers"] = "M12,3 L22,8 12,13 2,8 Z M2,12 L12,17 22,12 M2,16 L12,21 22,16",
        ["ocr"] = "M3,8 V3 H8 M16,3 H21 V8 M3,16 V21 H8 M16,21 H21 V16 M8,8 H16 M12,8 V17",
        ["bold"] = "M6,4 H12 C20,4 20,12 12,12 H6 M6,12 H13 C21,12 21,21 13,21 H6 Z M6,4 V21",
        ["italic"] = "M10,4 H20 M4,21 H14 M15,4 L9,21",
        ["outline"] = "M3,21 L11,3 H13 L21,21 M7,14 H17",
        ["settings"] = "M9.5,4 L10,2.5 H14 L14.5,4 Q15,6 17,5.7 L19,5.3 21,8.7 19.6,10 Q18,12 19.6,14 L21,15.3 19,18.7 17,18.3 Q15,18 14.5,20 L14,21.5 H10 L9.5,20 Q9,18 7,18.3 L5,18.7 3,15.3 4.4,14 Q6,12 4.4,10 L3,8.7 5,5.3 7,5.7 Q9,6 9.5,4 Z M12,8.5 A3.5,3.5 0 1 1 11.99,8.5",
    };
    static EditorIcon() => AffectsRender<EditorIcon>(ForegroundProperty);
    internal EditorIcon(string kind, double size = 18)
    {
        Width = Height = size; IsHitTestVisible = false;
        half = kind == "theme";
        geometry = Geometry.Parse(PathData(kind));
    }

    private static string PathData(string kind) => Paths.GetValueOrDefault(kind, Paths["image"]);

    internal static Bitmap NativeMenuIcon(string kind)
    {
        using var data = RenderBitmap(kind, 16, SKColors.Gray);
        using var stream = data.AsStream();
        return new Bitmap(stream);
    }

    internal static WindowIcon StatusIcon()
    {
        using var data = RenderBitmap("capture", 48, SKColors.Black);
        using var stream = data.AsStream();
        return new WindowIcon(stream);
    }

    private static SKData RenderBitmap(string kind, int size, SKColor colour)
    {
        using var surface = SKSurface.Create(new SKImageInfo(size, size));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(size / 24f);
        using var path = SKPath.ParseSvgPathData(PathData(kind));
        using var stroke = new SKPaint
        {
            Color = colour, Style = SKPaintStyle.Stroke, StrokeWidth = IconStroke,
            StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, IsAntialias = true
        };
        canvas.DrawPath(path, stroke);
        using var image = surface.Snapshot();
        return image.Encode(SKEncodedImageFormat.Png, 100);
    }
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var foreground = GetValue(ForegroundProperty) ?? Brushes.Gray;
        using (context.PushTransform(Matrix.CreateScale(Bounds.Width / 24, Bounds.Height / 24)))
        {
            if (half) context.DrawGeometry(foreground, null, Geometry.Parse("M12,3 A9,9 0 0 0 12,21 Z"));
            context.DrawGeometry(null, new Pen(foreground, IconStroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), geometry);
        }
    }
}
