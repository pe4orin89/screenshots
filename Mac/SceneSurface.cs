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
    private Tool activeTool = Tool.Select;
    public Tool Tool
    {
        get => activeTool;
        set
        {
            if (activeTool == value) return;
            CancelCanvasResize();
            ClearGroupGesture();
            activeTool = value;
            ClipToBounds = value != Tool.CanvasResize;
            InvalidateVisual();
        }
    }
    public Func<Tool,Mark> Defaults {get;set;}=t=>new Mark{Tool=t};
    public Action? Changed; public Action<double,Point>? ZoomRequested;
    public double Zoom {get;private set;}=1;
    public Box? Region {get;private set;}
    private WriteableBitmap? bitmap;private Pt down,last;private bool pressed,dragging,moving;private Mark? draft;private Mark? linkSource, hoverBlock; private int sourcePort; private Pt linkPointer; private Mark? arrowSource;
    public SceneSurface(){Focusable=true;ClipToBounds=true;}
    public void SetDocument(Document document){FinishText(true);CancelCanvasResize();ClearGroupGesture();transformScreenshot=false;measuredScreenshot=null;markPreview=null;canvasColourPreview=null;hoverBlock=null;Document=document;Region=null;Rebuild();}
    public void SetZoom(double zoom){Zoom=Math.Clamp(zoom,.05,8);Width=Document.Width*Zoom;Height=Document.Height*Zoom;UpdateInlineAppearance();InvalidateMeasure();InvalidateArrange();InvalidateVisual();}
    public void Rebuild()
    {
        DrawBitmap();
        SetZoom(Zoom);
    }

    private void DrawBitmap()
    {
        if (bitmap == null || bitmap.PixelSize.Width != Document.Width || bitmap.PixelSize.Height != Document.Height)
        {
            bitmap?.Dispose();
            bitmap = new WriteableBitmap(new PixelSize(Document.Width, Document.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        }
        using var pixels = bitmap.Lock();
        using var surface = SKSurface.Create(new SKImageInfo(Document.Width, Document.Height, SKColorType.Bgra8888, SKAlphaType.Premul), pixels.Address, pixels.RowBytes);
        RenderEngine.Draw(surface, GetRenderDocument(), editing?.Mark.Id, arrowSource == null ? null : draft, transformedPreview != null);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);if(bitmap==null)return;
        // Repeating image brush keeps large / zoomed transparent canvases cheap to draw.
        context.FillRectangle(Checker(),new Rect(0,0,Bounds.Width,Bounds.Height));
        if (transformedPreview != null)
        {
            context.FillRectangle(new SolidColorBrush(Avalonia.Media.Color.Parse(DisplayedCanvasColour ?? "#00000000")), CanvasBounds);
            DrawTransformedScreenshot(context, transformedPreview);
        }
        context.DrawImage(bitmap,new Rect(0,0,bitmap.PixelSize.Width,bitmap.PixelSize.Height),new Rect(0,0,Width,Height));
        if (BlockPortsEnabled && (hoverBlock ?? linkSource ?? Document.Selected) is { Tool: Tool.ProcessBlock } block)
            for (int port = 0; port < 4; port++)
                Dot(context, ViewPoint(block.BlockPort(port)));
        if (linkSource != null && dragging)
        {
            var target = HitBlock(linkPointer);
            if (target == linkSource) target = null;
            int targetPort = target == null ? 0 : NearestPort(target, linkPointer);
            var points = BlockConnection.Route(linkSource, sourcePort, target, targetPort, linkPointer);
            for (int i = 1; i < points.Count; i++)
            {
                var start = ViewPoint(points[i - 1]);
                var end = ViewPoint(points[i]);
                context.DrawLine(SelectionWhite, start, end);
                context.DrawLine(SelectionDash, start, end);
            }
        }
        DrawCanvasResize(context);
        DrawObjectHandles(context);
    }
    private bool BlockPortsEnabled => Tool is Tool.Select or Tool.ProcessBlock or Tool.ProcessConnector;
    private static int NearestPort(Mark block, Pt point) => Enumerable.Range(0, 4).MinBy(port => (block.BlockPort(port) - point).Length);
    private Mark? HitBlock(Pt point) => Document.Objects.LastOrDefault(mark => mark.Tool == Tool.ProcessBlock && mark.CanvasBounds().Contains(point, 7 / Zoom));
    private Point ViewPoint(Pt point) => new(point.X * Zoom, point.Y * Zoom);

    private Pt World(Point p)=>new(Math.Clamp(p.X/Zoom,0,Document.Width),Math.Clamp(p.Y/Zoom,0,Document.Height));
    private Box BoundsOf(Mark mark) => Document.ResolveArrow(mark).CanvasBounds();
    private Mark? Hit(Pt p)=>Document.Objects.LastOrDefault(m=>(SelectableObject(m)||m.IsScreenshotLayer&&m.Id==Document.SelectedId)&&BoundsOf(m).Contains(p,5/Zoom));
    private Mark? HitStep(Pt p) => Document.Objects.LastOrDefault(mark =>
        mark.Tool == Tool.Step && (mark.FromCanvas(p) - new Pt(mark.X, mark.Y)).Length <= mark.Bounds().Width / 2 + 5 / Zoom);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);if(IsInlineSource(e.Source))return;if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;FinishText(true);Focus();down=last=World(e.GetPosition(this));var hit=Hit(down);
        if (Tool == Tool.CanvasResize) { BeginCanvasResize(e); return; }
        if(e.ClickCount>=2&&hit?.Tool is Tool.Text or Tool.ProcessBlock){Document.SelectedId=hit.Id;BeginText(hit,false);InvalidateVisual();Changed?.Invoke();return;}
        if (BeginGroupGesture(e, hit)) return;
        if(Tool==Tool.Eyedropper)return;
        if(Tool==Tool.Text){if(hit?.Tool is Tool.Text or Tool.ProcessBlock){Document.SelectedId=hit.Id;BeginText(hit,false);}else{var m=Defaults(Tool.Text);m.X=down.X;m.Y=down.Y;m.Text="";Document.Objects.Add(m);Document.SelectedId=m.Id;BeginText(m,true);}Changed?.Invoke();return;}
        if (BlockPortsEnabled && HitBlock(down) is Mark block)
        {
            int port = NearestPort(block, down);
            if (Tool == Tool.ProcessConnector || (block.BlockPort(port) - down).Length <= 7 / Zoom)
            {
                linkSource = block; sourcePort = port; linkPointer = down;
                pressed = true; dragging = false; draft = null;
                e.Pointer.Capture(this);
                return;
            }
        }
        arrowSource = Tool is Tool.Step or Tool.Arrow or Tool.ProcessConnector ? HitStep(down) : null;
        if (arrowSource != null)
        {
            pressed = true; dragging = moving = false; objectHandle = ObjectHandle.None;
            linkSource = null; draft = null;
            e.Pointer.Capture(this);
            return;
        }
        if(Tool==Tool.Step){Document.Remember();var m=Defaults(Tool.Step);m.X=down.X;m.Y=down.Y;m.Number=Document.Objects.Where(a=>a.Tool==Tool.Step).Select(a=>a.Number).DefaultIfEmpty(0).Max()+1;Document.Objects.Add(m);Document.SelectedId=m.Id;Rebuild();Changed?.Invoke();return;}
        pressed=true;dragging=false;draft=null;linkSource=null;
        bool selectingArea=Tool is Tool.RegionSelect or Tool.Crop or Tool.ProcessConnector;
        objectHandle = ObjectHandlesEnabled && Document.Selected is Mark selected
            ? HitObjectHandle(down, selected)
            : ObjectHandle.None;
        moving = !selectingArea && objectHandle == ObjectHandle.None && hit != null && (Tool == Tool.Select || hit.Id == Document.SelectedId);
        if (Tool == Tool.Select && objectHandle == ObjectHandle.None) Document.SelectedId = hit?.Id;
        e.Pointer.Capture(this);InvalidateVisual();
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (canvasGrip >= 0) { UpdateCanvasResize(e.GetPosition(this), e.KeyModifiers); return; }
        Pt point = World(e.GetPosition(this));
        if (UpdateGroupGesture(point, e.KeyModifiers)) return;
        var nextHover = BlockPortsEnabled ? HitBlock(point) : null;
        if (nextHover != hoverBlock) { hoverBlock = nextHover; InvalidateVisual(); }
        if (!pressed || !dragging && (point - down).Length * Zoom < 5) return;
        if (linkSource != null)
        {
            dragging = true;
            linkPointer = point;
            InvalidateVisual();
            return;
        }
        if (arrowSource != null)
        {
            if (!dragging)
            {
                dragging = true;
                draft = Defaults(Tool.Arrow);
                draft.SourceBlockId = arrowSource.Id;
                draft.ArrowCurve = 0;
                draft.X = arrowSource.X; draft.Y = arrowSource.Y;
            }
            UpdateStepArrow(draft!, point);
            Rebuild();
            return;
        }
        if(!dragging){dragging=true;if(Tool is not (Tool.RegionSelect or Tool.Crop)&&linkSource==null&&(Tool!=Tool.ProcessBlock||moving||objectHandle!=ObjectHandle.None))Document.Remember();
            if(!moving&&objectHandle==ObjectHandle.None&&Tool is not (Tool.Select or Tool.RegionSelect or Tool.Crop or Tool.ProcessConnector)){draft=Defaults(Tool);draft.X=down.X;draft.Y=down.Y;draft.EndX=down.X;draft.EndY=down.Y;if(Tool==Tool.Pen)draft.Points.Add(down);Document.Objects.Add(draft);Document.SelectedId=draft.Id;}
        }
        if (objectHandle != ObjectHandle.None && Document.Selected is Mark sized) MoveObjectHandle(sized, point);
        else if(moving&&Document.Selected is Mark moved)moved.Move(point.X-last.X,point.Y-last.Y);
        else if(draft!=null){Pt end=point;if(e.KeyModifiers.HasFlag(KeyModifiers.Shift)&&Tool is Tool.Rectangle or Tool.Ellipse){double side=Math.Max(Math.Abs(point.X-down.X),Math.Abs(point.Y-down.Y));end=new(down.X+Math.Sign(point.X-down.X)*side,down.Y+Math.Sign(point.Y-down.Y)*side);}draft.EndX=end.X;draft.EndY=end.Y;if(Tool==Tool.Pen)draft.Points.Add(point);}
        else if(Tool is Tool.RegionSelect or Tool.Crop){Document.SelectedId=null;Region=Box.Between(down,point);}
        last=point;Rebuild();
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);if (canvasGrip >= 0) { CompleteCanvasResize(e); return; } if(CompleteGroupGesture(e)||!pressed)return;Pt point=World(e.GetPosition(this));var created=draft;var sourceStep=arrowSource;var sourceBlock=linkSource;var releasedHandle=objectHandle;pressed=false;e.Pointer.Capture(null);
        if (sourceStep != null && created != null)
        {
            UpdateStepArrow(created, point);
            if (created.TargetBlockId != null || (sourceStep.FromCanvas(point) - new Pt(sourceStep.X, sourceStep.Y)).Length > sourceStep.Bounds().Width / 2)
            {
                Document.Remember();
                Document.Objects.Add(created);
                Document.SelectedId = created.Id;
            }
        }
        if (dragging && sourceBlock != null && HitBlock(point) is Mark target && target != sourceBlock)
        {
            Document.Remember();
            var connector = Defaults(Tool.ProcessConnector);
            connector.SourceBlockId = sourceBlock.Id; connector.TargetBlockId = target.Id;
            connector.SourcePort = sourcePort; connector.TargetPort = NearestPort(target, point);
            connector.Color = sourceBlock.ConnectorColor ?? connector.Color;
            Document.Objects.Insert(0, connector);
            Document.SelectedId = connector.Id;
        }
        else if(!dragging && releasedHandle == ObjectHandle.None){Document.SelectedId=Hit(point)?.Id;Region=null;}
        if(Tool==Tool.Crop&&Region is Box crop&&crop.Width>=2&&crop.Height>=2){byte[] png=RenderEngine.Crop(Document,crop);Document.Remember();Document.ImagePng=png;Document.Width=(int)crop.Width;Document.Height=(int)crop.Height;Document.Objects.Clear();Document.SelectedId=null;Document.CanvasColor=null;Region=null;}
        if(created?.Tool==Tool.ProcessBlock)BeginText(created,true);
        Rebuild();Changed?.Invoke();
        if (Tool == Tool.RegionSelect && dragging && Region is Box area && area.Width >= 2 && area.Height >= 2) RegionSelected?.Invoke(area);
    }
    private void UpdateStepArrow(Mark arrow, Pt point)
    {
        var target = HitStep(point);
        arrow.TargetBlockId = target?.Id != arrow.SourceBlockId ? target?.Id : null;
        arrow.EndX = point.X; arrow.EndY = point.Y;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e){if((e.KeyModifiers&(KeyModifiers.Meta|KeyModifiers.Control))!=0){ZoomRequested?.Invoke(e.Delta.Y>0?1.15:1/1.15,e.GetPosition(this));e.Handled=true;}else base.OnPointerWheelChanged(e);}
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        hoverBlock = null;
        InvalidateVisual();
    }
    public void ClearRegion(){Region=null;InvalidateVisual();}
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e){CancelCanvasResize();ClearGroupGesture();bool clearPreview = pressed && arrowSource != null && draft != null;
        pressed=false;draft=null;arrowSource=null;linkSource=null;objectHandle=ObjectHandle.None;InvalidateVisual();
        if (clearPreview) Rebuild();
        base.OnPointerCaptureLost(e);}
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
