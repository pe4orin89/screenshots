using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
namespace Screenshots.Mac.Core;

// Enum values and property names preserve the Windows .shot document schema.
public enum Tool { Select, Arrow, Line, Rectangle, Ellipse, Pen, Highlight, Text, Pixelate, Blur, Step, Spotlight, Magnify, Crop, Eyedropper, RemoveStrip, RegionSelect, Image, ProcessBlock, ProcessConnector, CanvasResize }
public record struct Pt(double X, double Y)
{
    public static Pt operator +(Pt a, Pt b) => new(a.X+b.X,a.Y+b.Y);
    public static Pt operator -(Pt a, Pt b) => new(a.X-b.X,a.Y-b.Y);
    public static Pt operator *(Pt a,double f) => new(a.X*f,a.Y*f);
    [JsonIgnore] public double Length => Math.Sqrt(X*X+Y*Y);
}
public record struct Box(double X,double Y,double Width,double Height)
{
    public static Box Between(Pt a,Pt b)=>new(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
    public bool Contains(Pt p,double margin=0)=>p.X>=X-margin&&p.Y>=Y-margin&&p.X<=X+Width+margin&&p.Y<=Y+Height+margin;

    public Pt Center => new(X + Width / 2, Y + Height / 2);

    public Box MappedBounds(Affine transform)
    {
        Pt[] corners = [new(X, Y), new(X + Width, Y), new(X + Width, Y + Height), new(X, Y + Height)];
        var mapped = corners.Select(transform.Map).ToArray();
        return Between(new(mapped.Min(p => p.X), mapped.Min(p => p.Y)), new(mapped.Max(p => p.X), mapped.Max(p => p.Y)));
    }
}
public sealed class Affine
{
    public double M11 {get;set;}=1; public double M12 {get;set;} public double M21 {get;set;} public double M22 {get;set;}=1; public double OffsetX {get;set;} public double OffsetY {get;set;}

    public Pt Map(Pt p) => new(M11 * p.X + M21 * p.Y + OffsetX, M12 * p.X + M22 * p.Y + OffsetY);

    public bool IsValid() => double.IsFinite(M11 + M12 + M21 + M22 + OffsetX + OffsetY) &&
        Math.Abs(M11 * M22 - M21 * M12) >= 1e-12;

    public Pt Unmap(Pt p)
    {
        double determinant = M11 * M22 - M12 * M21;
        if (Math.Abs(determinant) < 1e-12) return p;
        double x = p.X - OffsetX, y = p.Y - OffsetY;
        return new((M22 * x - M21 * y) / determinant, (M11 * y - M12 * x) / determinant);
    }

    public Affine After(Affine? inner)
    {
        inner ??= new Affine();
        var offset = Map(new Pt(inner.OffsetX, inner.OffsetY));
        return new()
        {
            M11 = M11 * inner.M11 + M21 * inner.M12, M12 = M12 * inner.M11 + M22 * inner.M12,
            M21 = M11 * inner.M21 + M21 * inner.M22, M22 = M12 * inner.M21 + M22 * inner.M22,
            OffsetX = offset.X, OffsetY = offset.Y
        };
    }

