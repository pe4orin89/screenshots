using SkiaSharp;
using Screenshots.Mac.Core;
namespace Screenshots.Mac;

public static class RenderEngine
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
    public static byte[] Jpeg(Document d){using var s=Create(d);Draw(s,d);using var f=Create(d);f.Canvas.Clear(SKColors.White);using var i=s.Snapshot();f.Canvas.DrawImage(i,0,0);using var o=f.Snapshot();using var data=o.Encode(SKEncodedImageFormat.Jpeg,92);return data.ToArray();}
    private static void DrawBase(SKCanvas c,Document d){c.Clear(Color(d.CanvasColor));if(d.ImagePng is byte[] png){using var b=SKBitmap.Decode(png);if(b!=null)c.DrawBitmap(b,0,0);}}
    public static void Draw(SKSurface surface,Document d,Guid? exclude=null)
    {
        var c=surface.Canvas;DrawBase(c,d);
        foreach(var m in d.Objects){
            if(m.Tool is Tool.Pixelate or Tool.Blur or Tool.Magnify){Effect(surface,m);continue;}
            c.Save();
            if(m.Transform is Affine t)c.SetMatrix(new SKMatrix{ScaleX=(float)t.M11,SkewX=(float)t.M21,TransX=(float)t.OffsetX,SkewY=(float)t.M12,ScaleY=(float)t.M22,TransY=(float)t.OffsetY,Persp2=1});
            var b=m.Bounds();if(m.Angle!=0)c.RotateDegrees((float)m.Angle,(float)(b.X+b.Width/2),(float)(b.Y+b.Height/2));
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
            case Tool.Arrow:using(var path=Arrow(m)){using var a=new SKPaint{Color=line.Color,IsAntialias=true};if(m.ArrowRoundness>0)a.PathEffect=SKPathEffect.CreateCorner((float)Math.Min(8,m.Thickness*.45));c.DrawPath(path,a);}break;
            case Tool.Pen:using(var path=new SKPath()){if(m.Points.Count>0){path.MoveTo(P(m.Points[0]));foreach(var p in m.Points.Skip(1))path.LineTo(P(p));c.DrawPath(path,line);}}break;
            case Tool.Highlight:fill.Color=line.Color.WithAlpha(90);c.DrawRect(box,fill);break;
            case Tool.Text:if(fill.Color.Alpha>0)c.DrawRect(box,fill);if(!hideText)DrawText(c,m,box,false);break;
            case Tool.Step:{float r=(float)Math.Max(14,m.FontSize*.7);fill.Color=Color(m.StepColorsSeparated?m.Fill:m.Color);c.DrawCircle((float)m.X,(float)m.Y,r,fill);using var type=SKTypeface.FromFamilyName(m.FontFamily,SKFontStyle.Bold);using var text=new SKPaint{Typeface=type,TextSize=r*1.1f,Color=m.StepColorsSeparated?line.Color:SKColors.White,IsAntialias=true};var bounds=new SKRect();string value=m.Number.ToString();text.MeasureText(value,ref bounds);float scale=Math.Min(1,Math.Min(r*1.55f/bounds.Width,r*1.45f/bounds.Height));text.TextSize*=scale;text.MeasureText(value,ref bounds);c.DrawText(value,(float)m.X-bounds.MidX,(float)m.Y-bounds.MidY,text);break;}
            case Tool.Image:if(m.ImagePng is byte[] png){using var bitmap=SKBitmap.Decode(png);using var paint=new SKPaint{IsAntialias=true,FilterQuality=SKFilterQuality.High,BlendMode=m.ReplacesUnderlay?SKBlendMode.Src:SKBlendMode.SrcOver};if(bitmap!=null)c.DrawBitmap(bitmap,box,paint);}break;
            case Tool.Spotlight:using(var shade=new SKPaint{Color=new SKColor(0,0,0,165)}){c.Save();c.ClipRect(box,SKClipOperation.Difference);c.DrawRect(new SKRect(0,0,d.Width,d.Height),shade);c.Restore();}c.DrawRect(box,line);break;
            case Tool.ProcessConnector:{var a=d.Objects.FirstOrDefault(x=>x.Id==m.SourceBlockId);var b=d.Objects.FirstOrDefault(x=>x.Id==m.TargetBlockId);if(a!=null&&b!=null){var edge=m.Clone();var ab=a.Bounds();var bb=b.Bounds();edge.X=ab.X+ab.Width;edge.Y=ab.Y+ab.Height/2;edge.EndX=bb.X;edge.EndY=bb.Y+bb.Height/2;using var path=Arrow(edge);using var brush=new SKPaint{Color=line.Color,IsAntialias=true};c.DrawPath(path,brush);}}break;
        }
    }
    private static void DrawText(SKCanvas c,Mark m,SKRect box,bool centered)
    {
        using var type=SKTypeface.FromFamilyName(m.FontFamily,new SKFontStyle(m.Bold?SKFontStyleWeight.Bold:SKFontStyleWeight.Normal,SKFontStyleWidth.Normal,m.Italic?SKFontStyleSlant.Italic:SKFontStyleSlant.Upright));
        using var text=new SKPaint{Typeface=type,TextSize=(float)Math.Clamp(m.FontSize,6,600),Color=Color(m.Color),IsAntialias=true};
        if(m.TextBlurRadius>0)text.MaskFilter=SKMaskFilter.CreateBlur(SKBlurStyle.Normal,(float)m.TextBlurRadius);
        var lines=m.Text.Replace("\r","").Split('\n');float height=text.FontSpacing;float top=centered?box.MidY-lines.Length*height/2:box.Top;
        using var outline=new SKPaint{Typeface=type,TextSize=text.TextSize,IsAntialias=true,Style=SKPaintStyle.Stroke,StrokeWidth=(float)Math.Clamp(m.TextOutlineWidth,0.25,12),StrokeJoin=SKStrokeJoin.Round,Color=Color(m.TextOutlineColor)};
        for(int i=0;i<lines.Length;i++){float x=centered?box.MidX-text.MeasureText(lines[i])/2:box.Left;float y=top-text.FontMetrics.Ascent+i*height;if(m.TextOutline)c.DrawText(lines[i],x,y,outline);c.DrawText(lines[i],x,y,text);}
    }
    private static void Effect(SKSurface surface,Mark m)
    {
        var c=surface.Canvas;var r=R(m.Bounds());if(r.Width<1||r.Height<1)return;c.Flush();using var image=surface.Snapshot();
        c.Save();c.ClipRect(r);
        if(m.Tool==Tool.Blur){using var paint=new SKPaint{ImageFilter=SKImageFilter.CreateBlur((float)Math.Clamp(m.BlurRadius,1,100),(float)Math.Clamp(m.BlurRadius,1,100)),BlendMode=SKBlendMode.Src};c.DrawImage(image,0,0,paint);}
        else if(m.Tool==Tool.Pixelate){int w=Math.Max(1,(int)(r.Width/Math.Max(2,m.PixelSize))),h=Math.Max(1,(int)(r.Height/Math.Max(2,m.PixelSize)));using var small=new SKBitmap(w,h,SKColorType.Bgra8888,SKAlphaType.Premul);using(var down=new SKCanvas(small)){using var smooth=new SKPaint{FilterQuality=SKFilterQuality.Low};down.DrawImage(image,r,new SKRect(0,0,w,h),smooth);}using var nearest=new SKPaint{FilterQuality=SKFilterQuality.None,BlendMode=SKBlendMode.Src};c.DrawBitmap(small,r,nearest);}
        else {float zoom=(float)Math.Clamp(m.Magnification,1,8);var source=new SKRect(r.MidX-r.Width/zoom/2,r.MidY-r.Height/zoom/2,r.MidX+r.Width/zoom/2,r.MidY+r.Height/zoom/2);using var paint=new SKPaint{FilterQuality=SKFilterQuality.High,BlendMode=SKBlendMode.Src};c.DrawImage(image,source,r,paint);}
        c.Restore();
    }
    private static SKPath Arrow(Mark m)
    {
        Pt start=new(m.X,m.Y),end=new(m.EndX,m.EndY),delta=end-start;
        Pt c1=m.ArrowControl1??(start+delta*(1.0/3)+new Pt(-delta.Y,delta.X)*m.ArrowCurve),c2=m.ArrowControl2??(start+delta*(2.0/3)+new Pt(-delta.Y,delta.X)*m.ArrowCurve);
        var pts=new List<Pt>();for(int i=0;i<=64;i++){double t=i/64.0,u=1-t;pts.Add(start*(u*u*u)+c1*(3*u*u*t)+c2*(3*u*t*t)+end*(t*t*t));}
        double total=0;var distances=new List<double>{0};for(int i=1;i<pts.Count;i++){total+=(pts[i]-pts[i-1]).Length;distances.Add(total);}var path=new SKPath();if(total<.1)return path;
        double head=Math.Min(total*.27,Math.Max(14,m.Thickness*3.4)),body=total-head;int last=distances.FindIndex(d=>d>=body);last=Math.Max(1,last);Pt neck=pts[last-1]+(pts[last]-pts[last-1])*((body-distances[last-1])/Math.Max(.001,distances[last]-distances[last-1]));
        var bodyPoints=pts.Take(last).Append(neck).ToList();var left=new List<Pt>();var right=new List<Pt>();
        Pt forward=end-neck;forward=forward*(1/Math.Max(.001,forward.Length));Pt hn=new(-forward.Y,forward.X);double tail=Math.Max(1.25,m.Thickness*.28);
        for(int i=0;i<bodyPoints.Count;i++){Pt t=bodyPoints[Math.Min(i+1,bodyPoints.Count-1)]-bodyPoints[Math.Max(0,i-1)];if(t.Length<.001)t=delta;t=t*(1/Math.Max(.001,t.Length));Pt n=new(-t.Y,t.X);double k=i/(double)Math.Max(1,bodyPoints.Count-1),width=tail+(Math.Min(head*.48,m.Thickness*1.7)-tail)*k*k*(3-2*k);left.Add(bodyPoints[i]+n*(width/2));right.Add(bodyPoints[i]-n*(width/2));}
        var polygon=left.Concat(new[]{neck+hn*(head*.5),end,neck-hn*(head*.5)}).Concat(right.AsEnumerable().Reverse()).ToArray();path.MoveTo(P(polygon[0]));foreach(var p in polygon.Skip(1))path.LineTo(P(p));path.Close();return path;
    }
    public static byte[] Crop(Document d,Box b){using var s=Create(d);Draw(s,d);int x=Math.Clamp((int)b.X,0,d.Width-1),y=Math.Clamp((int)b.Y,0,d.Height-1),w=Math.Clamp((int)b.Width,1,d.Width-x),h=Math.Clamp((int)b.Height,1,d.Height-y);using var image=s.Snapshot();using var subset=image.Subset(new SKRectI(x,y,x+w,y+h));using var data=subset.Encode(SKEncodedImageFormat.Png,100);return data.ToArray();}
}
