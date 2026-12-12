using SkiaSharp;
using Screenshots.Mac.Core;
namespace Screenshots.Mac;

public static partial class RenderEngine
{
    public static SKColor Color(string? hex)
    {
        if(string.IsNullOrWhiteSpace(hex))return SKColors.Transparent;
        string s=hex.TrimStart('#');try{
            if(s.Length==8)return new SKColor(Convert.ToByte(s.Substring(2,2),16),Convert.ToByte(s.Substring(4,2),16),Convert.ToByte(s.Substring(6,2),16),Convert.ToByte(s.Substring(0,2),16));
            if(s.Length==6)return new SKColor(Convert.ToByte(s[..2],16),Convert.ToByte(s.Substring(2,2),16),Convert.ToByte(s.Substring(4,2),16));
        }catch{}return SKColors.Transparent;
    }
    public static (int Width,int Height) ImageSize(byte[] data){using var b=SKBitmap.Decode(data)??throw new InvalidDataException("The image cannot be decoded.");return(b.Width,b.Height);}
    private static SKRect R(Box b)=>new((float)b.X,(float)b.Y,(float)(b.X+b.Width),(float)(b.Y+b.Height));
    private static SKPoint P(Pt p)=>new((float)p.X,(float)p.Y);
    public static SKSurface Create(Document d)=>SKSurface.Create(new SKImageInfo(d.Width,d.Height,SKColorType.Bgra8888,SKAlphaType.Premul))??throw new InvalidOperationException("Cannot allocate the canvas.");
    public static byte[] Background(Document d){using var s=Create(d);s.Canvas.Clear(SKColors.Transparent);if(d.ImagePng is byte[] png){using var b=SKBitmap.Decode(png);if(b!=null)s.Canvas.DrawBitmap(b,0,0);}using var i=s.Snapshot();using var data=i.Encode(SKEncodedImageFormat.Png,100);return data.ToArray();}
    public static byte[] Png(Document d){using var s=Create(d);Draw(s,d);using var i=s.Snapshot();using var data=i.Encode(SKEncodedImageFormat.Png,100);return data.ToArray();}
    public static byte[] Jpeg(Document d, int quality = 92){using var s=Create(d);Draw(s,d);using var f=Create(d);f.Canvas.Clear(SKColors.White);using var i=s.Snapshot();f.Canvas.DrawImage(i,0,0);using var o=f.Snapshot();using var data=o.Encode(SKEncodedImageFormat.Jpeg, Math.Clamp(quality, 1, 100));return data.ToArray();}
    private static void DrawBase(SKCanvas c,Document d){c.Clear(Color(d.CanvasColor));if(d.ImagePng is byte[] png){using var b=SKBitmap.Decode(png);if(b!=null)c.DrawBitmap(b,0,0);}}
    public static void Draw(SKSurface surface,Document d,Guid? exclude=null,Mark? preview=null)
    {
        var c=surface.Canvas;DrawBase(c,d);
        foreach(var mark in preview == null ? d.Objects : d.Objects.Append(preview)){
            var m = d.ResolveArrow(mark);
            if(m.Tool is Tool.Pixelate or Tool.Blur or Tool.Magnify){Effect(surface,m);continue;}
            if (m.Tool == Tool.Spotlight)
            {
                using var shade = new SKPaint { Color = new SKColor(0, 0, 0, 165) };
                using var aperture = WorldFrame(m);
                c.Save(); c.ClipPath(aperture, SKClipOperation.Difference);
                c.DrawRect(new SKRect(0, 0, d.Width, d.Height), shade); c.Restore();
            }
            c.Save();
            if(m.Transform is Affine t)c.SetMatrix(new SKMatrix{ScaleX=(float)t.M11,SkewX=(float)t.M21,TransX=(float)t.OffsetX,SkewY=(float)t.M12,ScaleY=(float)t.M22,TransY=(float)t.OffsetY,Persp2=1});
            var b=m.Bounds();if(m.Angle!=0)c.RotateDegrees((float)m.Angle,(float)(b.X+b.Width/2),(float)(b.Y+b.Height/2));
            if (m.Shadow is { Enabled: true } shadow && ShadowSettings.Supports(m.Tool))
                DrawShadow(c, d, m, shadow.Normalized());
            DrawMark(c,d,m,m.Id==exclude);c.Restore();
        }
        c.Flush();
    }
    private static void DrawMark(SKCanvas c,Document d,Mark m,bool hideText=false)
    {
        using var line=new SKPaint{Color=Color(m.Color),IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeWidth=(float)Math.Clamp(m.Thickness,1,80),StrokeCap=SKStrokeCap.Round,StrokeJoin=SKStrokeJoin.Round};
        using var fill=new SKPaint{Color=Color(m.Fill),IsAntialias=true};var box=R(m.Bounds());
        switch(m.Tool){
            case Tool.Rectangle:if(fill.Color.Alpha>0)c.DrawRect(box,fill);c.DrawRect(box,line);break;
            case Tool.Ellipse:if(fill.Color.Alpha>0)c.DrawOval(box,fill);c.DrawOval(box,line);break;
            case Tool.ProcessBlock:c.DrawRoundRect(box,14,14,fill);c.DrawRoundRect(box,14,14,line);if(!hideText)DrawText(c,m,box,true);break;
            case Tool.Line:c.DrawLine((float)m.X,(float)m.Y,(float)m.EndX,(float)m.EndY,line);break;
            case Tool.Arrow when m.SourceBlockId != null:
                line.StrokeWidth = Math.Min(line.StrokeWidth, 3);
                DrawConnector(c, line, new[] { new Pt(m.X, m.Y), new Pt(m.EndX, m.EndY) });
                break;
            case Tool.Arrow: DrawArrow(c, m, line); break;
            case Tool.Pen:using(var path=new SKPath()){if(m.Points.Count>0){path.MoveTo(P(m.Points[0]));foreach(var p in m.Points.Skip(1))path.LineTo(P(p));c.DrawPath(path,line);}}break;
            case Tool.Highlight:
                fill.Color = line.Color.WithAlpha((byte)Math.Round(line.Color.Alpha * (90d / 255)));
                c.DrawRect(box, fill);
                if (m.HighlightOutline)
                {
                    line.Color = Color(m.TextOutlineColor);
                    line.StrokeWidth = (float)Math.Clamp(m.TextOutlineWidth, .25, 12);
                    c.DrawRect(box, line);
                }
                break;
            case Tool.Text:if(fill.Color.Alpha>0)c.DrawRect(box,fill);if(!hideText)DrawText(c,m,box,false);break;
            case Tool.Step: DrawStep(c, m, fill, line.Color); break;
            case Tool.Image:if(m.ImagePng is byte[] png){using var bitmap=SKBitmap.Decode(png);using var paint=new SKPaint{IsAntialias=true,FilterQuality=SKFilterQuality.High,BlendMode=m.ReplacesUnderlay?SKBlendMode.Src:SKBlendMode.SrcOver};if(bitmap!=null)c.DrawBitmap(bitmap,box,paint);}break;
            case Tool.Spotlight:c.DrawRect(box,line);break;
            case Tool.ProcessConnector:
                var source = d.Objects.Find(mark => mark.Id == m.SourceBlockId);
                var target = d.Objects.Find(mark => mark.Id == m.TargetBlockId);
                if (source != null && target != null)
                    DrawConnector(c, line, BlockConnection.Route(source, m.SourcePort, target, m.TargetPort), filledHead: true);
                break;
        }
    }
    private static void DrawConnector(SKCanvas canvas, SKPaint stroke, IReadOnlyList<Pt> points, bool filledHead = false)
    {
        if (points.Count < 2) return;
        Pt end = points[^1];
        int lead = points.Count - 2;
        Pt delta = end - points[lead];
        double length = delta.Length;
        if (length < 1) return;
        Pt direction = delta * (1 / length);
        Pt normal = new(-direction.Y, direction.X);
        // The route can contain several collinear points before the target port.
        for (int i = lead - 1; i >= 0; i--)
        {
            Pt segment = end - points[i];
            double along = segment.X * direction.X + segment.Y * direction.Y;
            double across = segment.X * normal.X + segment.Y * normal.Y;
            if (Math.Abs(across) > .01 || along <= length) break;
            length = along;
        }
        double head = Math.Min(Math.Max(9, stroke.StrokeWidth * 1.3), length * .4);
        Pt basePoint = end - direction * head;
        Pt wing = normal * Math.Max(head * .5, stroke.StrokeWidth * .45);
        using var shaft = new SKPath();
        shaft.MoveTo(P(points[0]));
        for (int i = 1; i < points.Count - 1; i++)
        {
            var corner = points[i];
            var incoming = points[i - 1] - corner;
            var outgoing = points[i + 1] - corner;
            double radius = Math.Min(10, Math.Min(incoming.Length, outgoing.Length) / 2);
            if (radius <= .001) continue;
            shaft.LineTo(P(corner + incoming * (radius / incoming.Length)));
            shaft.QuadTo(P(corner), P(corner + outgoing * (radius / outgoing.Length)));
        }
        shaft.LineTo(P(end));
        canvas.DrawPath(shaft, stroke);
        using var tip = new SKPath();
        tip.MoveTo(P(basePoint + wing));
        tip.LineTo(P(end));
        tip.LineTo(P(basePoint - wing));
        if (filledHead)
        {
            tip.Close();
            using var fill = new SKPaint { Color = stroke.Color, IsAntialias = true };
            canvas.DrawPath(tip, fill);
        }
        else canvas.DrawPath(tip, stroke);
    }

