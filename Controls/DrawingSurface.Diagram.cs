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
    private Guid? _linkSource, _linkTarget, _hoverBlock;
    private BlockPort _linkSourcePort, _linkTargetPort;
    private Point _linkPointer;
    private Guid? _rewireConnection;
    private bool _rewireSource;
    private Annotation? Block(Guid? id) => _objects.FirstOrDefault(a => a.Id == id && a.Tool == EditorTool.ProcessBlock);
    public Point PortPosition(Annotation block, BlockPort port)
    {
        Rect rect = new(new Point(block.X, block.Y), new Point(block.EndX, block.EndY));
        Point point = port switch { BlockPort.Left => new(rect.Left, rect.Top + rect.Height / 2), BlockPort.Right => new(rect.Right, rect.Top + rect.Height / 2), BlockPort.Top => new(rect.Left + rect.Width / 2, rect.Top), _ => new(rect.Left + rect.Width / 2, rect.Bottom) };
        return AnnotationTransforms.Full(block).Transform(point);
    }
    private Vector PortNormal(Annotation block, BlockPort port)
    {
        Vector normal = port switch { BlockPort.Left => new(-1, 0), BlockPort.Right => new(1, 0), BlockPort.Top => new(0, -1), _ => new(0, 1) };
        normal = AnnotationTransforms.Full(block).Transform(normal); if (normal.Length > 0) normal.Normalize(); return normal;
    }
    private static Rect ProcessTextFrame(Annotation block, Rect bounds)
    {
        double stroke = Math.Clamp(block.Thickness, 1, 80) / 2;
        double x = Math.Min(bounds.Width / 4, 10 + stroke);
        double y = Math.Min(bounds.Height / 4, 6 + stroke);
        return new Rect(bounds.X + x, bounds.Y + y, bounds.Width - 2 * x, bounds.Height - 2 * y);
    }

    internal static double FitProcessText(Annotation block, Rect frame)
    {
        if (string.IsNullOrWhiteSpace(block.Text)) return Math.Clamp(block.FontSize, 6, 600);
        const double referenceSize = 64;
        var text = FormatText(block, referenceSize);
        double effects = OutlineWidth(block) + TextSoftness(block) * 4;
        double widthScale = Math.Max(.01, frame.Width - effects) / Math.Max(1, text.WidthIncludingTrailingWhitespace + Math.Max(0, text.OverhangLeading) + Math.Max(0, text.OverhangTrailing));
        double heightScale = Math.Max(.01, frame.Height - effects) / Math.Max(1, text.Height + Math.Max(0, text.OverhangAfter));
        return Math.Clamp(referenceSize * Math.Min(widthScale, heightScale) * .99, .01, 600);
    }
    private void DrawProcessLabel(DrawingContext dc, Annotation block, Rect bounds)
    {
        if (HideEditingText(block) || bounds.Width <= 0 || bounds.Height <= 0) return;
        if (!block.AutoFitText && (bounds.Width <= 24 || bounds.Height <= 16)) return;
        var frame = block.AutoFitText ? ProcessTextFrame(block, bounds) : new Rect(bounds.Left + 12, bounds.Top + 8, bounds.Width - 24, bounds.Height - 16);
        double size = block.AutoFitText ? FitProcessText(block, frame) : block.FontSize;
        var label = FormatText(block, size);
        label.MaxTextWidth = frame.Width;
        label.TextAlignment = TextAlignment.Center;
        label.Trimming = block.AutoFitText ? TextTrimming.None : TextTrimming.CharacterEllipsis;
        if (!block.AutoFitText) label.MaxTextHeight = frame.Height;
        dc.PushClip(new RectangleGeometry(frame));
        DrawTextGlyphs(dc, block, label, new Point(frame.Left, frame.Top + Math.Max(0, (frame.Height - label.Height) / 2)), size);
        dc.Pop();
    }
    private (Annotation Block, BlockPort Port)? HitPort(Point point)
    {
        foreach (var block in _objects.Where(a => a.Tool == EditorTool.ProcessBlock).Reverse())
            foreach (BlockPort port in Enum.GetValues<BlockPort>()) if ((point - PortPosition(block, port)).Length <= 7 / Math.Max(0.05, Zoom)) return (block, port);
        return null;
    }
    internal bool BeginDiagramInteraction(Point point, bool capture = true)
    {
        if (Selected?.Tool == EditorTool.ProcessConnector && HitConnectionEnd(point) is int end && end > 0)
        {
            var edge = Selected; _rewireConnection = edge.Id; _rewireSource = end == 1;
            _linkSource = _rewireSource ? edge.TargetBlockId : edge.SourceBlockId;
            _linkSourcePort = _rewireSource ? edge.TargetPort : edge.SourcePort;
            _linkTarget = _rewireSource ? edge.SourceBlockId : edge.TargetBlockId;
            _linkTargetPort = _rewireSource ? edge.SourcePort : edge.TargetPort; _linkPointer = point;
            if (capture) { Focus(); CaptureMouse(); } InvalidateVisual(); return true;
        }
        if (Tool is not (EditorTool.Select or EditorTool.ProcessBlock or EditorTool.ProcessConnector)) return false;
        var port = HitPort(point);
        if (port == null && Tool == EditorTool.ProcessConnector &&
            _objects.LastOrDefault(a => a.Tool == EditorTool.ProcessBlock && Bounds(a).Contains(point)) is { } block)
            port = (block, NearestPort(block, point));
        if (port is not { } hit) return false;
        _rewireConnection = null;
        _linkSource = hit.Block.Id; _linkSourcePort = hit.Port; _linkTarget = null; _linkPointer = point; Select(hit.Block);
        if (capture) { Focus(); CaptureMouse(); } InvalidateVisual(); return true;
    }
    internal void UpdateDiagramInteraction(Point point)
    {
        if (_linkSource == null) return;
        _linkPointer = point;
        var port = HitPort(point);
        var target = port.HasValue && port.Value.Block.Id != _linkSource ? port.Value.Block : _objects.LastOrDefault(a => a.Tool == EditorTool.ProcessBlock && a.Id != _linkSource && Bounds(a).Contains(point));
        _linkTarget = target?.Id;
        if (target != null) _linkTargetPort = port.HasValue && port.Value.Block.Id == target.Id ? port.Value.Port : NearestPort(target, point);
        InvalidateVisual();
    }
    private BlockPort NearestPort(Annotation block, Point point) =>
        Enum.GetValues<BlockPort>().MinBy(port => (point - PortPosition(block, port)).LengthSquared);
    internal Annotation? CompleteDiagramInteraction()
    {
        if (_linkSource == null) return null;
        var source = _linkSource; var target = _linkTarget; var sp = _linkSourcePort; var tp = _linkTargetPort; Guid? rewire = _rewireConnection; bool start = _rewireSource;
        _linkSource = _linkTarget = null; _rewireConnection = null; ReleasePointer(); InvalidateVisual();
        if (rewire.HasValue)
        {
            var edge = _objects.FirstOrDefault(a => a.Id == rewire); if (edge == null || !target.HasValue) return null;
            ReconnectEnd(edge, start, target.Value, tp); return edge;
        }
        return target.HasValue ? ConnectBlocks(source!.Value, target.Value, sp, tp) : null;
    }
    private int HitConnectionEnd(Point point)
    {
        if (Selected?.Tool != EditorTool.ProcessConnector) return 0;
        var source = Block(Selected.SourceBlockId); var target = Block(Selected.TargetBlockId); if (source == null || target == null) return 0;
        double radius = 8 / Math.Max(.05, Zoom);
        if ((point - PortPosition(source, Selected.SourcePort)).Length <= radius) return 1;
        return (point - PortPosition(target, Selected.TargetPort)).Length <= radius ? 2 : 0;
    }
    internal bool ReconnectEnd(Annotation edge, bool start, Guid blockId, BlockPort port)
    {
        Guid? fixedId = start ? edge.TargetBlockId : edge.SourceBlockId;
        if (edge.Tool != EditorTool.ProcessConnector || !_objects.Contains(edge) || Block(blockId) == null || fixedId == blockId) return false;
        if ((start ? edge.SourceBlockId : edge.TargetBlockId) == blockId && (start ? edge.SourcePort : edge.TargetPort) == port) return false;
        Remember();
        if (start) { edge.SourceBlockId = blockId; edge.SourcePort = port; } else { edge.TargetBlockId = blockId; edge.TargetPort = port; }
        Selected = edge; Changed(); SelectionChanged?.Invoke(); return true;
    }
    public Annotation ConnectBlocks(Guid sourceId, Guid targetId, BlockPort sourcePort = BlockPort.Right, BlockPort targetPort = BlockPort.Left)
    {
        if (sourceId == targetId || Block(sourceId) == null || Block(targetId) == null) throw new ArgumentException(L.T("Связь должна соединять два разных блока процесса."));
        var connector = NewObject(EditorTool.ProcessConnector, new Point());
        connector.Color = Block(sourceId)!.ConnectorColor ?? connector.Color;
        connector.ConnectorColor = connector.Color;
        connector.SourceBlockId = sourceId; connector.TargetBlockId = targetId; connector.SourcePort = sourcePort; connector.TargetPort = targetPort;
        Remember(); _objects.Insert(0, connector); Selected = connector; Changed(); SelectionChanged?.Invoke(); return connector;
    }
    private void PruneConnections() => _objects.RemoveAll(a => a.Tool == EditorTool.ProcessConnector && (a.SourceBlockId == a.TargetBlockId || Block(a.SourceBlockId) == null || Block(a.TargetBlockId) == null));
    internal void SetConnectorColor(string color)
    {
        string hex = ((Color)ColorConverter.ConvertFromString(color)).ToString();
        var blocks = SelectedObjects.Where(a => a.Tool == EditorTool.ProcessBlock).ToArray();
        var ids = blocks.Select(a => a.Id).ToHashSet();
        var edges = _objects.Where(a => a.Tool == EditorTool.ProcessConnector && (IsSelected(a) || a.SourceBlockId.HasValue && ids.Contains(a.SourceBlockId.Value))).ToArray();
        bool changed = blocks.Any(a => (a.ConnectorColor ?? a.Color) != hex) || edges.Any(a => a.Color != hex);
        if (SelectionCount == 0)
        {
            StoreCurrentDefaults();
            _drawingDefaults.Tools[EditorTool.ProcessBlock].ConnectorColor = hex;
            _drawingDefaults.Tools[EditorTool.ProcessConnector].Color = hex;
            if (_drawingDefaults.SharedColors) _drawingDefaults.CommonConnectorColor = hex;
            LoadCurrentDefaults(); DrawingDefaultsChanged?.Invoke(); SelectionChanged?.Invoke(); return;
        }
        if (!changed) return;
        Remember(); foreach (var block in blocks) block.ConnectorColor = hex;
        foreach (var edge in edges) { edge.Color = hex; edge.ConnectorColor = hex; }
        Changed(); SelectionChanged?.Invoke();
    }
    private List<Point> ConnectionPoints(Annotation connection)
    {
        var source = Block(connection.SourceBlockId); var target = Block(connection.TargetBlockId);
        if (source == null || target == null) return new();
        Point a = PortPosition(source, connection.SourcePort), b = PortPosition(target, connection.TargetPort);
        Vector na = PortNormal(source, connection.SourcePort), nb = PortNormal(target, connection.TargetPort);
        double lead = Math.Min(28, Math.Max(12, (b - a).Length / 4)); Point p = a + na * lead, q = b + nb * lead;
        var points = new List<Point> { a, p };
        bool horizontalA = Math.Abs(na.X) >= Math.Abs(na.Y), horizontalB = Math.Abs(nb.X) >= Math.Abs(nb.Y);
        if (horizontalA && horizontalB) { double x = (p.X + q.X) / 2; points.Add(new Point(x, p.Y)); points.Add(new Point(x, q.Y)); }
        else if (!horizontalA && !horizontalB) { double y = (p.Y + q.Y) / 2; points.Add(new Point(p.X, y)); points.Add(new Point(q.X, y)); }
        else points.Add(horizontalA ? new Point(q.X, p.Y) : new Point(p.X, q.Y));
        points.Add(q); points.Add(b); return points.Where((point, i) => i == 0 || (point - points[i - 1]).Length > 0.01).ToList();
    }
    private static Geometry RoundedPath(IReadOnlyList<Point> points)
    {
        var geometry = new StreamGeometry(); if (points.Count < 2) return geometry;
        using (var context = geometry.Open())
        {
            context.BeginFigure(points[0], false, false);
            for (int i = 1; i < points.Count - 1; i++)
            {
                Vector before = points[i - 1] - points[i], after = points[i + 1] - points[i];
                double radius = Math.Min(10, Math.Min(before.Length, after.Length) / 2);
                if (radius < 0.01) continue; before.Normalize(); after.Normalize();
                context.LineTo(points[i] + before * radius, true, false); context.QuadraticBezierTo(points[i], points[i] + after * radius, true, false);
            }
            context.LineTo(points[^1], true, false);
        }
        geometry.Freeze(); return geometry;
    }
    public Geometry ConnectorGeometry(Annotation connection) => RoundedPath(ConnectionPoints(connection));
    private void DrawConnector(DrawingContext dc, Annotation connection)
    {
        var points = ConnectionPoints(connection); if (points.Count < 2) return;
        var colour = Brush(connection.Color); double width = Math.Clamp(connection.Thickness, 1, 80);
        dc.DrawGeometry(null, new Pen(colour, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, RoundedPath(points));
        Point end = points[^1]; Vector direction = end - points[^2];
        double length = Math.Min(Math.Max(10, width * 3), Math.Max(10, direction.Length * 1.5));
        direction.Normalize(); Vector normal = new(-direction.Y, direction.X);
        var head = new StreamGeometry();
        using (var ctx = head.Open()) { ctx.BeginFigure(end, true, true); ctx.LineTo(end - direction * length + normal * length * 0.45, true, false); ctx.LineTo(end - direction * length - normal * length * 0.45, true, false); }
        dc.DrawGeometry(colour, null, head);
    }
    private void DrawDiagramOverlay(DrawingContext dc, Brush accent, double line)
    {
        if (Selected?.Tool == EditorTool.ProcessConnector)
        {
            var from = Block(Selected.SourceBlockId); var to = Block(Selected.TargetBlockId);
            if (from != null) dc.DrawEllipse(Brushes.White, new Pen(accent, 1.5 * line), PortPosition(from, Selected.SourcePort), 5 * line, 5 * line);
            if (to != null) dc.DrawEllipse(Brushes.White, new Pen(accent, 1.5 * line), PortPosition(to, Selected.TargetPort), 5 * line, 5 * line);
        }
        var block = Block(_linkTarget ?? _linkSource ?? _hoverBlock) ?? (Selected?.Tool == EditorTool.ProcessBlock ? Selected : null);
        if (block != null && Tool is EditorTool.Select or EditorTool.ProcessBlock or EditorTool.ProcessConnector)
            foreach (BlockPort port in Enum.GetValues<BlockPort>()) dc.DrawEllipse(Brushes.White, new Pen(accent, 1.4 * line), PortPosition(block, port), 4.5 * line, 4.5 * line);
        if (_linkSource is Guid source && Block(source) is Annotation origin)
        {
            Point end = _linkTarget is Guid target && Block(target) is Annotation destination ? PortPosition(destination, _linkTargetPort) : _linkPointer;
            dc.DrawLine(new Pen(accent, 2 * line) { DashStyle = DashStyles.Dash }, PortPosition(origin, _linkSourcePort), end);
            if (_linkTarget.HasValue && block != null) dc.DrawRoundedRectangle(null, new Pen(accent, 2 * line), Bounds(block), 8, 8);
        }
    }
    private IReadOnlyList<Annotation> CopyObjectsWithConnections()
    {
        var ids = _selectedIds.ToHashSet();
        foreach (var edge in SelectedObjects.Where(a => a.Tool == EditorTool.ProcessConnector)) { if (edge.SourceBlockId.HasValue) ids.Add(edge.SourceBlockId.Value); if (edge.TargetBlockId.HasValue) ids.Add(edge.TargetBlockId.Value); }
        foreach (var edge in _objects.Where(a => a.Tool == EditorTool.ProcessConnector && a.SourceBlockId.HasValue && a.TargetBlockId.HasValue && ids.Contains(a.SourceBlockId.Value) && ids.Contains(a.TargetBlockId.Value))) ids.Add(edge.Id);
        return _objects.Where(a => ids.Contains(a.Id)).ToList();
    }
    private void NormaliseBlocks()
    {
        foreach (var block in SelectedObjects.Where(a => a.Tool == EditorTool.ProcessBlock && a.Transform != null))
        {
            var matrix = AnnotationTransforms.Full(block); double sx = XScale(matrix), sy = YScale(matrix);
            var rect = new Rect(new Point(block.X, block.Y), new Point(block.EndX, block.EndY)); var origin = matrix.Transform(rect.TopLeft);
            block.X = block.Y = 0; block.EndX = rect.Width * sx; block.EndY = rect.Height * sy;
            matrix.M11 /= sx; matrix.M12 /= sx; matrix.M21 /= sy; matrix.M22 /= sy; matrix.OffsetX = origin.X; matrix.OffsetY = origin.Y;
            block.Angle = 0; block.Transform = AffineTransform.From(matrix);
        }
    }
}
