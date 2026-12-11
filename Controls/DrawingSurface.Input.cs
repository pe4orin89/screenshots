using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private const double PointerDragPixels = 5;
    private enum PendingPointerAction { None, Draw, Move, Marquee }
    private bool _pointerPending, _pointerDragged, _pointerSequence;
    private PendingPointerAction _pointerAction;
    private Point _pointerOrigin;
    private Vector _pointerPixelScale;
    private Guid? _pointerHit;
    private ModifierKeys _pointerModifiers;
    private Rect _pointerRegionBefore = Rect.Empty;
    internal static bool IsDragTool(EditorTool tool) => tool is EditorTool.Arrow or EditorTool.Line or EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.Pen or EditorTool.Highlight or EditorTool.Pixelate or EditorTool.Blur or EditorTool.Spotlight or EditorTool.Magnify or EditorTool.Crop or EditorTool.RemoveStrip or EditorTool.RegionSelect or EditorTool.ProcessBlock;
    private void TrackPointer(Point point, ModifierKeys modifiers)
    {
        _pointerOrigin = point; _pointerModifiers = modifiers; _pointerDragged = false; _pointerSequence = true;
        var dpi = VisualTreeHelper.GetDpi(this); _pointerPixelScale = new Vector(Math.Max(.05, Zoom) * dpi.DpiScaleX, Math.Max(.05, Zoom) * dpi.DpiScaleY);
        _pointerRegionBefore = RegionSelection;
    }
    private bool PassedPointerThreshold(Point point)
    {
        Vector movement = point - _pointerOrigin;
        return new Vector(movement.X * _pointerPixelScale.X, movement.Y * _pointerPixelScale.Y).Length >= PointerDragPixels;
    }
    internal bool BeginPointerInteraction(Point point, ModifierKeys modifiers, int clickCount = 1, bool capture = true)
    {
        if (Image == null) return false;
        if (IsGestureActive) return true;
        FinishInlineText(true); EndPropertyEdit();
        if (BeginCanvasInteraction(point, capture)) return true;
        if (Tool == EditorTool.CanvasResize) return false;
        bool control = (modifiers & ModifierKeys.Control) != 0;
        var hit = HitObject(point);
        if (!control && clickCount >= 2 && Tool is not (EditorTool.Step or EditorTool.Eyedropper) && hit?.Tool is EditorTool.Text or EditorTool.ProcessBlock)
        { Select(hit); RequestTextEdit(point); return true; }
        if (!control && BeginDiagramInteraction(point, capture)) { TrackPointer(point, modifiers); return true; }
        if (Tool != EditorTool.Eyedropper && BeginSelectionHandle(point, modifiers, capture, true)) return true;
        bool inside = point.X >= 0 && point.Y >= 0 && point.X < Width && point.Y < Height;
        if (capture) Focus();
        if (inside && !control && Tool == EditorTool.Eyedropper)
        {
            Point pixelPoint = Clamp(point); var bitmap = new FormatConvertedBitmap(RenderBitmap(), PixelFormats.Bgra32, null, 0); byte[] pixel = new byte[4];
            bitmap.CopyPixels(new Int32Rect((int)pixelPoint.X, (int)pixelPoint.Y, 1, 1), pixel, 4, 0);
            ColorPicked?.Invoke($"#FF{pixel[2]:X2}{pixel[1]:X2}{pixel[0]:X2}"); return true;
        }
        if (inside && !control && Tool == EditorTool.Text)
        {
            if (hit?.Tool is EditorTool.Text or EditorTool.ProcessBlock) { Select(hit); RequestTextEdit(point); }
            else { Select(null); CreateTextAt(Clamp(point)); }
            return true;
        }
        if (inside && !control && Tool == EditorTool.Step)
        {
            var before = Snapshot(); RegionSelection = Rect.Empty; var number = NewObject(EditorTool.Step, Clamp(point)); _objects.Add(number); Selected = number;
            Remember(before); Changed(); SelectionChanged?.Invoke(); return true;
        }
        TrackPointer(point, modifiers); _pointerHit = inside ? hit?.Id : null; _pointerPending = true;
        if (!inside && Tool != EditorTool.Select && !control) _pointerAction = PendingPointerAction.None;
        else if (control) _pointerAction = hit == null ? PendingPointerAction.Marquee : PendingPointerAction.None;
        else if (hit != null && IsSelected(hit) || hit == null && SelectionCount > 1 && PointInsideFrame(point))
            _pointerAction = SelectionCount == 1 && Selected?.Tool == EditorTool.ProcessConnector ? PendingPointerAction.None : PendingPointerAction.Move;
        else if (Tool == EditorTool.Select) _pointerAction = hit != null ? PendingPointerAction.Move : PendingPointerAction.Marquee;
        else _pointerAction = IsDragTool(Tool) ? PendingPointerAction.Draw : PendingPointerAction.None;
        if (capture) CaptureMouse();
        return true;
    }
    internal void UpdatePointerInteraction(Point point, ModifierKeys modifiers)
    {
        if (Image == null) return;
        if (_canvasGrip >= 0) { UpdateCanvasInteraction(point); return; }
        if (_linkSource.HasValue) { if (_pointerSequence && PassedPointerThreshold(point)) _pointerDragged = true; UpdateDiagramInteraction(point); return; }
        _hoverBlock = _objects.LastOrDefault(a => a.Tool == EditorTool.ProcessBlock && Bounds(a).Contains(point))?.Id;
        if (_pointerPending)
        {
            if (!PassedPointerThreshold(point) && !_pointerDragged) return;
            _pointerDragged = true;
            if (_pointerAction == PendingPointerAction.None) return;
            _pointerPending = false;
            if (_pointerAction == PendingPointerAction.Move)
            {
                var hit = _objects.FirstOrDefault(a => a.Id == _pointerHit);
                if (hit != null && !IsSelected(hit)) Select(hit);
                if (SelectionCount == 0) { CancelGesture(); return; }
                BeginObjectGesture(ObjectGesture.Move, _pointerOrigin, false);
            }
            else if (_pointerAction == PendingPointerAction.Marquee)
            {
                bool additive = (_pointerModifiers & ModifierKeys.Control) != 0;
                _marqueeSelectionBefore = _selectedIds.ToHashSet(); _marqueeBase = additive ? _selectedIds.ToHashSet() : new();
                if (!additive) SetSelectionCore(Array.Empty<Guid>(), null);
                RegionSelection = Rect.Empty; _objectStart = _pointerOrigin; _objectCurrent = point; _objectGesture = ObjectGesture.Marquee;
                InvalidateVisual(); SelectionChanged?.Invoke();
            }
            else BeginPointerDrawing(_pointerOrigin);
        }
        if (_objectGesture != ObjectGesture.None) { UpdateSelectionInteraction(point, modifiers); return; }
        if (_drawing || _arrowHandle != 0) { UpdateDrawingInteraction(point, modifiers); return; }
        SelectionCursor(point); InvalidateVisual();
    }
    private void BeginPointerDrawing(Point point)
    {
        _before = Snapshot(); _start = Clamp(point); _gestureChanged = false; RegionSelection = Rect.Empty; Selected = null;
        _drawing = true;
        if (Tool is EditorTool.Crop or EditorTool.RemoveStrip or EditorTool.RegionSelect) _dragRect = new Rect(_start, _start);
        else { _active = NewObject(Tool, _start); _objects.Add(_active); Selected = _active; _gestureChanged = true; }
        InvalidateVisual(); SelectionChanged?.Invoke();
    }
    internal bool CompletePointerInteraction(Point point, ModifierKeys modifiers)
    {
        if (!IsGestureActive) return false;
        UpdatePointerInteraction(point, modifiers);
        if (_pointerPending)
        {
            var hit = _objects.FirstOrDefault(a => a.Id == _pointerHit); bool control = (_pointerModifiers & ModifierKeys.Control) != 0; bool click = !_pointerDragged;
            EndGesture(); ReleasePointer();
            if (click)
            {
                if (control)
                {
                    if (hit != null) { var ids = _selectedIds.ToHashSet(); if (!ids.Remove(hit.Id)) ids.Add(hit.Id); SetSelectionCore(ids, hit.Id); RegionSelection = Rect.Empty; InvalidateVisual(); SelectionChanged?.Invoke(); }
                }
                else Select(hit);
            }
            SelectionCursor(point);
            return true;
        }
        if (_canvasGrip >= 0) { CompleteCanvasInteraction(); return true; }
        if (_linkSource.HasValue)
        {
            if (_pointerSequence && !_pointerDragged) { CancelGesture(); return true; }
            CompleteDiagramInteraction(); EndGesture(); return true;
        }
        if (_objectGesture != ObjectGesture.None) { CompleteSelectionInteraction(); EndGesture(); return true; }
        if (_drawing || _arrowHandle != 0) { CompleteDrawingInteraction(); return true; }
        return true;
    }
    private void UpdateDrawingInteraction(Point rawPoint, ModifierKeys modifiers)
    {
        Point point = _arrowHandle != 0 ? rawPoint : Clamp(rawPoint);
        if (_arrowHandle != 0 && _active != null)
        {
            var inverse = AnnotationTransforms.Full(_active); if (inverse.HasInverse) { inverse.Invert(); point = inverse.Transform(point); }
            point -= _pathGripOffset;
            Vector delta = point - LocalPathHandle(_active, _arrowHandle);
            if (delta.Length < .000001) return;
            if (_arrowHandle == 1)
            {
                if (_active.ArrowControl1 is Point control) _active.ArrowControl1 = control + delta;
                _active.X = point.X; _active.Y = point.Y;
            }
            else if (_arrowHandle == 2)
            {
                if (_active.ArrowControl2 is Point control) _active.ArrowControl2 = control + delta;
                _active.EndX = point.X; _active.EndY = point.Y;
            }
            else
            {
                var (first, second) = AnnotationGeometry.ArrowControls(_active);
                // A control point contributes 4/9 of its displacement at its corresponding grip.
                Vector controlDelta = delta * (9d / 4);
                _active.ArrowControl1 = _arrowHandle == 3 ? first + controlDelta : first;
                _active.ArrowControl2 = _arrowHandle == 4 ? second + controlDelta : second;
            }
            _gestureChanged = true;
        }
        else if (_drawing)
        {
            if (Tool is EditorTool.Crop or EditorTool.RemoveStrip or EditorTool.RegionSelect) _dragRect = new Rect(_start, point);
            else if (_active != null)
            {
                if ((modifiers & ModifierKeys.Shift) != 0 && Tool is EditorTool.Rectangle or EditorTool.Ellipse)
                { double side = Math.Max(Math.Abs(point.X - _start.X), Math.Abs(point.Y - _start.Y)); point = new Point(_start.X + Math.Sign(point.X - _start.X) * side, _start.Y + Math.Sign(point.Y - _start.Y) * side); }
                _active.EndX = point.X; _active.EndY = point.Y;
                if (_active.Tool == EditorTool.Pen) _active.Points.Add(point);
            }
        }
        if (_active != null) _shadowRasters.Remove(_active);
        ResetEffectPass(); InvalidateSelectionFrame(); InvalidateVisual();
    }
    private void CompleteDrawingInteraction()
    {
        ReleasePointer();
        if (_drawing && Tool == EditorTool.RegionSelect)
        {
            Rect selection = _dragRect; EndGesture(); SetRegionSelection(selection); return;
        }
        if (_drawing && Tool == EditorTool.Crop)
        {
            Rect crop = _dragRect; EndGesture(); Crop(crop); return;
        }
        if (_drawing && Tool == EditorTool.RemoveStrip && !_dragRect.IsEmpty && _dragRect.Width > 2 && _dragRect.Height > 2)
        {
            var image = ImageOperations.RemoveStrip(RenderBitmap(), _dragRect);
            Remember(_before); Image = image; CanvasColor = null; _objects.Clear(); Width = image.PixelWidth; Height = image.PixelHeight; Selected = null; EndGesture(); Changed(); SelectionChanged?.Invoke(); return;
        }
        if (_drawing && _active?.Tool == EditorTool.ProcessBlock)
        {
            if (Math.Abs(_active.EndX - _active.X) < 12 || Math.Abs(_active.EndY - _active.Y) < 12) { _active.EndX = _active.X + 200; _active.EndY = _active.Y + 96; }
            _pendingTextBefore = _before; EndGesture(); SelectionChanged?.Invoke(); RequestTextEdit(); return;
        }
        if (_gestureChanged)
        {
            if (_active != null && _drawing && ((_active.Tool == EditorTool.Pen ? _active.Points.All(p => (p - _active.Points[0]).Length < .000001) : Math.Abs(_active.EndX - _active.X) + Math.Abs(_active.EndY - _active.Y) < .000001) || Bounds(_active).IsEmpty))
            {
                var before = _before; EndGesture(); if (before != null) Restore(before, false); return;
            }
            Remember(_before);
            Changed();
        }
        EndGesture(); SelectionChanged?.Invoke();
    }

}