    private static SKPaint? TextOutlinePaint(Mark mark, SKPaint text)
    {
        if (!mark.TextOutline) return null;
        var outline = text.Clone();
        outline.Color = Color(mark.TextOutlineColor);
        outline.Style = SKPaintStyle.Stroke;
        outline.StrokeWidth = (float)Math.Clamp(mark.TextOutlineWidth, .25, 12);
        outline.StrokeJoin = SKStrokeJoin.Round;
        return outline;
    }

    private static void DrawStep(SKCanvas canvas, Mark mark, SKPaint fill, SKColor ink)
    {
        float radius = (float)Math.Max(14, mark.FontSize * .7);
        fill.Color = Color(mark.StepColorsSeparated ? mark.Fill : mark.Color);
        canvas.DrawCircle((float)mark.X, (float)mark.Y, radius, fill);
        using var typeface = SKTypeface.FromFamilyName(mark.FontFamily, SKFontStyle.Bold);
        using var text = new SKPaint
        {
            Typeface = typeface, TextSize = radius * 1.1f,
            Color = mark.StepColorsSeparated ? ink : SKColors.White, IsAntialias = true
        };
        string value = mark.Number.ToString();
        var bounds = new SKRect();
        text.MeasureText(value, ref bounds);
        text.TextSize *= Math.Min(1, Math.Min(radius * 1.55f / bounds.Width, radius * 1.45f / bounds.Height));
        text.MeasureText(value, ref bounds);
        float x = (float)mark.X - bounds.MidX, y = (float)mark.Y - bounds.MidY;
        using var outline = TextOutlinePaint(mark, text);
        if (mark.StepOutlineEnabled ?? mark.TextOutline)
        {
            using var ring = new SKPaint
            {
                Color = Color(mark.TextOutlineColor), IsAntialias = true, Style = SKPaintStyle.Stroke,
                StrokeWidth = (float)Math.Clamp(mark.TextOutlineWidth, .25, 12)
            };
            canvas.DrawCircle((float)mark.X, (float)mark.Y, radius - ring.StrokeWidth / 2, ring);
        }
        if (outline != null) canvas.DrawText(value, x, y, outline);
        canvas.DrawText(value, x, y, text);
    }

