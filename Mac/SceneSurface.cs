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
            ClipToBounds = value is not (Tool.CanvasResize or Tool.Select);
            InvalidateVisual();
        }
    }
    public Func<Tool,Mark> Defaults {get;set;}=t=>new Mark{Tool=t};
    public Action? Changed; public Action<double,Point>? ZoomRequested;
    public double Zoom {get;private set;}=1;
    public Box? Region {get;private set;}
    private WriteableBitmap? bitmap;private Pt down,last;private bool pressed,dragging,moving;private Mark? draft;private Mark? linkSource, hoverBlock; private int sourcePort; private Pt linkPointer; private Mark? arrowSource;
    public SceneSurface(){Focusable=true;}
    public void SetDocument(Document document){FinishText(true);CancelCanvasResize();ClearGroupGesture();if(Tool==Tool.CanvasResize)Tool=Tool.Select;transformScreenshot=false;measuredScreenshot=null;markPreview=null;canvasColourPreview=null;hoverBlock=null;Document=document;Region=null;Rebuild();}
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
        RenderEngine.Draw(surface, GetRenderDocument(), editing?.Mark.Id, arrowSource == null ? null : draft);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);if(bitmap==null)return;
        // Repeating image brush keeps large / zoomed transparent canvases cheap to draw.
        context.FillRectangle(Checker(),new Rect(0,0,Bounds.Width,Bounds.Height));
        context.DrawImage(bitmap,new Rect(0,0,bitmap.PixelSize.Width,bitmap.PixelSize.Height),new Rect(0,0,Width,Height));
        if (BlockPortsEnabled && (hoverBlock ?? linkSource ?? Document.Selected) is { Tool: Tool.ProcessBlock } block)
            for (int port = 0; port < 4; port++)
                Dot(context, ViewPoint(block.BlockPort(port)));
        if (linkSource != null && dragging)
        {
            var target = HitBlock(linkPointer);
            if (target == linkSource) target = null;
            int targetPort = target == null ? 0 : NearestPort(target, linkPointer);
            var points = editedConnection != null && editSourcePort && target != null
                ? BlockConnection.Route(target, targetPort, linkSource, sourcePort)
                : BlockConnection.Route(linkSource, sourcePort, target, targetPort, linkPointer);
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
    private Mark? Hit(Pt point) => Document.Objects.LastOrDefault(mark =>
        (SelectableObject(mark) || mark.IsScreenshotLayer && mark.Id == Document.SelectedId) &&
        BoundsOf(mark).Contains(point, 5 / Zoom)) ?? HitConnection(point);
    private bool IsAreaTool => Tool is Tool.RegionSelect or Tool.Crop or Tool.RemoveStrip;
    private Mark? HitStep(Pt p) => Document.Objects.LastOrDefault(mark =>
        mark.Tool == Tool.Step && (mark.FromCanvas(p) - new Pt(mark.X, mark.Y)).Length <= mark.Bounds().Width / 2 + 5 / Zoom);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var view = e.GetPosition(this);
        if (IsInlineSource(e.Source) || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        FinishText(true);
        Focus();
        down = last = World(view);
        if (Tool == Tool.CanvasResize) { BeginCanvasResize(e); return; }
        var hit = IsAreaTool ? null : Hit(down);
        if (e.ClickCount >= 2 && hit?.Tool is Tool.Text or Tool.ProcessBlock)
        {
            Document.SelectedId = hit.Id;
            BeginText(hit, false);
            InvalidateVisual();
            Changed?.Invoke();
            return;
        }
        if (Tool == Tool.Eyedropper) return;
        objectHandle = ObjectHandle.None;
        if (ObjectHandlesEnabled && Document.Selected is Mark selected &&
            !e.KeyModifiers.HasFlag(KeyModifiers.Meta) &&
            HitObjectHandle(CanvasPoint(view), selected) is var handle && handle != ObjectHandle.None)
        {
            BeginObjectHandle(selected, handle, CanvasPoint(view));
            pressed = true;
            moving = dragging = false;
            e.Pointer.Capture(this);
            return;
        }
        if (BeginConnection(e) || BeginGroupGesture(e, hit)) return;
        if (Tool == Tool.Text)
        {
            if (hit?.Tool is Tool.Text or Tool.ProcessBlock)
            {
                Document.SelectedId = hit.Id;
                BeginText(hit, false);
            }
            else
            {
                var text = Defaults(Tool.Text);
                text.X = down.X;
                text.Y = down.Y;
                text.Text = "";
                Document.Objects.Add(text);
                Document.SelectedId = text.Id;
                BeginText(text, true);
            }
            Changed?.Invoke();
            return;
        }
        arrowSource = Tool is Tool.Step or Tool.Arrow or Tool.ProcessConnector ? HitStep(down) : null;
        if (arrowSource != null)
        {
            pressed = true;
            dragging = moving = false;
            draft = null;
            e.Pointer.Capture(this);
            return;
        }
        if (Tool == Tool.Step)
        {
            Document.Remember();
            var number = Defaults(Tool.Step);
            number.X = down.X;
            number.Y = down.Y;
            number.Number = Document.Objects.Where(mark => mark.Tool == Tool.Step).Select(mark => mark.Number).DefaultIfEmpty(0).Max() + 1;
            Document.Objects.Add(number);
            Document.SelectedId = number.Id;
            Rebuild();
            Changed?.Invoke();
            return;
        }

        pressed = true;
        dragging = false;
        draft = null;
        moving = !IsAreaTool && hit != null && hit.Tool != Tool.ProcessConnector &&
            (Tool == Tool.Select || hit.Id == Document.SelectedId);
        if (Tool == Tool.Select || hit?.Tool == Tool.ProcessConnector) Document.SelectedId = hit?.Id;
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var view = e.GetPosition(this);
        if (canvasGrip >= 0) { UpdateCanvasResize(view, e.KeyModifiers); return; }
        Pt point = World(view);
        if (UpdateGroupGesture(point, e.KeyModifiers)) return;
        var nextHover = BlockPortsEnabled ? HitBlock(point) : null;
        if (nextHover != hoverBlock) { hoverBlock = nextHover; InvalidateVisual(); }
        if (!pressed || !dragging && ((objectHandle == ObjectHandle.None ? point : CanvasPoint(view)) - down).Length * Zoom < 5) return;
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
                draft.X = arrowSource.X;
                draft.Y = arrowSource.Y;
            }
            UpdateStepArrow(draft!, point);
            Rebuild();
            return;
        }
        if (!dragging)
        {
            dragging = true;
            bool drawing = !moving && objectHandle == ObjectHandle.None && Tool is not (Tool.Select or Tool.ProcessConnector) && !IsAreaTool;
            if (moving || objectHandle != ObjectHandle.None || drawing && Tool != Tool.ProcessBlock) Document.Remember();
            if (drawing)
            {
                draft = Defaults(Tool);
                draft.X = draft.EndX = down.X;
                draft.Y = draft.EndY = down.Y;
                if (Tool == Tool.Pen) draft.Points.Add(down);
                Document.Objects.Add(draft);
                Document.SelectedId = draft.Id;
            }
        }
        if (objectHandle != ObjectHandle.None && Document.Selected is Mark sized)
            MoveObjectHandle(sized, CanvasPoint(view), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        else if (moving && Document.Selected is Mark moved) moved.Move(point.X - last.X, point.Y - last.Y);
        else if (draft != null)
        {
            Pt end = point;
            if (e.KeyModifiers.HasFlag(KeyModifiers.Shift) && Tool is Tool.Rectangle or Tool.Ellipse)
            {
                double side = Math.Max(Math.Abs(point.X - down.X), Math.Abs(point.Y - down.Y));
                end = new(down.X + Math.Sign(point.X - down.X) * side, down.Y + Math.Sign(point.Y - down.Y) * side);
            }
            draft.EndX = end.X;
            draft.EndY = end.Y;
            if (Tool == Tool.Pen) draft.Points.Add(point);
        }
        else if (IsAreaTool)
        {
            Document.SelectedId = null;
            Region = Box.Between(down, point);
        }
        last = point;
        Rebuild();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (canvasGrip >= 0) { CompleteCanvasResize(e); return; }
        if (CompleteGroupGesture(e) || !pressed) return;
        var view = e.GetPosition(this);
        var point = World(view);
        var created = draft;
        var wasDragging = dragging;
        if (arrowSource is { } step && created != null)
        {
            UpdateStepArrow(created, point);
            if (created.TargetBlockId != null || (step.FromCanvas(point) - new Pt(step.X, step.Y)).Length > step.Bounds().Width / 2)
            {
                Document.Remember();
                Document.Objects.Add(created);
                Document.SelectedId = created.Id;
            }
        }
        if (linkSource is Mark block) CompleteConnection(point, block);
        else if (objectHandle != ObjectHandle.None && wasDragging && Document.Selected is Mark transformed)
        {
            var pointer = CanvasPoint(view);
            if (pointer != lastObjectGripPoint)
                MoveObjectHandle(transformed, pointer, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        }
        else if (!wasDragging && objectHandle == ObjectHandle.None)
        {
            Document.SelectedId = IsAreaTool ? null : Hit(point)?.Id;
            Region = null;
        }

        pressed = false;
        e.Pointer.Capture(null);
        if (IsAreaTool && wasDragging) Region = Box.Between(down, point);
        if (Region is Box area && area.Width >= 2 && area.Height >= 2)
        {
            if (Tool == Tool.Crop)
            {
                byte[] png = RenderEngine.Crop(Document, area);
                var content = RenderEngine.GetScreenshotContent(png);
                var layer = RenderEngine.CreateScreenshotLayer(png, content);
                Document.Remember();
                Document.ImagePng = null;
                Document.Width = content.PixelWidth;
                Document.Height = content.PixelHeight;
                Document.Objects.Clear();
                Document.Objects.Add(layer);
                Document.SelectedId = null;
                Document.CanvasColor = null;
                Region = null;
            }
            else if (Tool == Tool.RemoveStrip)
            {
                try { RenderEngine.RemoveStrip(Document, area); }
                catch (InvalidDataException) { ResizeRejected?.Invoke(); }
                Region = null;
            }
        }
        if (created?.Tool == Tool.ProcessBlock) BeginText(created, true);
        Rebuild();
        Changed?.Invoke();
        if (Tool == Tool.RegionSelect && wasDragging && Region is Box selectedArea && selectedArea.Width >= 2 && selectedArea.Height >= 2)
            RegionSelected?.Invoke(selectedArea);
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
        pressed=false;draft=null;arrowSource=null;linkSource=null;editedConnection=null;objectHandle=ObjectHandle.None;InvalidateVisual();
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
