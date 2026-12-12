using Screenshots.Mac.Core;
using SkiaSharp;

namespace Screenshots.Mac;

public static partial class RenderEngine
{
    private static SKRect InkBounds(Mark mark, bool includeFrame = true)
    {
        if (mark is { Tool: Tool.Arrow, SourceBlockId: null })
        {
            using var path = Arrow(mark);
            return path.Bounds;
        }

        var bounds = R(mark.Bounds());
        if (mark.Tool is Tool.Text or Tool.ProcessBlock && !mark.AutoFitText)
        {
            using var face = TextTypeface(mark);
            using var paint = new SKPaint { Typeface = face, TextSize = (float)Math.Clamp(mark.FontSize, 6, 600) };
            var lines = TextLines(mark);
            float width = lines.Max(line => paint.MeasureText(line));
            float height = lines.Length * paint.FontSpacing;
            bool centered = mark.Tool == Tool.ProcessBlock;
            var text = SKRect.Create(centered ? bounds.MidX - width / 2 : bounds.Left,
                centered ? bounds.MidY - height / 2 : bounds.Top, width, height);
            text.Inflate(paint.TextSize * .25f, paint.TextSize * .15f);
            bounds = includeFrame ? SKRect.Union(bounds, text) : text;
        }
        double stroke = mark.Tool switch
        {
            Tool.Highlight or Tool.Text or Tool.Step => 0,
            Tool.Arrow => 24,
            _ => Math.Clamp(mark.Thickness, 1, 80) / 2
        };
        double outline = mark.TextOutline || mark.HighlightOutline ? Math.Clamp(mark.TextOutlineWidth, .25, 12) / 2 : 0;
        float margin = (float)Math.Max(stroke, outline + Math.Clamp(mark.TextBlurRadius, 0, 4) * 3) + 2;
        bounds.Inflate(margin, margin);
        return bounds;
    }

    private static SKRect ShadowBounds(SKRect ink, ShadowSettings shadow)
    {
        var cast = ink;
        float margin = (float)Math.Ceiling(shadow.Spread + 2 * shadow.Blur + 2);
        cast.Inflate(margin, margin);
        cast.Offset((float)shadow.OffsetX, (float)shadow.OffsetY);
        return SKRect.Union(ink, cast);
    }

    private static void DrawShadow(SKCanvas canvas, Document document, Mark mark, ShadowSettings shadow)
    {
        var colour = Color(shadow.Color);
        if (colour.Alpha == 0) return;

        // Composite the fill, outline and lettering into a single alpha mask in object coordinates.
        float spread = (float)shadow.Spread;
        float sigma = (float)shadow.Blur / 2;
        using var expanded = spread > 0 ? SKImageFilter.CreateDilate(spread, spread) : null;
        using var filter = SKImageFilter.CreateDropShadowOnly((float)shadow.OffsetX, (float)shadow.OffsetY,
            sigma, sigma, colour, expanded);
        using var paint = new SKPaint { ImageFilter = filter };
        canvas.Save();
        canvas.ClipRect(ShadowBounds(InkBounds(mark), shadow));
        canvas.SaveLayer(paint);
        DrawMark(canvas, document, mark);
        canvas.Restore();
        canvas.Restore();
    }
}