    private static SKTypeface TextTypeface(Mark mark) => TextTypeface(mark.FontFamily, mark.Bold, mark.Italic);

    private static SKTypeface TextTypeface(string family, bool bold, bool italic) => SKTypeface.FromFamilyName(family, new SKFontStyle(
        bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal,
        italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright));

    internal static Box ProcessTextFrame(Mark mark, Box bounds)
    {
        double strokeInset = Math.Clamp(mark.Thickness, 1, 80) / 2;
        double horizontal = Math.Min(bounds.Width / 4, 10 + strokeInset);
        double vertical = Math.Min(bounds.Height / 4, 6 + strokeInset);
        return new(bounds.X + horizontal, bounds.Y + vertical, bounds.Width - 2 * horizontal, bounds.Height - 2 * vertical);
    }

    private static float FitProcessText(Mark mark, SKPaint paint, string[] lines, SKRect frame)
    {
        const float referenceSize = 64;
        paint.TextSize = referenceSize;
        float width = 0;
        foreach (string line in lines)
        {
            SKRect ink = default;
            float advance = paint.MeasureText(line, ref ink);
            width = Math.Max(width, Math.Max(advance - 2 * ink.Left, 2 * ink.Right - advance));
        }
        float effects = (float)(Math.Clamp(mark.TextBlurRadius, 0, 4) * 3 +
            (mark.TextOutline ? Math.Clamp(mark.TextOutlineWidth, .25, 12) / 2 : 0));
        float byHeight = Math.Max(.01f, frame.Height - 2 * effects) / Math.Max(1, lines.Length * paint.FontSpacing);
        float byWidth = width > 0 ? Math.Max(.01f, frame.Width - 2 * effects) / width : (float)mark.FontSize / referenceSize;
        return Math.Clamp(referenceSize * Math.Min(byWidth, byHeight), .01f, 600);
    }

