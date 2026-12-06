using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface : FrameworkElement
{
    private List<Annotation> _objects = new();
    private readonly List<DocumentSnapshot> _undo = new(), _redo = new();
    private readonly Dictionary<string, BitmapSource> _obscured = new();
    private Annotation? _active;
    private DocumentSnapshot? _before;
    private Point _start;
    private bool _drawing, _gestureChanged;
    private int _arrowHandle;
    private Rect _dragRect = Rect.Empty;
    public BitmapSource? Image { get; private set; }
    public string? CanvasColor { get; private set; }
    public IReadOnlyList<Annotation> Objects => _objects;
    public Annotation? Selected { get => _objects.FirstOrDefault(a => a.Id == _primarySelection) ?? _objects.LastOrDefault(a => _selectedIds.Contains(a.Id)); private set => SetSelectionCore(value == null ? Array.Empty<Guid>() : new[] { value.Id }, value?.Id); }
    public Annotation CurrentStyle { get; private set; } = new() { Thickness = 2, TextOutlineWidth = 1 };
    public double Zoom { get; set; } = 1;
    internal bool SamplingOverlaysSuppressed { get; private set; }
    internal void SuppressSamplingOverlays(bool value) { SamplingOverlaysSuppressed = value; InvalidateVisual(); }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public event Action? DocumentChanged;
    public event Action? SelectionChanged;
    public event Action? TextEditRequested;
    public event Action<string>? ColorPicked;
    public DrawingSurface()
    {
        LoadCurrentDefaults();
        Focusable = true;
        SnapsToDevicePixels = true;
        Cursor = Cursors.Cross;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }
    public void SetDocument(BitmapSource image, IEnumerable<Annotation>? objects = null, string? canvasColor = null)
    {
        EndPropertyEdit();
        FinishInlineText(true); CancelGesture();
        ImageOperations.ValidateSize(image.PixelWidth, image.PixelHeight);
        Image = image;
        CanvasColor = canvasColor;
        _objects = objects?.Select(a => a.Clone()).ToList() ?? new();
        _undo.Clear(); _redo.Clear(); _obscured.Clear(); Selected = null; RegionSelection = Rect.Empty; _imageObjects.Clear();
        Width = image.PixelWidth; Height = image.PixelHeight;
        Changed(); SelectionChanged?.Invoke();
    }
    public DocumentSnapshot Snapshot() => new() { Image = Image!, Objects = _objects.Select(a => a.Clone()).ToList(), CanvasColor = CanvasColor, SelectedIds = _selectedIds.ToList(), SelectionFrame = CaptureSelectionFrame() };
    public EditorSessionState ExportSession() => ExportSession(includePreview: true);
    internal EditorSessionState ExportSession(bool includePreview)
    {
        var document = Image == null ? null : !includePreview && _propertyBefore != null ? _propertyBefore : Snapshot();
        var defaults = !includePreview && _propertyDefaultsBefore != null ? _propertyDefaultsBefore.Clone() : ExportDrawingDefaults();
        var style = CurrentStyle.Clone();
        if (!includePreview && _propertyDefaultsBefore != null) defaults.For(Tool).Apply(style);
        return new()
        {
            Document = document, Undo = _undo.ToList(), Redo = _redo.ToList(),
            SelectedId = Selected?.Id, SelectedIds = document?.SelectedIds?.ToList(),
            SelectionFrame = document?.SelectionFrame, Tool = Tool, Style = style,
            ToolThickness = ToolStyleDefaults.StrokeTools.ToDictionary(t => t, t => defaults.For(t).Thickness), ToolSettings = defaults
        };
    }
    public void RestoreSession(EditorSessionState session)
    {
        EndPropertyEdit();
        FinishInlineText(true);
        CancelGesture();
        RestoreToolThickness(session);
        if (session.Document == null)
        {
            ClearDocument(); return;
        }
        ImageOperations.ValidateSize(session.Document.Image.PixelWidth, session.Document.Image.PixelHeight);
        Image = session.Document.Image; _objects = session.Document.Objects.Select(a => a.Clone()).ToList();
        CanvasColor = session.Document.CanvasColor;
        _undo.Clear(); _undo.AddRange(session.Undo); _redo.Clear(); _redo.AddRange(session.Redo);
        RegionSelection = Rect.Empty; _imageObjects.Clear();
        SetSelectionCore(session.SelectedIds ?? (session.SelectedId.HasValue ? new[] { session.SelectedId.Value }.ToList() : new()), session.SelectedId);
        RestoreSelectionFrame(session.SelectionFrame);
        Width = Image.PixelWidth; Height = Image.PixelHeight; Changed(); SelectionChanged?.Invoke();
    }
    public void ClearDocument()
    {
        EndPropertyEdit();
        FinishInlineText(true);
        CancelGesture(); Image = null; CanvasColor = null; Selected = null; _objects.Clear(); _undo.Clear(); _redo.Clear();
        RegionSelection = Rect.Empty; _imageObjects.Clear();
        Width = Height = 1; Changed(); SelectionChanged?.Invoke();
    }
    private void Restore(DocumentSnapshot snapshot, bool notifyDocument = true)
    {
        Image = snapshot.Image; _objects = snapshot.Objects.Select(a => a.Clone()).ToList();
        CanvasColor = snapshot.CanvasColor;
        Width = Image.PixelWidth; Height = Image.PixelHeight; ResetEffectPass();
        SetSelectionCore(snapshot.SelectedIds ?? new(), null); RestoreSelectionFrame(snapshot.SelectionFrame);
        RegionSelection = Rect.Empty;
        if (notifyDocument) Changed(); else InvalidateVisual(); SelectionChanged?.Invoke();
    }
    private void Remember(DocumentSnapshot? before = null)
    {
        if (Image == null) return;
        _undo.Add(before ?? Snapshot());
        if (_undo.Count > 60) _undo.RemoveAt(0);
        _redo.Clear();
    }
    public void Undo()
    {
        EndPropertyEdit();
        FinishInlineText(true);
        if (IsGestureActive) { CancelGesture(); return; }
        if (!CanUndo) return;
        CancelGesture(); _redo.Add(Snapshot()); var last = _undo[^1]; _undo.RemoveAt(_undo.Count - 1); Restore(last);
    }
    public void Redo()
    {
        EndPropertyEdit();
        FinishInlineText(true);
        if (IsGestureActive) { CancelGesture(); return; }
        if (!CanRedo) return;
        CancelGesture(); _undo.Add(Snapshot()); var last = _redo[^1]; _redo.RemoveAt(_redo.Count - 1); Restore(last);
    }
    public void Select(Annotation? annotation) { if (_editingText != null && annotation?.Id != _editingText.Id) FinishInlineText(true); Selected = annotation; RegionSelection = Rect.Empty; InvalidateVisual(); SelectionChanged?.Invoke(); }
    public void Add(Annotation annotation)
    {
        if (Image == null) return;
        Remember(); _objects.Add(annotation); Selected = annotation; Changed(); SelectionChanged?.Invoke();
    }
    public void UpdateSelected(Action<Annotation> change)
    {
        if (SelectionCount == 0)
        {
            string oldColor = CurrentStyle.Color, oldFill = CurrentStyle.Fill; string? oldConnector = CurrentStyle.ConnectorColor;
            change(CurrentStyle); CommitCurrentDefaults(oldColor, oldFill, oldConnector); return;
        }
        if (_propertyBefore == null) Remember(); else _propertyChanged = true;
        foreach (var selected in SelectedObjects) { selected.UpgradeStepColors(); change(selected); }
        InvalidateSelectionFrame();
        Changed(publish: _propertyDefaultsBefore == null);
        SelectionChanged?.Invoke();
    }
    public void DeleteSelected()
    {
        if (SelectionCount == 0) return;
        Remember(); _objects.RemoveAll(a => _selectedIds.Contains(a.Id)); PruneConnections(); Selected = null; Changed(); SelectionChanged?.Invoke();
    }
    public void DuplicateSelected()
    {
        if (SelectionCount == 0) return;
        var objects = CopyObjectsWithConnections(); PasteObjects(objects, objects.Count == SelectionCount ? CaptureSelectionFrame() : null);
    }
    public void MoveSelected(double dx, double dy)
    {
        if (SelectionCount == 0 || SelectionCount == 1 && Selected?.Tool == EditorTool.ProcessConnector) return;
        EnsureSelectionFrame(); Remember(); foreach (var selected in SelectedObjects) selected.Move(dx, dy);
        _frameMatrix.Translate(dx, dy); Changed(); SelectionChanged?.Invoke();
    }
    public void ReorderSelected(int direction)
    {
        if (SelectionCount == 0) return;
        Remember();
        if (direction > 0) { for (int i = _objects.Count - 2; i >= 0; i--) if (_selectedIds.Contains(_objects[i].Id) && !_selectedIds.Contains(_objects[i + 1].Id)) (_objects[i], _objects[i + 1]) = (_objects[i + 1], _objects[i]); }
        else { for (int i = 1; i < _objects.Count; i++) if (_selectedIds.Contains(_objects[i].Id) && !_selectedIds.Contains(_objects[i - 1].Id)) (_objects[i], _objects[i - 1]) = (_objects[i - 1], _objects[i]); }
        Changed(); SelectionChanged?.Invoke();
    }
    public void ResizeImage(int width, int height)
    {
        FinishInlineText(true);
        if (Image == null) return;
        var resized = ImageOperations.Resize(Image, width, height);
        Remember(); double sx = width / (double)Image.PixelWidth, sy = height / (double)Image.PixelHeight;
        foreach (var a in _objects) Scale(a, new Point(), sx, sy);
        Image = resized; Width = width; Height = height; _obscured.Clear(); InvalidateSelectionFrame(); Changed(); SelectionChanged?.Invoke();
    }
    public void Rotate()
    {
        FinishInlineText(true);
        if (Image == null) return;
        var rotated = ImageOperations.RotateClockwise(Image);
        Remember(); double h = Image.PixelHeight;
        foreach (var a in _objects)
        {
            if (a.Tool == EditorTool.ProcessConnector) continue;
            Point Transform(Point p) => new(h - p.Y, p.X);
            if (a.Transform != null || a.Tool == EditorTool.ProcessBlock) { AnnotationTransforms.Append(a, new Matrix(0, 1, -1, 0, h, 0)); continue; }
            if (a.Tool == EditorTool.Image)
            {
                var rect = new Rect(new Point(a.X, a.Y), new Point(a.EndX, a.EndY));
                var centre = Transform(new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2));
                a.X = centre.X - rect.Width / 2; a.Y = centre.Y - rect.Height / 2; a.EndX = a.X + rect.Width; a.EndY = a.Y + rect.Height;
                a.Angle = (a.Angle + 90) % 360; continue;
            }
            var start = Transform(new Point(a.X, a.Y)); var end = Transform(new Point(a.EndX, a.EndY));
            a.X = start.X; a.Y = start.Y; a.EndX = end.X; a.EndY = end.Y;
            a.Points = a.Points.Select(Transform).ToList();
            if (a.ArrowControl1 is Point c1) a.ArrowControl1 = Transform(c1);
            if (a.ArrowControl2 is Point c2) a.ArrowControl2 = Transform(c2);
            if (a.Tool == EditorTool.Text) a.Angle = (a.Angle + 90) % 360;
        }
        Image = rotated; Width = rotated.PixelWidth; Height = rotated.PixelHeight; _obscured.Clear(); InvalidateSelectionFrame(); Changed(); SelectionChanged?.Invoke();
    }
    public void Crop(Rect rectangle)
    {
        if (Image == null) return;
        var rect = ImageOperations.PixelRect(rectangle, Image);
        if (rect.IsEmpty || rect.Width < 2 || rect.Height < 2) return;
        Remember(); Image = new CroppedBitmap(Image, rect); Image.Freeze();
        foreach (var a in _objects) a.Move(-rect.X, -rect.Y);
        Width = rect.Width; Height = rect.Height; _obscured.Clear(); Selected = null; Changed(); SelectionChanged?.Invoke();
    }
    public BitmapSource RenderBitmap()
    {
        if (Image == null) throw new InvalidOperationException(L.T("Сначала сделайте снимок или откройте изображение."));
        _exporting = true; try { return ImageOperations.Render(Image.PixelWidth, Image.PixelHeight, DrawDocument); } finally { _exporting = false; }
    }
    private void Changed(bool publish = true)
    {
        PruneConnections();
        ResetEffectPass();
        foreach (var id in _softText.Keys.Where(id => _objects.All(a => a.Id != id || a.Tool != EditorTool.Text)).ToList()) _softText.Remove(id);
        foreach (var bytes in _imageObjects.Keys.Where(bytes => _objects.All(a => !ReferenceEquals(a.ImagePng, bytes))).ToList()) _imageObjects.Remove(bytes);
        _selectedIds.IntersectWith(_objects.Select(a => a.Id));
        InvalidateVisual();
        if (publish) DocumentChanged?.Invoke();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Image == null) return;
        DrawDocument(dc);
        if (SamplingOverlaysSuppressed) return;
        double line = 1 / Math.Max(0.1, Zoom);
        var accent = (Brush?)TryFindResource("AccentBrush") ?? new SolidColorBrush(Color.FromRgb(38, 222, 208));
        DrawSelection(dc, accent, line);
        DrawDiagramOverlay(dc, accent, line);
        DrawCanvasOverlay(dc, accent, line);
        if (!_dragRect.IsEmpty)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(35, 38, 222, 208)), new Pen(accent, 1.5 * line), _dragRect);
        }
        else if (!RegionSelection.IsEmpty) dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(28, 38, 222, 208)), new Pen(accent, line) { DashStyle = DashStyles.Dash }, RegionSelection);
    }
    private void DrawDocument(DrawingContext dc)
    {
        if (Image == null) return;
        EnsureEffectPass();
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, Image.PixelWidth, Image.PixelHeight)));
        DrawLayerStack(dc, _objects, _objects.Count, true, new Rect(0, 0, Image.PixelWidth, Image.PixelHeight));
        dc.Pop();
    }
    private static SolidColorBrush Brush(string color)
    {
        try { var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); brush.Freeze(); return brush; }
        catch { return Brushes.Crimson; }
    }
    private FormattedText FormatText(Annotation a)
        => FormatText(a, a.FontSize);
    private static FormattedText FormatText(Annotation a, double size)
    {
        var typeface = new Typeface(new FontFamily(a.FontFamily), a.Italic ? FontStyles.Italic : FontStyles.Normal, a.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        return new FormattedText(string.IsNullOrEmpty(a.Text) ? " " : a.Text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, Math.Clamp(size, 0.01, 6000), Brush(a.Color), 1);
    }
    public Rect Bounds(Annotation a) => a.Tool == EditorTool.ProcessConnector ? ConnectorGeometry(a).GetRenderBounds(new Pen(Brush(a.Color), Math.Clamp(a.Thickness, 1, 20) + 8)) : new MatrixTransform(AnnotationTransforms.Full(a)).TransformBounds(LocalBounds(a));
    private Rect LocalBounds(Annotation a)
    {
        Rect bounds = PrimitiveBounds(a);
        if (!bounds.IsEmpty && a.Tool is EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.Line or EditorTool.Pen or EditorTool.Magnify) bounds.Inflate(Math.Clamp(a.Thickness, 1, 80) / 2, Math.Clamp(a.Thickness, 1, 80) / 2);
        return bounds;
    }
    private Rect PrimitiveBounds(Annotation a)
    {
        if (a.Tool == EditorTool.Image)
        {
            var rect = new Rect(new Point(a.X, a.Y), new Point(a.EndX, a.EndY));
            return rect;
        }
        if (a.Tool == EditorTool.Arrow) return AnnotationGeometry.Arrow(a).Bounds;
        if (a.Tool == EditorTool.Text)
        {
            var text = FormatText(a);
            var bounds = new Rect(a.X, a.Y, Math.Max(12, text.WidthIncludingTrailingWhitespace + 8), Math.Max(a.FontSize, text.Height + 6));
            double softness = TextSoftness(a);
            if (a.TextOutline) bounds.Union(text.BuildGeometry(new Point(a.X, a.Y)).GetRenderBounds(OutlinePen(a)));
            if (softness > 0) { var glyphs = text.BuildGeometry(new Point(a.X, a.Y)).Bounds; if (!glyphs.IsEmpty) bounds.Union(glyphs); bounds.Inflate(Math.Ceiling(softness * 2 + 2), Math.Ceiling(softness * 2 + 2)); }
            return bounds;
        }
        if (a.Tool == EditorTool.Step)
        {
            double r = Math.Max(14, a.FontSize * 0.7); return new Rect(a.X - r, a.Y - r, r * 2, r * 2);
        }
        if (a.Tool == EditorTool.Pen && a.Points.Count > 0)
        {
            double x = a.Points.Min(p => p.X), y = a.Points.Min(p => p.Y);
            return new Rect(x, y, Math.Max(1, a.Points.Max(p => p.X) - x), Math.Max(1, a.Points.Max(p => p.Y) - y));
        }
        return new Rect(new Point(a.X, a.Y), new Point(a.EndX, a.EndY));
    }
    private void DrawAnnotation(DrawingContext dc, Annotation a)
    {
        if (a.Tool == EditorTool.ProcessConnector) { DrawConnector(dc, a); return; }
        dc.PushTransform(new MatrixTransform(AnnotationTransforms.Outer(a)));
        try { DrawAnnotationCore(dc, a); } finally { dc.Pop(); }
    }
    private void DrawAnnotationCore(DrawingContext dc, Annotation a)
    {
        Brush color = Brush(a.Color), fill = Brush(a.Fill);
        var pen = new Pen(color, Math.Clamp(a.Thickness, 1, 80)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var start = new Point(a.X, a.Y); var end = new Point(a.EndX, a.EndY); Rect rect = PrimitiveBounds(a);
        switch (a.Tool)
        {
            case EditorTool.Image:
                if (a.ImagePng == null) break;
                if (!_imageObjects.TryGetValue(a.ImagePng, out var fragment)) { fragment = AnnotationAssets.Decode(a.ImagePng); _imageObjects[a.ImagePng] = fragment; }
                var target = new Rect(start, end);
                dc.PushTransform(new RotateTransform(a.Angle, target.X + target.Width / 2, target.Y + target.Height / 2));
                dc.DrawImage(fragment, target); dc.Pop(); break;
            case EditorTool.Rectangle: dc.DrawRectangle(fill, pen, rect); break;
            case EditorTool.ProcessBlock:
                dc.DrawRoundedRectangle(fill, pen, rect, Math.Min(10, rect.Width / 8), Math.Min(10, rect.Height / 8));
                if (a.AutoFitText && !HideEditingText(a) && rect.Width > 0 && rect.Height > 0)
                {
                    var frame = ProcessTextFrame(a, rect);
                    var label = FormatText(a, FitProcessText(a, frame));
                    label.MaxTextWidth = frame.Width; label.TextAlignment = TextAlignment.Center; label.Trimming = TextTrimming.None;
                    dc.PushClip(new RectangleGeometry(frame));
                    DrawSharpText(dc, a, label, new Point(frame.Left, frame.Top + (frame.Height - label.Height) / 2));
                    dc.Pop();
                }
                else if (rect.Width > 24 && rect.Height > 16 && !HideEditingText(a))
                {
                    var label = FormatText(a); label.MaxTextWidth = rect.Width - 24; label.MaxTextHeight = rect.Height - 16; label.TextAlignment = TextAlignment.Center; label.Trimming = TextTrimming.CharacterEllipsis;
                    dc.PushClip(new RectangleGeometry(new Rect(rect.Left + 12, rect.Top + 8, rect.Width - 24, rect.Height - 16)));
                    dc.DrawText(label, new Point(rect.Left + 12, rect.Top + Math.Max(8, (rect.Height - label.Height) / 2))); dc.Pop();
                }
                break;
            case EditorTool.Ellipse: dc.DrawEllipse(fill, pen, new Point(rect.X + rect.Width / 2, rect.Y + rect.Height / 2), rect.Width / 2, rect.Height / 2); break;
            case EditorTool.Line: dc.DrawLine(pen, start, end); break;
            case EditorTool.Arrow:
                dc.DrawGeometry(color, null, AnnotationGeometry.Arrow(a)); break;
            case EditorTool.Pen:
                if (a.Points.Count == 1) dc.DrawEllipse(color, null, a.Points[0], a.Thickness / 2, a.Thickness / 2);
                if (a.Points.Count < 2) break;
                var path = new StreamGeometry();
                using (var g = path.Open()) { g.BeginFigure(a.Points[0], false, false); g.PolyLineTo(a.Points.Skip(1).ToList(), true, false); }
                dc.DrawGeometry(null, pen, path); break;
            case EditorTool.Highlight:
                dc.PushOpacity(0.32); dc.DrawRectangle(color, null, rect); dc.Pop(); break;
            case EditorTool.Text:
                var formatted = FormatText(a);
                dc.PushTransform(new RotateTransform(a.Angle, a.X, a.Y));
                dc.DrawRoundedRectangle(fill, null, new Rect(a.X - 4, a.Y - 2, formatted.WidthIncludingTrailingWhitespace + 10, formatted.Height + 5), 3, 3);
                if (!HideEditingText(a)) DrawTextGlyphs(dc, a, formatted, start);
                dc.Pop(); break;
            case EditorTool.Step:
                double radius = Math.Max(14, a.FontSize * 0.7);
                Pen? outline = a.StepOutlineEnabled == true
                    ? new Pen(Brush(a.TextOutlineColor), a.TextOutlineWidth > 0 && double.IsFinite(a.TextOutlineWidth) ? Math.Clamp(a.TextOutlineWidth, .25, 12) : 1) { LineJoin = PenLineJoin.Round }
                    : null;
                var circle = Brush(a.StepColorsSeparated ? a.Fill : a.Color);
                dc.DrawEllipse(circle, a.StepOutlineEnabled == null ? new Pen(Brushes.White, 2) : null, start, radius, radius);
                if (outline != null) dc.DrawEllipse(null, outline, start, radius - outline.Thickness / 2, radius - outline.Thickness / 2);
                var number = AnnotationGeometry.StepNumber(a);
                if (outline != null) dc.DrawGeometry(null, outline, number);
                dc.DrawGeometry(a.StepColorsSeparated ? color : Brushes.White, null, number);
                break;
            case EditorTool.Pixelate: case EditorTool.Blur:
                DrawRedaction(dc, a, rect); break;
            case EditorTool.Spotlight:
                if (Image == null) break;
                var outside = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, Image.PixelWidth, Image.PixelHeight)), new RectangleGeometry(rect));
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(165, 0, 0, 0)), null, outside); dc.DrawRectangle(null, pen, rect); break;
            case EditorTool.Magnify:
                DrawMagnification(dc, a, rect, pen); break;
        }
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton == MouseButton.Left && BeginPointerInteraction(e.GetPosition(this), Keyboard.Modifiers, e.ClickCount)) e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e); UpdatePointerInteraction(e.GetPosition(this), Keyboard.Modifiers);
    }
    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.ChangedButton == MouseButton.Left && CompletePointerInteraction(e.GetPosition(this), Keyboard.Modifiers)) e.Handled = true;
    }
    private void EndGesture()
    {
        _pointerPending = _pointerDragged = _pointerSequence = false; _pointerHit = null;
        _drawing = _gestureChanged = false; _objectGesture = ObjectGesture.None; _arrowHandle = 0; _before = null; _active = null; _dragRect = Rect.Empty; InvalidateVisual();
    }
    public void CancelGesture()
    {
        _canvasGrip = -1; _canvasPreview = Rect.Empty;
        _linkSource = _linkTarget = null;
        _rewireConnection = null;
        var before = _before; var mode = _objectGesture; bool pointer = _pointerSequence; var region = _pointerRegionBefore;
        bool restore = _drawing || _arrowHandle != 0 || mode is ObjectGesture.Move or ObjectGesture.Resize or ObjectGesture.Rotate;
        EndGesture(); ReleasePointer();
        if (before != null && restore) Restore(before, false);
        else if (mode == ObjectGesture.Marquee) { SetSelectionCore(_marqueeSelectionBefore, null); InvalidateVisual(); SelectionChanged?.Invoke(); }
        if (pointer) { RegionSelection = region; InvalidateVisual(); }
    }
    private Point Clamp(Point p) => new(Math.Clamp(p.X, 0, Math.Max(0, Width - 1)), Math.Clamp(p.Y, 0, Math.Max(0, Height - 1)));
    private static void Scale(Annotation a, Point origin, double sx, double sy)
    {
        if (a.Tool == EditorTool.ProcessConnector) return;
        if (a.Transform != null) { var matrix = Matrix.Identity; matrix.ScaleAt(sx, sy, origin.X, origin.Y); AnnotationTransforms.Append(a, matrix); return; }
        Point Transform(Point p) => new(origin.X + (p.X - origin.X) * sx, origin.Y + (p.Y - origin.Y) * sy);
        var start = Transform(new Point(a.X, a.Y)); var end = Transform(new Point(a.EndX, a.EndY));
        a.X = start.X; a.Y = start.Y; a.EndX = end.X; a.EndY = end.Y;
        a.Points = a.Points.Select(Transform).ToList();
        if (a.ArrowControl1 is Point c1) a.ArrowControl1 = Transform(c1);
        if (a.ArrowControl2 is Point c2) a.ArrowControl2 = Transform(c2);
        a.FontSize = Math.Clamp(a.FontSize * Math.Sqrt(sx * sy), 6, 600); a.Thickness = Math.Clamp(a.Thickness * Math.Sqrt(sx * sy), 1, 80);
    }
}
