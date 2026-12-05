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
}
public sealed class Affine
{
    public double M11 {get;set;}=1; public double M12 {get;set;} public double M21 {get;set;} public double M22 {get;set;}=1; public double OffsetX {get;set;} public double OffsetY {get;set;}
}
public sealed class Mark
{
    public Guid Id {get;set;}=Guid.NewGuid(); public Tool Tool {get;set;}
    public double X {get;set;} public double Y {get;set;} public double EndX {get;set;} public double EndY {get;set;}
    public string Color {get;set;}="#FFEA6474"; public string Fill {get;set;}="#00000000"; public string? ConnectorColor {get;set;}
    public double Thickness {get;set;}=2; public string Text {get;set;}="Text"; public string FontFamily {get;set;}="Helvetica"; public double FontSize {get;set;}=28;
    public bool Bold {get;set;} public bool Italic {get;set;} public bool TextOutline {get;set;} public string TextOutlineColor {get;set;}="#FF000000"; public double TextOutlineWidth {get;set;}=1; public double TextBlurRadius {get;set;}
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
    public Pt BlockPort(int port)
    {
        var box = Bounds();
        return port switch
        {
            0 => new(box.X, box.Y + box.Height / 2),
            1 => new(box.X + box.Width / 2, box.Y),
            3 => new(box.X + box.Width / 2, box.Y + box.Height),
            _ => new(box.X + box.Width, box.Y + box.Height / 2)
        };
    }

    public void Move(double dx,double dy)
    {
        if(Tool==Tool.ProcessConnector)return;
        if(Transform!=null){Transform.OffsetX+=dx;Transform.OffsetY+=dy;return;}
        X+=dx;Y+=dy;EndX+=dx;EndY+=dy;Points=Points.Select(p=>p+new Pt(dx,dy)).ToList();
        if(ArrowControl1 is Pt a)ArrowControl1=a+new Pt(dx,dy);if(ArrowControl2 is Pt b)ArrowControl2=b+new Pt(dx,dy);
    }
}
public sealed class Document
{
    public Guid Id {get;set;}=Guid.NewGuid(); public string Title {get;set;}="Canvas"; public int Width {get;set;}=1280; public int Height {get;set;}=720;
    public string? CanvasColor {get;set;}="#FFFFFFFF"; public byte[]? ImagePng {get;set;} public List<Mark> Objects {get;set;}=new(); public string? SavedPath {get;set;}
    [JsonIgnore] public Guid? SelectedId {get;set;}
    [JsonIgnore] public Mark? Selected=>Objects.FirstOrDefault(m=>m.Id==SelectedId);
    [JsonIgnore] private readonly Stack<State> undo=new(),redo=new();
    private sealed record State(int Width,int Height,string? Color,byte[]? Image,List<Mark> Objects,Guid? Selection);
    private State Snapshot()=>new(Width,Height,CanvasColor,ImagePng?.ToArray(),Objects.Select(m=>m.Clone()).ToList(),SelectedId);
    private void Restore(State s){Width=s.Width;Height=s.Height;CanvasColor=s.Color;ImagePng=s.Image;Objects=s.Objects.Select(m=>m.Clone()).ToList();SelectedId=s.Selection;}
    public Mark ResolveArrow(Mark arrow)
    {
        if (arrow.Tool != Tool.Arrow || arrow.SourceBlockId is not Guid sourceId) return arrow;
        var source = Objects.Find(mark => mark.Id == sourceId && mark.Tool == Tool.Step);
        if (source == null) return arrow;

        var target = arrow.TargetBlockId is Guid targetId
            ? Objects.Find(mark => mark.Id == targetId && mark.Tool == Tool.Step)
            : null;
        var center = new Pt(source.X, source.Y);
        var end = target == null ? new Pt(arrow.EndX, arrow.EndY) : new Pt(target.X, target.Y);
        var direction = end - center;
        double length = direction.Length;
        if (length == 0) return arrow;

        var resolved = arrow.Clone();
        var unit = direction * (1 / length);
        var start = center + unit * Math.Min(source.Bounds().Width / 2, length);
        if (target != null) end -= unit * Math.Min(target.Bounds().Width / 2, Math.Max(0, length - (start - center).Length));
        resolved.X = start.X; resolved.Y = start.Y;
        resolved.EndX = end.X; resolved.EndY = end.Y;
        return resolved;
    }

    public void Remember(){undo.Push(Snapshot());redo.Clear();while(undo.Count>50){var keep=undo.Take(50).Reverse().ToArray();undo.Clear();foreach(var s in keep)undo.Push(s);}}
    public void Undo(){if(undo.Count==0)return;redo.Push(Snapshot());Restore(undo.Pop());}
    public void Redo(){if(redo.Count==0)return;undo.Push(Snapshot());Restore(redo.Pop());}
    public bool CanUndo=>undo.Count>0;
    public void Delete(){if(SelectedId is not Guid id)return;Remember();Objects.RemoveAll(m=>m.Id==id||m.SourceBlockId==id||m.TargetBlockId==id);SelectedId=null;}
    public void Duplicate(){if(Selected is not Mark m)return;Remember();var copy=m.Clone();copy.Id=Guid.NewGuid();copy.Move(20,20);Objects.Add(copy);SelectedId=copy.Id;}
    public static void ValidateSize(int width,int height){if(width<1||height<1||width>16000||height>16000||(long)width*height>80_000_000)throw new InvalidDataException("Canvas size is outside supported limits.");}
}
public static class ShotFile
{
    private sealed class Metadata {public string ImageFile{get;set;}="image.png";public string? CanvasColor{get;set;} public List<Mark> Objects{get;set;}=new();}
    public static void Save(string path,Document doc,byte[] background)
    {
        string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var z=ZipFile.Open(temp,ZipArchiveMode.Create)){
                using(var f=z.CreateEntry("image.png",CompressionLevel.NoCompression).Open())f.Write(background);
                var marks=doc.Objects.Select(m=>doc.ResolveArrow(m).Clone()).ToList();
                foreach(var m in marks)if(m.ImagePng is byte[] png){m.ImageAsset=m.Id.ToString("N")+".png";using var f=z.CreateEntry("assets/"+m.ImageAsset,CompressionLevel.NoCompression).Open();f.Write(png);}
                using var json=z.CreateEntry("document.json").Open();JsonSerializer.Serialize(json,new Metadata{CanvasColor=doc.CanvasColor,Objects=marks});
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
        return new(){Title=Path.GetFileName(path),Width=dimensions.Width,Height=dimensions.Height,CanvasColor=m.CanvasColor,ImagePng=image,Objects=m.Objects,SavedPath=path};
    }
}
public static class Language
{
    public static string Resolve(string? preferred,string? saved=null){string? p=saved??preferred;string code=(p??"").Split('-','_')[0].ToLowerInvariant();return code is "en" or "ru" or "es" or "fr" or "de"?code:"en";}
}