    private static string[] TextLines(Mark mark) => mark.Text.Replace("\r", "").Split('\n');

    internal static (float Size, float LineHeight) TextEditorMetrics(Mark mark)
    {
        using var type = TextTypeface(mark);
        using var text = new SKPaint { Typeface = type, TextSize = (float)mark.FontSize };
        if (mark is { Tool: Tool.ProcessBlock, AutoFitText: true })
            text.TextSize = FitProcessText(mark, text, TextLines(mark), R(ProcessTextFrame(mark, mark.Bounds())));
        return (text.TextSize, text.FontSpacing);
    }

    private static void DrawText(SKCanvas canvas, Mark mark, SKRect box, bool centered)
    {
        using var type = TextTypeface(mark);
        using var text = new SKPaint { Typeface = type, TextSize = (float)Math.Clamp(mark.FontSize, 6, 600), Color = Color(mark.Color), IsAntialias = true };
        var lines = TextLines(mark);
        bool autoFit = centered && mark.AutoFitText;
        if (autoFit)
        {
            box = R(ProcessTextFrame(mark, mark.Bounds()));
            if (box.IsEmpty) return;
            text.TextSize = FitProcessText(mark, text, lines, box);
            canvas.Save();
            canvas.ClipRect(box, antialias: true);
        }
        using var softness = mark.TextBlurRadius > 0 ? SKMaskFilter.CreateBlur(SKBlurStyle.Normal, (float)Math.Min(mark.TextBlurRadius, 4)) : null;
        text.MaskFilter = softness;
        float height = text.FontSpacing;
        float baseline = (centered ? box.MidY - lines.Length * height / 2 : box.Top) - text.FontMetrics.Ascent;
        using var outline = TextOutlinePaint(mark, text);
        foreach (string line in lines)
        {
            float x = centered ? box.MidX - text.MeasureText(line) / 2 : box.Left;
            if (outline != null) canvas.DrawText(line, x, baseline, outline);
            canvas.DrawText(line, x, baseline, text);
            baseline += height;
        }
        if (autoFit) canvas.Restore();
    }
    private static void Effect(SKSurface surface,Mark m)
    {
        var c=surface.Canvas;var r=R(m.CanvasBounds());if(r.Width<1||r.Height<1)return;c.Flush();using var image=surface.Snapshot();
        c.Save();
        using var clip = m.Transform != null || m.Angle != 0 ? WorldFrame(m) : null;
        if (clip != null) c.ClipPath(clip); else c.ClipRect(r);
        if(m.Tool==Tool.Blur){using var paint=new SKPaint{ImageFilter=SKImageFilter.CreateBlur((float)Math.Clamp(m.BlurRadius,1,100),(float)Math.Clamp(m.BlurRadius,1,100)),BlendMode=SKBlendMode.Src};c.DrawImage(image,0,0,paint);}
        else if(m.Tool==Tool.Pixelate){int w=Math.Max(1,(int)(r.Width/Math.Max(2,m.PixelSize))),h=Math.Max(1,(int)(r.Height/Math.Max(2,m.PixelSize)));using var small=new SKBitmap(w,h,SKColorType.Bgra8888,SKAlphaType.Premul);using(var down=new SKCanvas(small)){using var smooth=new SKPaint{FilterQuality=SKFilterQuality.Low};down.DrawImage(image,r,new SKRect(0,0,w,h),smooth);}using var nearest=new SKPaint{FilterQuality=SKFilterQuality.None,BlendMode=SKBlendMode.Src};c.DrawBitmap(small,r,nearest);}
        else {float zoom=(float)Math.Clamp(m.Magnification,1,8);var source=new SKRect(r.MidX-r.Width/zoom/2,r.MidY-r.Height/zoom/2,r.MidX+r.Width/zoom/2,r.MidY+r.Height/zoom/2);using var paint=new SKPaint{FilterQuality=SKFilterQuality.High,BlendMode=SKBlendMode.Src};c.DrawImage(image,source,r,paint);}
        c.Restore();
    }

    private static SKPath WorldFrame(Mark mark)
    {
        var box = mark.Bounds();
        double x = box.X, y = box.Y, right = x + box.Width, bottom = y + box.Height;
        var path = new SKPath();
        path.MoveTo(P(mark.ToCanvas(new(x, y))));
        path.LineTo(P(mark.ToCanvas(new(right, y))));
        path.LineTo(P(mark.ToCanvas(new(right, bottom))));
        path.LineTo(P(mark.ToCanvas(new(x, bottom))));
        path.Close();
        return path;
    }
    internal static (Pt Start, Pt Control1, Pt Control2, Pt End) ArrowControlPoints(Mark mark)
    {
        Pt start = new(mark.X, mark.Y), end = new(mark.EndX, mark.EndY), delta = end - start;
        var bend = new Pt(-delta.Y, delta.X) * mark.ArrowCurve;
        return (start, mark.ArrowControl1 ?? start + delta * (1d / 3) + bend,
            mark.ArrowControl2 ?? start + delta * (2d / 3) + bend, end);
    }