    public static Affine Rotate(Pt center, double degrees)
    {
        double angle = degrees * Math.PI / 180, cos = Math.Cos(angle), sin = Math.Sin(angle);
        return new()
        {
            M11 = cos, M12 = sin, M21 = -sin, M22 = cos,
            OffsetX = center.X - cos * center.X + sin * center.Y,
            OffsetY = center.Y - sin * center.X - cos * center.Y
        };
    }
}
public sealed class Mark
{
    public Guid Id {get;set;}=Guid.NewGuid(); public Tool Tool {get;set;}
    public double X {get;set;} public double Y {get;set;} public double EndX {get;set;} public double EndY {get;set;}
    public string Color {get;set;}="#FFEA6474"; public string Fill {get;set;}="#00000000"; public string? ConnectorColor {get;set;}
    public double Thickness {get;set;}=2; public string Text {get;set;}="Text"; public string FontFamily {get;set;}="Helvetica"; public double FontSize {get;set;}=28;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoFitText { get; set; }
    public bool Bold {get;set;} public bool Italic {get;set;} public bool TextOutline {get;set;} public string TextOutlineColor {get;set;}="#FF000000"; public double TextOutlineWidth {get;set;}=1; public double TextBlurRadius {get;set;}
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HighlightOutline { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShadowSettings? Shadow { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? StepOutlineEnabled { get; set; }
    public bool StepColorsSeparated {get;set;} public int Number {get;set;}=1; public double PixelSize {get;set;}=14; public double BlurRadius {get;set;}=16; public double Magnification {get;set;}=2;
    public double Angle {get;set;} public Affine? Transform {get;set;}
    public double ArrowCurve {get;set;} public double ArrowRoundness {get;set;}=1; public Pt? ArrowControl1 {get;set;} public Pt? ArrowControl2 {get;set;}
    public List<Pt> Points {get;set;}=new(); public string? ImageAsset {get;set;} public bool ReplacesUnderlay {get;set;} public bool IsScreenshotLayer {get;set;}
    public Guid? SourceBlockId {get;set;} public Guid? TargetBlockId {get;set;} public int SourcePort {get;set;}=2; public int TargetPort {get;set;}
    [JsonIgnore] public byte[]? ImagePng {get;set;}
    public Mark Clone(){var c=JsonSerializer.Deserialize<Mark>(JsonSerializer.Serialize(this))!;c.ImagePng=ImagePng?.ToArray();return c;}
    public Box Bounds()
    {
        if(Tool==Tool.Text)return new(X,Y,Math.Max(20,Text.Split('\n').Max(s=>s.Length)*FontSize*.65),Math.Max(FontSize*1.3,Text.Split('\n').Length*FontSize*1.3));
        if(Tool==Tool.Step){double r=Math.Max(14,FontSize*.7);return new(X-r,Y-r,r*2,r*2);}
        if(Tool==Tool.Pen&&Points.Count>0){double x=Points.Min(p=>p.X),y=Points.Min(p=>p.Y);return new(x,y,Math.Max(1,Points.Max(p=>p.X)-x),Math.Max(1,Points.Max(p=>p.Y)-y));}
        return Box.Between(new(X,Y),new(EndX,EndY));
    }
    public void SetImageBounds(Box bounds)
    {
        X = bounds.X;
        Y = bounds.Y;
        EndX = bounds.X + bounds.Width;
        EndY = bounds.Y + bounds.Height;
    }

    public Pt BlockPort(int port)
    {
        var box = Bounds();
        Pt point = port switch
        {
            0 => new(box.X, box.Y + box.Height / 2),
            1 => new(box.X + box.Width / 2, box.Y),
            3 => new(box.X + box.Width / 2, box.Y + box.Height),
            _ => new(box.X + box.Width, box.Y + box.Height / 2)
        };
        return ToCanvas(point);
    }

    public Affine FullTransform()
    {
        if (Angle == 0) return Transform ?? new Affine();
        var rotation = Affine.Rotate(Bounds().Center, Angle);
        return Transform?.After(rotation) ?? rotation;
    }

    public Pt ToCanvas(Pt point)
    {
        if (Angle != 0) point = Affine.Rotate(Bounds().Center, Angle).Map(point);
        return Transform?.Map(point) ?? point;
    }
    public Pt FromCanvas(Pt point)
    {
        if (Transform != null) point = Transform.Unmap(point);
        return Angle == 0 ? point : Affine.Rotate(Bounds().Center, -Angle).Map(point);
    }
    public Box CanvasBounds()
    {
        var bounds = Bounds();
        if (Angle == 0 && Transform == null) return bounds;
        return bounds.MappedBounds(FullTransform());
    }

    public void Move(double dx,double dy)
    {
        if(Tool==Tool.ProcessConnector)return;
        if(Transform!=null){Transform.OffsetX+=dx;Transform.OffsetY+=dy;return;}
        X+=dx;Y+=dy;EndX+=dx;EndY+=dy;Points=Points.Select(p=>p+new Pt(dx,dy)).ToList();
        if(ArrowControl1 is Pt a)ArrowControl1=a+new Pt(dx,dy);if(ArrowControl2 is Pt b)ArrowControl2=b+new Pt(dx,dy);
    }
}
public sealed partial class Document
{
    public Guid Id {get;set;}=Guid.NewGuid(); public string Title {get;set;}="Canvas"; public int Width {get;set;}=1280; public int Height {get;set;}=720;
    public string? CanvasColor {get;set;}="#FFFFFFFF"; public byte[]? ImagePng {get;set;} public List<Mark> Objects {get;set;}=new(); public string? SavedPath {get;set;}
    private readonly HashSet<Guid> selected = new();
    [JsonIgnore] public Guid? SelectedId
    {
        get => selected.Count == 1 ? selected.First() : null;
        set { selected.Clear(); if (value is Guid id) selected.Add(id); }
    }
    [JsonIgnore] public Mark? Selected=>Objects.FirstOrDefault(m=>m.Id==SelectedId);
    [JsonIgnore] public Mark? ScreenshotLayer => Objects.FirstOrDefault(mark => mark.Tool == Tool.Image && mark.IsScreenshotLayer);
    [JsonIgnore] public IReadOnlySet<Guid> SelectedIds => selected;
    [JsonIgnore] public IEnumerable<Mark> SelectedObjects => Objects.Where(mark => selected.Contains(mark.Id));
    public void SelectMany(IEnumerable<Guid> ids) { var values = ids.ToArray(); selected.Clear(); selected.UnionWith(values); }
    public void ToggleSelected(Guid id) { if (!selected.Remove(id)) selected.Add(id); }
    [JsonIgnore] private readonly Stack<State> undo=new(),redo=new();
    private sealed record State(int Width,int Height,string? Color,byte[]? Image,List<Mark> Objects,Guid[] Selection);
    private State Snapshot()=>new(Width,Height,CanvasColor,ImagePng?.ToArray(),Objects.Select(m=>m.Clone()).ToList(),selected.ToArray());
    private void Restore(State s){Width=s.Width;Height=s.Height;CanvasColor=s.Color;ImagePng=s.Image;Objects=s.Objects.Select(m=>m.Clone()).ToList();SelectMany(s.Selection);}
    public Mark ResolveArrow(Mark arrow)
    {
        if (arrow.Tool != Tool.Arrow || arrow.SourceBlockId is not Guid sourceId) return arrow;
        var source = Objects.Find(mark => mark.Id == sourceId && mark.Tool == Tool.Step);
        if (source == null) return arrow;

        var target = arrow.TargetBlockId is Guid targetId
            ? Objects.Find(mark => mark.Id == targetId && mark.Tool == Tool.Step)
            : null;
        var center = source.ToCanvas(new(source.X, source.Y));
        var end = target == null ? arrow.ToCanvas(new(arrow.EndX, arrow.EndY)) : target.ToCanvas(new(target.X, target.Y));
        var direction = end - center;
        double length = direction.Length;
        if (length == 0) return arrow;

        var resolved = arrow.Clone();
        var unit = direction * (1 / length);
        static double Radius(Mark step, Pt center, Pt unit)
        {
            var local = step.FromCanvas(center + unit) - new Pt(step.X, step.Y);
            return step.Bounds().Width / (2 * Math.Max(1e-12, local.Length));
        }
        var start = center + unit * Math.Min(Radius(source, center, unit), length);
        if (target != null) end -= unit * Math.Min(Radius(target, end, unit), Math.Max(0, length - (start - center).Length));
        resolved.Transform = null; resolved.Angle = 0;
        resolved.X = start.X; resolved.Y = start.Y;
        resolved.EndX = end.X; resolved.EndY = end.Y;
        return resolved;
    }

    public void Remember(){undo.Push(Snapshot());redo.Clear();while(undo.Count>50){var keep=undo.Take(50).Reverse().ToArray();undo.Clear();foreach(var s in keep)undo.Push(s);}}
    public void Undo(){if(undo.Count==0)return;redo.Push(Snapshot());Restore(undo.Pop());}
    public void Redo(){if(redo.Count==0)return;undo.Push(Snapshot());Restore(redo.Pop());}
    public bool CanUndo=>undo.Count>0;
    [JsonIgnore] public bool CanRedo=>redo.Count>0;
    public void Delete()
    {
        if (selected.Count == 0) return;
        Remember();
        Objects.RemoveAll(m => selected.Contains(m.Id) || AttachedToSelection(m.SourceBlockId) || AttachedToSelection(m.TargetBlockId));
        selected.Clear();
    }
    private bool AttachedToSelection(Guid? id) => id is Guid value && selected.Contains(value);

    public void Duplicate()
    {
        var originals = Objects.Where(m => selected.Contains(m.Id) ||
            AttachedToSelection(m.SourceBlockId) && AttachedToSelection(m.TargetBlockId)).ToArray();
        if (originals.Length == 0) return;
        Remember();
        var duplicates = originals.ToDictionary(mark => mark.Id, _ => Guid.NewGuid());
        foreach (var original in originals)
        {
            var copy = original.Clone();
            copy.Id = duplicates[original.Id];
            copy.IsScreenshotLayer = false;
            if (copy.SourceBlockId is Guid source && duplicates.TryGetValue(source, out var copiedSource)) copy.SourceBlockId = copiedSource;
            if (copy.TargetBlockId is Guid target && duplicates.TryGetValue(target, out var copiedTarget)) copy.TargetBlockId = copiedTarget;
            copy.Move(20, 20);
            Objects.Add(copy);
        }
        SelectMany(selected.Where(duplicates.ContainsKey).Select(id => duplicates[id]));
    }
    public static void ValidateSize(int width,int height){if(width<1||height<1||width>16000||height>16000||(long)width*height>80_000_000)throw new InvalidDataException("Canvas size is outside supported limits.");}
}
public static class ShotFile
{
    private sealed class Metadata
    {
        public string ImageFile { get; set; } = "image.png";
        public string? CanvasColor { get; set; }
        public bool? HasBaseRaster { get; set; }
        public List<Mark> Objects { get; set; } = new();
    }
    public static void Save(string path,Document doc,byte[] background)
    {
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var z=ZipFile.Open(temp,ZipArchiveMode.Create)){
                using(var f=z.CreateEntry("image.png",CompressionLevel.NoCompression).Open())f.Write(background);
                var marks=doc.Objects.Select(m=>doc.ResolveArrow(m).Clone()).ToList();
                foreach(var m in marks)if(m.ImagePng is byte[] png){m.ImageAsset=m.Id.ToString("N")+".png";using var f=z.CreateEntry("assets/"+m.ImageAsset,CompressionLevel.NoCompression).Open();f.Write(png);}
                using var json=z.CreateEntry("document.json").Open();JsonSerializer.Serialize(json,new Metadata{CanvasColor=doc.CanvasColor,HasBaseRaster=doc.ImagePng!=null,Objects=marks});
            }
            File.Move(temp,path,true);
        }catch{if(File.Exists(temp))File.Delete(temp);throw;}
    }
    public static Document Load(string path,Func<byte[],(int Width,int Height)> size)
    {
        using var z=ZipFile.OpenRead(path);
        byte[] Read(string name,long max){var e=z.GetEntry(name)??throw new InvalidDataException("Missing project entry: "+name);if(e.Length>max)throw new InvalidDataException("Project entry is too large.");using var i=e.Open();using var o=new MemoryStream();i.CopyTo(o);return o.ToArray();}
        byte[] image=Read("image.png",320_000_000);var dimensions=size(image);Document.ValidateSize(dimensions.Width,dimensions.Height);
        var m=JsonSerializer.Deserialize<Metadata>(Read("document.json",20_000_000))??throw new InvalidDataException("Invalid project data.");
        if(m.Objects.Count>10000)throw new InvalidDataException("Too many objects.");
        foreach(var mark in m.Objects){if(mark.Points.Count>500_000)throw new InvalidDataException("Too many drawing points.");if(mark.ImageAsset is string asset){if(Path.GetFileName(asset)!=asset||asset.Contains('\\')||asset.Contains('/'))throw new InvalidDataException("Invalid image asset name.");mark.ImagePng=Read("assets/"+asset,320_000_000);}}
        return new(){Title=Path.GetFileName(path),Width=dimensions.Width,Height=dimensions.Height,CanvasColor=m.CanvasColor,ImagePng=m.HasBaseRaster==false?null:image,Objects=m.Objects,SavedPath=path};
    }
}
public static class Language
{
    public static string Resolve(string? preferred,string? saved=null){string? p=saved??preferred;string code=(p??"").Split('-','_')[0].ToLowerInvariant();return code is "en" or "ru" or "es" or "fr" or "de"?code:"en";}
}
