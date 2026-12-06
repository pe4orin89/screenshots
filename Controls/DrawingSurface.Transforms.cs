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
    private Point _objectStart, _objectCurrent, _gripOffset;
    private Rect _sourceFrameRect;
    private Matrix _sourceFrameMatrix;
    private int _resizeGrip;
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
        if (SelectionCount > 0 && state?.IsValid == true) { _frameRect = state.Bounds; _frameMatrix = state.Transform.ToMatrix(); _frameValid = true; }
    }
    private Rect VisualFrameRect()
    {
        var rect = _frameRect; double gap = SelectionCount == 1 && Selected?.Tool == EditorTool.ProcessBlock ? 18 : 6;
        rect.Inflate(gap / Math.Max(0.05, Zoom) / XScale(_frameMatrix), gap / Math.Max(0.05, Zoom) / YScale(_frameMatrix)); return rect;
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
        if (index < 8) return _frameMatrix.Transform(Grip(VisualFrameRect(), index));
        var top = _frameMatrix.Transform(Grip(VisualFrameRect(), 1));
        var normal = new Vector(-_frameMatrix.M21, -_frameMatrix.M22); normal.Normalize(); return top + normal * (25 / Math.Max(0.05, Zoom));
    }
    private int HitFrameHandle(Point point)
    {
        if (SelectionCount == 1 && Selected?.Tool == EditorTool.ProcessConnector) return -1;
        if (!EnsureSelectionFrame()) return -1;
        if (HighlightDrawingHandleOnly) return (point - SelectionHandle(4)).Length <= 6 / Math.Max(0.05, Zoom) ? 4 : -1;
        if ((point - SelectionHandle(8)).Length <= 8 / Math.Max(0.05, Zoom)) return 8;
        for (int i = 0; i < 8; i++) if ((point - SelectionHandle(i)).Length <= 6 / Math.Max(0.05, Zoom)) return i;
        return -1;
    }
    private bool HighlightDrawingHandleOnly => Tool == EditorTool.Highlight && SelectionCount == 1 && Selected?.Tool == EditorTool.Highlight;

    private void DrawSelection(DrawingContext dc, Brush accent, double line)
    {
        if (SelectionCount == 1 && Selected?.Tool == EditorTool.ProcessConnector) { dc.DrawGeometry(null, new Pen(accent, 2 * line) { DashStyle = DashStyles.Dash }, ConnectorGeometry(Selected)); return; }
        if (EnsureSelectionFrame())
        {
            if (HighlightDrawingHandleOnly)
            {
                if (!_drawing) dc.DrawEllipse(Brushes.White, new Pen(accent, line), SelectionHandle(4), 3.5 * line, 3.5 * line);
                return;
            }
            if (SelectionCount > 1)
                foreach (var annotation in SelectedObjects) dc.DrawRectangle(null, new Pen(accent, line * 0.6) { DashStyle = DashStyles.Dot }, Bounds(annotation));
            var rect = VisualFrameRect();
            var points = new[] { rect.TopLeft, rect.TopRight, rect.BottomRight, rect.BottomLeft }.Select(_frameMatrix.Transform).ToArray();
            var path = new StreamGeometry(); using (var context = path.Open()) { context.BeginFigure(points[0], false, true); context.PolyLineTo(points.Skip(1).ToArray(), true, false); }
            if (SelectionCount != 1 || Selected?.Tool != EditorTool.Highlight)
                dc.DrawGeometry(null, new Pen(accent, line) { DashStyle = DashStyles.Dash }, path);
            var rotation = SelectionHandle(8); dc.DrawLine(new Pen(accent, line), _frameMatrix.Transform(Grip(rect, 1)), rotation);
            dc.DrawEllipse(Brushes.White, new Pen(accent, line * 1.4), rotation, line * 4.5, line * 4.5);
            for (int i = 0; i < 8; i++) { var point = SelectionHandle(i); dc.DrawRectangle(Brushes.White, new Pen(accent, line * 1.1), new Rect(point.X - line * 3.5, point.Y - line * 3.5, line * 7, line * 7)); }
            if (SelectionCount == 1 && Selected?.Tool == EditorTool.Arrow) DrawArrowHandlesWorld(dc, Selected, accent, line);
        }
        if (_objectGesture == ObjectGesture.Marquee)
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(30, 38, 222, 208)), new Pen(accent, line), new Rect(_objectStart, _objectCurrent));
    }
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
        if (grip >= 0) { BeginObjectGesture(grip == 8 ? ObjectGesture.Rotate : ObjectGesture.Resize, point, capture); _resizeGrip = grip; var inverse = _sourceFrameMatrix; inverse.Invert(); _gripOffset = inverse.Transform(point) - (Vector)Grip(_sourceFrameRect, grip % 8); return true; }
        if (SelectionCount == 1 && Selected?.Tool == EditorTool.Arrow && (universal || Tool is EditorTool.Select or EditorTool.Arrow))
        {
            int arrow = HitArrowHandleWorld(Selected, point);
            if (arrow != 0) { _before = Snapshot(); _active = Selected; _arrowHandle = arrow; _gestureChanged = false; if (capture) { Focus(); CaptureMouse(); } return true; }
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
            var inverse = _sourceFrameMatrix; inverse.Invert(); Point local = inverse.Transform(point) - (Vector)_gripOffset;
            Point anchor = Grip(_sourceFrameRect, (_resizeGrip + 4) % 8), original = Grip(_sourceFrameRect, _resizeGrip);
            Vector source = original - anchor, desired = local - anchor;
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
        if (Selected?.Tool == EditorTool.Arrow && HitArrowHandleWorld(Selected, point) != 0) return Cursors.Hand;
        var hit = HitObject(point);
        if (Tool is not (EditorTool.Text or EditorTool.Step or EditorTool.Eyedropper or EditorTool.CanvasResize) && (hit != null && (Tool == EditorTool.Select || IsSelected(hit)) || hit == null && SelectionCount > 1 && PointInsideFrame(point))) return Cursors.SizeAll;
        return Tool == EditorTool.Select ? Cursors.Arrow : Tool == EditorTool.Text ? Cursors.IBeam : Cursors.Cross;
    }
    private static Point[] ArrowHandlesWorld(Annotation arrow)
    {
        var controls = AnnotationGeometry.ArrowControls(arrow); var matrix = AnnotationTransforms.Full(arrow);
        return new[] { new Point(arrow.X, arrow.Y), new Point(arrow.EndX, arrow.EndY), controls.First, controls.Second }.Select(matrix.Transform).ToArray();
    }
    private int HitArrowHandleWorld(Annotation arrow, Point point)
    { var handles = ArrowHandlesWorld(arrow); for (int i = 0; i < handles.Length; i++) if ((point - handles[i]).Length <= 6 / Math.Max(0.05, Zoom)) return i + 1; return 0; }
    private static void DrawArrowHandlesWorld(DrawingContext dc, Annotation arrow, Brush accent, double line)
    {
        var points = ArrowHandlesWorld(arrow); var pen = new Pen(accent, line) { DashStyle = DashStyles.Dot };
        dc.DrawLine(pen, points[0], points[2]); dc.DrawLine(pen, points[1], points[3]);
        for (int i = 0; i < points.Length; i++)
            if (i < 2) dc.DrawRectangle(accent, new Pen(Brushes.White, line), new Rect(points[i].X - line * 3, points[i].Y - line * 3, line * 6, line * 6));
            else dc.DrawEllipse(Brushes.White, new Pen(accent, line * 1.3), points[i], line * 4, line * 4);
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