    private static Pt ArrowPoint((Pt Start, Pt Control1, Pt Control2, Pt End) curve, double t)
    {
        double u = 1 - t;
        return curve.Start * (u * u * u) + curve.Control1 * (3 * u * u * t) +
            curve.Control2 * (3 * u * t * t) + curve.End * (t * t * t);
    }

    internal static Pt ArrowPoint(Mark mark, double position) => ArrowPoint(ArrowControlPoints(mark), position);

    private static void DrawArrow(SKCanvas canvas, Mark mark, SKPaint stroke)
    {
        using var path = Arrow(mark);
        float radius = (float)(Math.Min(14, stroke.StrokeWidth * .45) * Math.Clamp(mark.ArrowRoundness, 0, 1));
        using var corners = radius > 0 ? SKPathEffect.CreateCorner(radius) : null;
        using var paint = new SKPaint { Color = stroke.Color, IsAntialias = true, PathEffect = corners };
        canvas.DrawPath(path, paint);
    }

    private static SKPath Arrow(Mark mark)
    {
        var curve = ArrowControlPoints(mark);
        Pt end = curve.End, delta = end - curve.Start;
        var points = new List<Pt>(65) { curve.Start };
        var distances = new List<double>(65) { 0 };
        for (int i = 1; i <= 64; i++)
        {
            var point = ArrowPoint(curve, i / 64d);
            distances.Add(distances[^1] + (point - points[^1]).Length);
            points.Add(point);
        }
        var path = new SKPath();
        double total = distances[^1];
        if (total < .1) return path;

        double thickness = Math.Clamp(mark.Thickness, 1, 80);
        double head = Math.Min(total * .27, Math.Max(14, thickness * 3.4));
        double wing = Math.Max(head * .5, Math.Min(total * .25, thickness * .85));
        double body = total - head;
        int last = Math.Max(1, distances.FindIndex(distance => distance >= body));
        double segment = Math.Max(.001, distances[last] - distances[last - 1]);
        Pt neck = points[last - 1] + (points[last] - points[last - 1]) * ((body - distances[last - 1]) / segment);
        var bodyPoints = points.Take(last).Append(neck).ToList();
        var left = new List<Pt>();
        var right = new List<Pt>();
        Pt forward = end - neck;
        forward *= 1 / Math.Max(.001, forward.Length);
        Pt headNormal = new(-forward.Y, forward.X);
        double tail = Math.Min(total * .06, Math.Max(1.25, thickness * .28));
        double front = Math.Min(wing * .96, thickness * 1.7);
        for (int i = 0; i < bodyPoints.Count; i++)
        {
            Pt tangent = bodyPoints[Math.Min(i + 1, bodyPoints.Count - 1)] - bodyPoints[Math.Max(0, i - 1)];
            if (tangent.Length < .001) tangent = delta;
            tangent *= 1 / Math.Max(.001, tangent.Length);
            Pt normal = new(-tangent.Y, tangent.X);
            double progress = i / (double)(bodyPoints.Count - 1);
            double width = tail + (front - tail) * progress * progress * (3 - 2 * progress);
            left.Add(bodyPoints[i] + normal * (width / 2));
            right.Add(bodyPoints[i] - normal * (width / 2));
        }
        var polygon = left.Concat([neck + headNormal * wing, end, neck - headNormal * wing])
            .Concat(right.AsEnumerable().Reverse()).ToArray();
        path.MoveTo(P(polygon[0]));
        foreach (var point in polygon.Skip(1)) path.LineTo(P(point));
        path.Close();
        return path;
    }
    public static byte[] Crop(Document d,Box b){using var s=Create(d);Draw(s,d);int x=Math.Clamp((int)b.X,0,d.Width-1),y=Math.Clamp((int)b.Y,0,d.Height-1),w=Math.Clamp((int)b.Width,1,d.Width-x),h=Math.Clamp((int)b.Height,1,d.Height-y);using var image=s.Snapshot();using var subset=image.Subset(new SKRectI(x,y,x+w,y+h));using var data=subset.Encode(SKEncodedImageFormat.Png,100);return data.ToArray();}
}
