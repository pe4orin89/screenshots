using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;
using Screenshots.Mac.Core;
namespace Screenshots.Mac;

public sealed partial class SceneSurface:Decorator
{
    public Document Document {get;private set;}=new();
    public Tool Tool {get;set;}=Tool.Select;
    public Func<Tool,Mark> Defaults {get;set;}=t=>new Mark{Tool=t};
    public Action? Changed; public Action<double,Point>? ZoomRequested;
    public double Zoom {get;private set;}=1;
    public Box? Region {get;private set;}
    private WriteableBitmap? bitmap;private Pt down,last;private bool pressed,dragging,moving,resizing,bending;private Mark? draft;private Guid? linkSource;
    public SceneSurface(){Focusable=true;ClipToBounds=true;}
    public void SetDocument(Document document){FinishText(true);Document=document;Region=null;Rebuild();}
    public void SetZoom(double zoom){Zoom=Math.Clamp(zoom,.05,8);Width=Document.Width*Zoom;Height=Document.Height*Zoom;UpdateInlineAppearance();InvalidateMeasure();InvalidateArrange();InvalidateVisual();}
    public void Rebuild()
    {
        if(bitmap==null||bitmap.PixelSize.Width!=Document.Width||bitmap.PixelSize.Height!=Document.Height){bitmap?.Dispose();bitmap=new WriteableBitmap(new PixelSize(Document.Width,Document.Height),new Vector(96,96),PixelFormat.Bgra8888,AlphaFormat.Premul);}
        using(var pixels=bitmap.Lock())using(var surface=SKSurface.Create(new SKImageInfo(Document.Width,Document.Height,SKColorType.Bgra8888,SKAlphaType.Premul),pixels.Address,pixels.RowBytes))RenderEngine.Draw(surface,Document,editing?.Mark.Id);
        SetZoom(Zoom);InvalidateVisual();
    }
    public override void Render(DrawingContext context)
    {
        base.Render(context);if(bitmap==null)return;
        // Repeating image brush keeps large / zoomed transparent canvases cheap to draw.
        context.FillRectangle(Checker(),new Rect(0,0,Bounds.Width,Bounds.Height));
        context.DrawImage(bitmap,new Rect(0,0,bitmap.PixelSize.Width,bitmap.PixelSize.Height),new Rect(0,0,Width,Height));
        var pen=new Pen(new SolidColorBrush(Avalonia.Media.Color.Parse("#53D8CB")),1);
        Box? selection=Region??Document.Selected?.Bounds();
        if(selection is Box b){var r=new Rect(b.X*Zoom,b.Y*Zoom,Math.Max(1,b.Width*Zoom),Math.Max(1,b.Height*Zoom));context.DrawRectangle(null,pen,r);if(Document.Selected!=null){context.FillRectangle(Brushes.White,new Rect(r.Right-4,r.Bottom-4,8,8));if(Document.Selected.Tool==Tool.Arrow)context.DrawEllipse(Brushes.White,pen,new Point((r.Left+r.Right)/2,r.Top-12),4,4);}}
    }
    private Pt World(Point p)=>new(Math.Clamp(p.X/Zoom,0,Document.Width),Math.Clamp(p.Y/Zoom,0,Document.Height));
    private Mark? Hit(Pt p)=>Document.Objects.LastOrDefault(m=>m.Tool!=Tool.ProcessConnector&&m.Bounds().Contains(p,5/Zoom));
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);if(IsInlineSource(e.Source))return;if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;FinishText(true);Focus();down=last=World(e.GetPosition(this));var hit=Hit(down);
        if(e.ClickCount>=2&&hit?.Tool is Tool.Text or Tool.ProcessBlock){Document.SelectedId=hit.Id;BeginText(hit,false);InvalidateVisual();Changed?.Invoke();return;}
        if(Tool==Tool.Eyedropper)return;
        if(Tool==Tool.Text){if(hit?.Tool is Tool.Text or Tool.ProcessBlock){Document.SelectedId=hit.Id;BeginText(hit,false);}else{var m=Defaults(Tool.Text);m.X=down.X;m.Y=down.Y;m.Text="";Document.Objects.Add(m);Document.SelectedId=m.Id;BeginText(m,true);}Changed?.Invoke();return;}
        if(Tool==Tool.Step){Document.Remember();var m=Defaults(Tool.Step);m.X=down.X;m.Y=down.Y;m.Number=Document.Objects.Where(a=>a.Tool==Tool.Step).Select(a=>a.Number).DefaultIfEmpty(0).Max()+1;Document.Objects.Add(m);Document.SelectedId=m.Id;Rebuild();Changed?.Invoke();return;}
        pressed=true;dragging=false;draft=null;linkSource=Tool==Tool.ProcessConnector&&hit?.Tool==Tool.ProcessBlock?hit.Id:null;
        bool selectingArea=Tool is Tool.RegionSelect or Tool.Crop or Tool.ProcessConnector;
        var selected=Document.Selected;resizing=!selectingArea&&selected!=null&&selected.Tool is not (Tool.Text or Tool.Step or Tool.Pen)&&(down-new Pt(selected.Bounds().X+selected.Bounds().Width,selected.Bounds().Y+selected.Bounds().Height)).Length<9/Zoom;
        bending=!selectingArea&&selected?.Tool==Tool.Arrow&&(down-new Pt(selected.Bounds().X+selected.Bounds().Width/2,selected.Bounds().Y-12/Zoom)).Length<10/Zoom;
        moving=!selectingArea&&!resizing&&!bending&&hit!=null&&(Tool==Tool.Select||hit.Id==Document.SelectedId);
        if(Tool==Tool.Select)Document.SelectedId=hit?.Id;
        e.Pointer.Capture(this);InvalidateVisual();
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);if(!pressed)return;Pt point=World(e.GetPosition(this));if(!dragging&&(point-down).Length*Zoom<5)return;
        if(!dragging){dragging=true;if(Tool is not (Tool.RegionSelect or Tool.Crop)&&linkSource==null&&(Tool!=Tool.ProcessBlock||moving||resizing||bending))Document.Remember();
            if(!moving&&!resizing&&!bending&&Tool is not (Tool.Select or Tool.RegionSelect or Tool.Crop or Tool.ProcessConnector)){draft=Defaults(Tool);draft.X=down.X;draft.Y=down.Y;draft.EndX=down.X;draft.EndY=down.Y;if(Tool==Tool.Pen)draft.Points.Add(down);Document.Objects.Add(draft);Document.SelectedId=draft.Id;}
        }
        if(resizing&&Document.Selected is Mark sized){sized.EndX=point.X;sized.EndY=point.Y;}
        else if(bending&&Document.Selected is Mark arrow){Pt delta=new(arrow.EndX-arrow.X,arrow.EndY-arrow.Y);double length=Math.Max(1,delta.X*delta.X+delta.Y*delta.Y);arrow.ArrowCurve=((point.X-(arrow.X+arrow.EndX)/2)*-delta.Y+(point.Y-(arrow.Y+arrow.EndY)/2)*delta.X)/length;arrow.ArrowControl1=arrow.ArrowControl2=null;}
        else if(moving&&Document.Selected is Mark moved)moved.Move(point.X-last.X,point.Y-last.Y);
        else if(draft!=null){Pt end=point;if(e.KeyModifiers.HasFlag(KeyModifiers.Shift)&&Tool is Tool.Rectangle or Tool.Ellipse){double side=Math.Max(Math.Abs(point.X-down.X),Math.Abs(point.Y-down.Y));end=new(down.X+Math.Sign(point.X-down.X)*side,down.Y+Math.Sign(point.Y-down.Y)*side);}draft.EndX=end.X;draft.EndY=end.Y;if(Tool==Tool.Pen)draft.Points.Add(point);}
        else if(Tool is Tool.RegionSelect or Tool.Crop){Document.SelectedId=null;Region=Box.Between(down,point);}
        last=point;Rebuild();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);if(!pressed)return;Pt point=World(e.GetPosition(this));var created=draft;pressed=false;e.Pointer.Capture(null);
        if(linkSource is Guid source&&Hit(point) is Mark target&&target.Tool==Tool.ProcessBlock&&target.Id!=source){Document.Remember();var m=Defaults(Tool.ProcessConnector);m.SourceBlockId=source;m.TargetBlockId=target.Id;m.Color=Document.Objects.First(a=>a.Id==source).ConnectorColor??m.Color;Document.Objects.Insert(0,m);Document.SelectedId=m.Id;}
        else if(!dragging){Document.SelectedId=Hit(point)?.Id;Region=null;}
        if(Tool==Tool.Crop&&Region is Box crop&&crop.Width>=2&&crop.Height>=2){byte[] png=RenderEngine.Crop(Document,crop);Document.Remember();Document.ImagePng=png;Document.Width=(int)crop.Width;Document.Height=(int)crop.Height;Document.Objects.Clear();Document.CanvasColor=null;Region=null;}
        if(created?.Tool==Tool.ProcessBlock)BeginText(created,true);
        Rebuild();Changed?.Invoke();
    }
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e){if((e.KeyModifiers&(KeyModifiers.Meta|KeyModifiers.Control))!=0){ZoomRequested?.Invoke(e.Delta.Y>0?1.15:1/1.15,e.GetPosition(this));e.Handled=true;}else base.OnPointerWheelChanged(e);}
    public void ClearRegion(){Region=null;InvalidateVisual();}
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e){pressed=false;draft=null;base.OnPointerCaptureLost(e);}
    private static ImageBrush? checker;
    public bool LightCheckerboard { get; set; }
    private static ImageBrush? lightChecker;
    private ImageBrush Checker()
    {
        if(LightCheckerboard && lightChecker!=null)return lightChecker;
        if(!LightCheckerboard && checker!=null)return checker;
        var tile=new WriteableBitmap(new PixelSize(24,24),new Vector(96,96),PixelFormat.Bgra8888,AlphaFormat.Premul);
        using(var frame=tile.Lock())using(var s=SKSurface.Create(new SKImageInfo(24,24,SKColorType.Bgra8888,SKAlphaType.Premul),frame.Address,frame.RowBytes)){
            s.Canvas.Clear(LightCheckerboard ? new SKColor(243,244,246) : new SKColor(70,80,94));using var p=new SKPaint{Color=LightCheckerboard ? new SKColor(213,217,223) : new SKColor(52,61,73)};s.Canvas.DrawRect(0,0,12,12,p);s.Canvas.DrawRect(12,12,12,12,p);s.Canvas.Flush();
        }
        var brush=new ImageBrush(tile){TileMode=TileMode.Tile,DestinationRect=new RelativeRect(0,0,24,24,RelativeUnit.Absolute),Stretch=Stretch.None};
        if(LightCheckerboard)lightChecker=brush;else checker=brush;
        return brush;
    }
}
