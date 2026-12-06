using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private readonly HashSet<Guid> _selectedIds = new();
    private Guid? _primarySelection;
    private Rect _frameRect = Rect.Empty;
    private Matrix _frameMatrix = Matrix.Identity;
    private bool _frameValid, _releasingCapture;
    private enum ObjectGesture { None, Move, Resize, Rotate, Marquee }
    private ObjectGesture _objectGesture;
    private Point _objectStart, _objectCurrent, _resizeStart, _resizeAnchor;
    private Vector _gripOffset, _pathGripOffset;
    private Rect _sourceFrameRect;
    private Matrix _sourceFrameMatrix;
    private static readonly int[] EdgeGrips = [0, 1, 2, 3, 4, 5, 6, 7];
    private static readonly int[] CornerGrips = [0, 2, 4, 6];
    private static readonly int[] EndGrips = [0, 4];
    private static readonly int[] MarkingGrip = [4];
    private static readonly Brush HandleStroke = new SolidColorBrush(Color.FromRgb(47, 61, 80));
    private static readonly Geometry RotateGlyph = Geometry.Parse("M-2,1 A2.5,2.5 0 1 1 2,1 M-3,-0.5 L-2.7,1.5 -0.8,1.3");
    private HashSet<Guid> _marqueeBase = new();
    private HashSet<Guid> _marqueeSelectionBefore = new();
    public int SelectionCount => _selectedIds.Count;
    public IReadOnlyList<Annotation> SelectedObjects => _objects.Where(a => _selectedIds.Contains(a.Id)).ToList();
    public bool IsSelected(Annotation annotation) => _selectedIds.Contains(annotation.Id);
    public bool IsGestureActive => _pointerPending || _objectGesture != ObjectGesture.None || _drawing || _arrowHandle != 0 || _linkSource.HasValue || _canvasGrip >= 0;
    public Size SelectionSize
    {
        get { if (!EnsureSelectionFrame()) return new Size(); return new Size(_frameRect.Width * XScale(_frameMatrix), _frameRect.Height * YScale(_frameMatrix)); }
    }
    public double SelectionAngle { get { EnsureSelectionFrame(); return Math.Atan2(_frameMatrix.M12, _frameMatrix.M11) * 180 / Math.PI; } }
    private static double XScale(Matrix matrix) => Math.Max(0.0001, Math.Sqrt(matrix.M11 * matrix.M11 + matrix.M12 * matrix.M12));
    private static double YScale(Matrix matrix) => Math.Max(0.0001, Math.Sqrt(matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22));
    private void SetSelectionCore(IEnumerable<Guid> ids, Guid? primary)
    {
        _selectedIds.Clear(); _selectedIds.UnionWith(ids.Where(id => _objects.Any(a => a.Id == id)));
        _primarySelection = primary.HasValue && _selectedIds.Contains(primary.Value) ? primary : _objects.LastOrDefault(a => _selectedIds.Contains(a.Id))?.Id;
        InvalidateSelectionFrame();
    }
    public void SelectMany(IEnumerable<Annotation> annotations)
    {
        var ids = annotations.Select(a => a.Id).ToArray(); FinishInlineText(true); SetSelectionCore(ids, ids.LastOrDefault());
        RegionSelection = Rect.Empty; InvalidateVisual(); SelectionChanged?.Invoke();
    }
    public void SelectAll() => SelectMany(_objects);
    private void InvalidateSelectionFrame() => _frameValid = false;
    private bool EnsureSelectionFrame()
    {
        if (SelectionCount == 0) { _frameValid = false; return false; }
        if (_frameValid) return true;
        var selected = SelectedObjects;
        if (selected.Count == 1) { _frameRect = LocalBounds(selected[0]); _frameMatrix = AnnotationTransforms.Full(selected[0]); }
        else { _frameRect = Rect.Empty; foreach (var annotation in selected) _frameRect.Union(Bounds(annotation)); _frameMatrix = Matrix.Identity; }
        if (_frameRect.IsEmpty || !_frameMatrix.HasInverse) return false;
        if (_frameRect.Width < 1) _frameRect = new Rect(_frameRect.X - 0.5, _frameRect.Y, 1, _frameRect.Height);
        if (_frameRect.Height < 1) _frameRect = new Rect(_frameRect.X, _frameRect.Y - 0.5, _frameRect.Width, 1);
        _frameValid = true; return true;
    }
    public SelectionFrameState? CaptureSelectionFrame() => EnsureSelectionFrame() ? SelectionFrameState.From(_frameRect, _frameMatrix) : null;
    private void RestoreSelectionFrame(SelectionFrameState? state)
    {
        // A raster's frame comes from the layer. Older undo entries may contain the padded image rectangle.
        if (SelectionCount == 1 && Selected?.Tool == EditorTool.Image) return;
        if (SelectionCount > 0 && state?.IsValid == true) { _frameRect = state.Bounds; _frameMatrix = state.Transform.ToMatrix(); _frameValid = true; }
    }
    private static Point Grip(Rect rect, int index) => index switch
    {
        0 => rect.TopLeft, 1 => new Point(rect.X + rect.Width / 2, rect.Top), 2 => rect.TopRight,
        3 => new Point(rect.Right, rect.Y + rect.Height / 2), 4 => rect.BottomRight, 5 => new Point(rect.X + rect.Width / 2, rect.Bottom),
        6 => rect.BottomLeft, _ => new Point(rect.Left, rect.Y + rect.Height / 2)
    };
    public Point SelectionHandle(int index)
    {
        if (!EnsureSelectionFrame()) return new Point();
        if (index < 8) return _frameMatrix.Transform(LocalResizeGrip(index));
        var top = _frameMatrix.Transform(LocalResizeGrip(1));
        var centre = _frameMatrix.Transform(new Point(_frameRect.X + _frameRect.Width / 2, _frameRect.Y + _frameRect.Height / 2));
        var inward = centre - top;
        double depth = inward.Length;
        if (depth < .001) return top;
        inward.Normalize();
        return SelectionCount > 1 ? top - inward * (22 / Math.Max(.05, Zoom)) : top + inward * Math.Min(depth * .8, 17 / Math.Max(.05, Zoom));
    }
    private int[] VisibleResizeGrips()
    {
        if (SelectionCount != 1) return EdgeGrips;
        if (HighlightDrawingHandleOnly) return MarkingGrip;
        return Selected?.Tool switch
        {
            EditorTool.Arrow or EditorTool.Line or EditorTool.ProcessConnector => [],
            EditorTool.Pen => EndGrips,
            EditorTool.ProcessBlock => CornerGrips,
            _ => EdgeGrips
        };
    }
    private bool ShowsRotationGrip => SelectionCount > 1 || SelectionCount == 1 && !HighlightDrawingHandleOnly &&
        Selected?.Tool is not (EditorTool.Arrow or EditorTool.Line or EditorTool.ProcessConnector or EditorTool.Pen) &&
        _frameRect.Height * YScale(_frameMatrix) * Zoom >= 30;

    private Point LocalResizeGrip(int index)
    {
        if (SelectionCount != 1 || Selected is not { } selected || selected is { Tool: EditorTool.Image, IsScreenshotLayer: true })
            return Grip(_frameRect, index);
        if (selected.Tool == EditorTool.Pen && selected.Points.Count > 1 && index is 0 or 4)
        {
            var start = selected.Points[0];
            if (index == 0) return start;
            var end = selected.Points[^1];
            return (end - start).LengthSquared >= 1 ? end : selected.Points.MaxBy(point => (point - start).LengthSquared);
        }
        Rect bounds = PrimitiveBounds(selected);
        if (bounds.IsEmpty) return Grip(_frameRect, index);
        Point handle = Grip(bounds, index);
        if (index % 2 != 0) return handle;
        const double diagonal = .7071067811865476;
        var centre = new Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
        if (selected.Tool is EditorTool.Ellipse or EditorTool.Step) return centre + (handle - centre) * diagonal;
        if (selected.Tool == EditorTool.ProcessBlock)
            return handle + new Vector(Math.Sign(centre.X - handle.X) * Math.Min(10, bounds.Width / 8),
                Math.Sign(centre.Y - handle.Y) * Math.Min(10, bounds.Height / 8)) * (1 - diagonal);
        return handle;
    }
    private int HitFrameHandle(Point point)
    {
        if (!EnsureSelectionFrame()) return -1;
        double zoom = Math.Max(.05, Zoom);
        double nearest = 6 / zoom;
        int hit = -1;
        foreach (int grip in VisibleResizeGrips())
        {
            double distance = (point - SelectionHandle(grip)).Length;
            if (distance > nearest) continue;
            nearest = distance;
            hit = grip;
        }
        if (ShowsRotationGrip && (point - SelectionHandle(8)).Length <= (hit == -1 ? 7 / zoom : nearest)) return 8;
        return hit;
    }
    private bool HighlightDrawingHandleOnly => Tool == EditorTool.Highlight && SelectionCount == 1 && Selected?.Tool == EditorTool.Highlight;

    private void DrawSelection(DrawingContext dc, Brush accent, double line)
    {
        if (!_drawing && !IsTextEditing && EnsureSelectionFrame())
        {
            if (SelectionCount > 1)
            {
                var points = new[] { _frameRect.TopLeft, _frameRect.TopRight, _frameRect.BottomRight, _frameRect.BottomLeft }.Select(_frameMatrix.Transform).ToArray();
                var path = new StreamGeometry();
                using (var context = path.Open()) { context.BeginFigure(points[0], false, true); context.PolyLineTo(points.Skip(1).ToArray(), true, false); }
                dc.DrawGeometry(null, new Pen(Brushes.White, 2 * line), path);
                dc.DrawGeometry(null, new Pen(HandleStroke, line) { DashStyle = DashStyles.Dash }, path);
            }
            foreach (int grip in VisibleResizeGrips()) DrawTransformPoint(dc, SelectionHandle(grip), line);
            if (SelectionCount == 1 && Selected is { Tool: EditorTool.Line or EditorTool.Arrow } pathObject)
                DrawPathHandles(dc, pathObject, line);
            if (ShowsRotationGrip)
            {
                var rotation = SelectionHandle(8);
                DrawTransformPoint(dc, rotation, line, 5.5);
                dc.PushTransform(new MatrixTransform(new Matrix(line, 0, 0, line, rotation.X, rotation.Y)));
                dc.DrawGeometry(null, new Pen(HandleStroke, 1.05) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, RotateGlyph);
                dc.Pop();
            }
        }
        if (_objectGesture == ObjectGesture.Marquee)
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(30, 38, 222, 208)), new Pen(accent, line), new Rect(_objectStart, _objectCurrent));
    }
    private static void DrawTransformPoint(DrawingContext dc, Point point, double line, double radius = 3.5) =>
        dc.DrawEllipse(Brushes.White, new Pen(HandleStroke, 1.2 * line), point, radius * line, radius * line);
    private Annotation? HitObject(Point world)
    {
        return _objects.LastOrDefault(a =>
        {
            if (a.IsScreenshotLayer && !IsSelected(a)) return false;
            if (a.Tool == EditorTool.ProcessConnector) return ConnectorGeometry(a).StrokeContains(new Pen(Brushes.Black, Math.Max(10 / Math.Max(0.05, Zoom), a.Thickness + 6)), world);
            var matrix = AnnotationTransforms.Full(a); if (!matrix.HasInverse) return false; matrix.Invert(); Point local = matrix.Transform(world);
            double tolerance = 6 / Math.Max(0.05, Zoom) / Math.Min(XScale(AnnotationTransforms.Full(a)), YScale(AnnotationTransforms.Full(a)));
            if (a.Tool == EditorTool.Arrow) { var geometry = AnnotationGeometry.Arrow(a); return geometry.FillContains(local) || geometry.StrokeContains(new Pen(Brushes.Black, tolerance * 2), local); }
            if (a.Tool == EditorTool.Line) return new LineGeometry(new Point(a.X, a.Y), new Point(a.EndX, a.EndY)).StrokeContains(new Pen(Brushes.Black, a.Thickness + tolerance * 2), local);
            Rect rect = LocalBounds(a); rect.Inflate(tolerance, tolerance); return rect.Contains(local);
        });
    }
    public bool BeginSelectionInteraction(Point point, ModifierKeys modifiers, int clickCount = 1, bool capture = true)
    {
        if (Image == null) return false;
        FinishInlineText(true);
        bool toggle = (modifiers & ModifierKeys.Control) != 0;
        if (BeginSelectionHandle(point, modifiers, capture)) return true;
        if (Tool is EditorTool.Text or EditorTool.ProcessBlock && HitObject(point) is Annotation editable && editable.Tool == Tool)
        {
            Select(editable);
            if (Tool == EditorTool.Text || clickCount == 2) RequestTextEdit(point);
            else BeginObjectGesture(ObjectGesture.Move, point, capture);
            return true;
        }
        if (Tool != EditorTool.Select) return false;
        var hit = HitObject(point); RegionSelection = Rect.Empty;
        if (toggle && hit != null)
        {
            var ids = _selectedIds.ToHashSet(); if (!ids.Remove(hit.Id)) ids.Add(hit.Id);
            SetSelectionCore(ids, hit.Id); InvalidateVisual(); SelectionChanged?.Invoke(); return true;
        }
        if (hit != null || !toggle && SelectionCount > 1 && PointInsideFrame(point))
        {
            if (hit != null && !_selectedIds.Contains(hit.Id)) Select(hit);
            if (clickCount == 2 && SelectionCount == 1 && Selected?.Tool is EditorTool.Text or EditorTool.ProcessBlock) { RequestTextEdit(point); return true; }
            if (SelectionCount == 1 && Selected?.Tool == EditorTool.ProcessConnector) { InvalidateVisual(); return true; }
            BeginObjectGesture(ObjectGesture.Move, point, capture); return true;
        }
        _marqueeSelectionBefore = _selectedIds.ToHashSet(); _marqueeBase = toggle ? _selectedIds.ToHashSet() : new();
        if (!toggle) SetSelectionCore(Array.Empty<Guid>(), null);
        _objectStart = _objectCurrent = point; _objectGesture = ObjectGesture.Marquee; if (capture) { Focus(); CaptureMouse(); }
        InvalidateVisual(); SelectionChanged?.Invoke(); return true;
    }
    private bool BeginSelectionHandle(Point point, ModifierKeys modifiers, bool capture, bool universal = false)
    {
        if ((modifiers & ModifierKeys.Control) != 0 || SelectionCount == 0 || !universal && Tool is EditorTool.RegionSelect or EditorTool.Crop or EditorTool.RemoveStrip) return false;
        int grip = HitFrameHandle(point);
        if (grip >= 0)
        {
            BeginObjectGesture(grip == 8 ? ObjectGesture.Rotate : ObjectGesture.Resize, point, capture);
            if (grip != 8)
            {
                _resizeStart = LocalResizeGrip(grip);
                _resizeAnchor = LocalResizeGrip((grip + 4) % 8);
                var inverse = _sourceFrameMatrix; inverse.Invert();
                _gripOffset = inverse.Transform(point) - _resizeStart;
            }
            return true;
        }
        if (SelectionCount == 1 && Selected is { Tool: EditorTool.Arrow or EditorTool.Line } pathObject &&
            (universal || Tool is EditorTool.Select or EditorTool.Arrow or EditorTool.Line))
        {
            int handle = HitPathHandle(pathObject, point);
            if (handle == 0) return false;
            var inverse = AnnotationTransforms.Full(pathObject); inverse.Invert();
            _pathGripOffset = inverse.Transform(point) - LocalPathHandle(pathObject, handle);
            _before = Snapshot(); _active = pathObject; _arrowHandle = handle; _gestureChanged = false;
            if (capture) { Focus(); CaptureMouse(); }
            return true;
        }
        return false;
    }
    private bool PointInsideFrame(Point point) { if (!EnsureSelectionFrame()) return false; var inverse = _frameMatrix; inverse.Invert(); return _frameRect.Contains(inverse.Transform(point)); }
    private void BeginObjectGesture(ObjectGesture mode, Point point, bool capture)
    {
        EnsureSelectionFrame(); _before = Snapshot(); _objectStart = _objectCurrent = point; _sourceFrameRect = _frameRect; _sourceFrameMatrix = _frameMatrix;
        _gestureChanged = false; _objectGesture = mode; if (capture) { Focus(); CaptureMouse(); }
    }
    public void UpdateSelectionInteraction(Point point, ModifierKeys modifiers)
    {
        if (_objectGesture == ObjectGesture.None) return;
        _objectCurrent = point;
        if (_objectGesture == ObjectGesture.Marquee) { InvalidateVisual(); return; }
        var world = Matrix.Identity; var nextFrame = _sourceFrameMatrix;
        if (_objectGesture == ObjectGesture.Move)
        { Vector delta = point - _objectStart; world.Translate(delta.X, delta.Y); nextFrame.Append(world); _gestureChanged = delta.Length > 0.001; }
        else if (_objectGesture == ObjectGesture.Rotate)
        {
            Point centre = _sourceFrameMatrix.Transform(new Point(_sourceFrameRect.X + _sourceFrameRect.Width / 2, _sourceFrameRect.Y + _sourceFrameRect.Height / 2));
            double start = Math.Atan2(_objectStart.Y - centre.Y, _objectStart.X - centre.X), end = Math.Atan2(point.Y - centre.Y, point.X - centre.X);
            double angle = (end - start) * 180 / Math.PI;
            if ((modifiers & ModifierKeys.Shift) != 0) { double original = Math.Atan2(_sourceFrameMatrix.M12, _sourceFrameMatrix.M11) * 180 / Math.PI; angle = Math.Round((original + angle) / 15) * 15 - original; }
            world.RotateAt(angle, centre.X, centre.Y); nextFrame.Append(world); _gestureChanged = Math.Abs(angle) > 0.001;
        }
        else
        {
            var inverse = _sourceFrameMatrix; inverse.Invert(); Point local = inverse.Transform(point) - _gripOffset;
            Point anchor = _resizeAnchor;
            Vector source = _resizeStart - anchor, desired = local - anchor;
            double sx = Math.Abs(source.X) < 0.001 ? 1 : desired.X / source.X, sy = Math.Abs(source.Y) < 0.001 ? 1 : desired.Y / source.Y;
            if ((modifiers & ModifierKeys.Shift) != 0)
            { double factor = (desired.X * source.X + desired.Y * source.Y) / Math.Max(0.001, source.LengthSquared); sx = sy = factor; }
            double originalWidth = Math.Max(1, _sourceFrameRect.Width * XScale(_sourceFrameMatrix)), originalHeight = Math.Max(1, _sourceFrameRect.Height * YScale(_sourceFrameMatrix));
            if ((modifiers & ModifierKeys.Shift) != 0) sx = sy = Math.Clamp(sx, Math.Max(2 / originalWidth, 2 / originalHeight), Math.Min(24000 / originalWidth, 24000 / originalHeight));
            else { sx = Math.Clamp(sx, 2 / originalWidth, 24000 / originalWidth); sy = Math.Clamp(sy, 2 / originalHeight, 24000 / originalHeight); }
            var scale = Matrix.Identity; scale.ScaleAt(sx, sy, anchor.X, anchor.Y);
            world = inverse; world.Append(scale); world.Append(_sourceFrameMatrix);
            nextFrame = scale; nextFrame.Append(_sourceFrameMatrix); _gestureChanged = Math.Abs(sx - 1) + Math.Abs(sy - 1) > 0.0001;
        }
        ApplyGestureMatrix(world); _frameRect = _sourceFrameRect; _frameMatrix = _gestureChanged ? nextFrame : _sourceFrameMatrix; _frameValid = true; ResetEffectPass(); InvalidateVisual();
    }
    private void ApplyGestureMatrix(Matrix world)
    {
        if (_before == null) return;
        foreach (var source in _before.Objects.Where(a => _selectedIds.Contains(a.Id)))
            { var target = _objects.First(a => a.Id == source.Id); target.Transform = source.Transform?.Clone(); if (_gestureChanged) AnnotationTransforms.Append(target, world); }
    }
    public void CompleteSelectionInteraction()
    {
        var mode = _objectGesture; if (mode == ObjectGesture.None) return;
        _objectGesture = ObjectGesture.None; ReleasePointer();
        if (mode == ObjectGesture.Marquee)
        {
            var rectangle = new Rect(_objectStart, _objectCurrent); var ids = _marqueeBase.ToHashSet();
            if (rectangle.Width + rectangle.Height > 4 / Math.Max(0.05, Zoom)) foreach (var annotation in _objects) if (rectangle.IntersectsWith(Bounds(annotation))) ids.Add(annotation.Id);
            SetSelectionCore(ids, null);
        }
        else if (_gestureChanged) { Remember(_before); NormaliseBlocks(); Changed(); }
        _before = null; _gestureChanged = false; InvalidateVisual(); SelectionChanged?.Invoke();
    }
    private void ReleasePointer() { _releasingCapture = true; ReleaseMouseCapture(); _releasingCapture = false; }
    protected override void OnLostMouseCapture(MouseEventArgs e)
    { base.OnLostMouseCapture(e); if (!_releasingCapture && IsGestureActive) CancelGesture(); }
    private void SelectionCursor(Point point) => Cursor = SelectionCursorAt(point);
    internal Cursor SelectionCursorAt(Point point)
    {
        if (HitConnectionEnd(point) > 0) return Cursors.Hand;
        int canvas = HitCanvasHandle(point);
        if (canvas >= 0) return canvas switch { 1 or 5 => Cursors.SizeNS, 3 or 7 => Cursors.SizeWE, 0 or 4 => Cursors.SizeNWSE, _ => Cursors.SizeNESW };
        if ((Tool is EditorTool.Select or EditorTool.ProcessBlock) && HitPort(point) != null) return Cursors.Cross;
        int handle = HitFrameHandle(point);
        if (handle == 8) return Cursors.Hand;
        if (handle >= 0)
        {
            int direction = ((int)Math.Round((SelectionAngle + handle * 45 - 135) / 45) % 4 + 4) % 4;
            return direction switch { 0 => Cursors.SizeWE, 1 => Cursors.SizeNWSE, 2 => Cursors.SizeNS, _ => Cursors.SizeNESW };
        }
        if (SelectionCount == 1 && Selected is { Tool: EditorTool.Arrow or EditorTool.Line } path && HitPathHandle(path, point) != 0) return Cursors.Hand;
        var hit = HitObject(point);
        if (Tool is not (EditorTool.Text or EditorTool.Step or EditorTool.Eyedropper or EditorTool.CanvasResize) && (hit != null && (Tool == EditorTool.Select || IsSelected(hit)) || hit == null && SelectionCount > 1 && PointInsideFrame(point))) return Cursors.SizeAll;
        return Tool == EditorTool.Select ? Cursors.Arrow : Tool == EditorTool.Text ? Cursors.IBeam : Cursors.Cross;
    }
    private static Point LocalPathHandle(Annotation path, int handle) => handle switch
    {
        1 => new Point(path.X, path.Y),
        2 => new Point(path.EndX, path.EndY),
        3 => AnnotationGeometry.ArrowPoint(path, 1d / 3),
        _ => AnnotationGeometry.ArrowPoint(path, 2d / 3)
    };
    private int HitPathHandle(Annotation path, Point point)
    {
        var transform = AnnotationTransforms.Full(path);
        if (!transform.HasInverse) return 0;
        int count = path.Tool == EditorTool.Arrow ? 4 : 2;
        double nearest = 6 / Math.Max(.05, Zoom);
        int hit = 0;
        for (int handle = 1; handle <= count; handle++)
        {
            double distance = (point - transform.Transform(LocalPathHandle(path, handle))).Length;
            if (distance >= nearest) continue;
            nearest = distance; hit = handle;
        }
        return hit;
    }
    private static void DrawPathHandles(DrawingContext dc, Annotation path, double line)
    {
        var transform = AnnotationTransforms.Full(path);
        for (int handle = 1; handle <= (path.Tool == EditorTool.Arrow ? 4 : 2); handle++)
            DrawTransformPoint(dc, transform.Transform(LocalPathHandle(path, handle)), line, handle <= 2 ? 4 : 3);
    }
    public void TransformSelection(double width, double height, double angle)
    {
        if (SelectionCount == 1 && Selected?.Tool == EditorTool.ProcessConnector) return;
        if (!EnsureSelectionFrame() || !double.IsFinite(width + height + angle) || width < 1 || height < 1) return;
        ImageOperations.ValidateSize((int)Math.Ceiling(width), (int)Math.Ceiling(height));
        var size = SelectionSize; var scale = Matrix.Identity; scale.ScaleAt(width / size.Width, height / size.Height, _frameRect.Left, _frameRect.Top);
        var inverse = _frameMatrix; inverse.Invert(); var world = inverse; world.Append(scale); world.Append(_frameMatrix);
        var next = scale; next.Append(_frameMatrix);
        Point centre = next.Transform(new Point(_frameRect.X + _frameRect.Width / 2, _frameRect.Y + _frameRect.Height / 2));
        var rotation = Matrix.Identity; rotation.RotateAt(angle - SelectionAngle, centre.X, centre.Y); world.Append(rotation); next.Append(rotation);
        Remember(); foreach (var annotation in SelectedObjects) AnnotationTransforms.Append(annotation, world);
        _frameMatrix = next; NormaliseBlocks(); Changed(); SelectionChanged?.Invoke();
    }
}
