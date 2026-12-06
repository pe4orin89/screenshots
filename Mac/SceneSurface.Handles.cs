using Avalonia;
using Avalonia.Media;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class SceneSurface
{
    private enum ObjectHandle { None, Start, End, Bend, EllipseEdge }
    private ObjectHandle objectHandle;
    private const double EllipseEdge = .8535533905932738;
    private static readonly Pen HandleStroke = new(new SolidColorBrush(Avalonia.Media.Color.Parse("#FF28313D")), 1.25);
    private static readonly Pen SelectionWhite = new(Brushes.White, 2);
    private static readonly Pen SelectionDash = new(HandleStroke.Brush, 1, new DashStyle(new[] { 4d, 4d }, 0));

    private bool ObjectHandlesEnabled => Tool is not (Tool.RegionSelect or Tool.Crop or Tool.ProcessConnector or Tool.CanvasResize);

    private static void Dot(DrawingContext context, Point point, double radius = 3.5) =>
        context.DrawEllipse(Brushes.White, HandleStroke, point, radius, radius);

    private static void OutlineArea(DrawingContext context, Rect rect)
    {
        context.DrawRectangle(null, SelectionWhite, rect);
        context.DrawRectangle(null, SelectionDash, rect);
    }

    private void DrawObjectHandles(DrawingContext context)
    {
        if (Region is Box area)
        {
            OutlineArea(context, new Rect(area.X * Zoom, area.Y * Zoom, area.Width * Zoom, area.Height * Zoom));
            return;
        }
        if (DrawGroupSelection(context) || !ObjectHandlesEnabled || editing != null || DisplayedSelection is not { } selected) return;
        foreach (var (kind, point) in ObjectHandles(selected))
            Dot(context, ViewPoint(point), kind == ObjectHandle.None ? 2.5 : 3.5);
    }

    private IEnumerable<(ObjectHandle Kind, Pt Position)> ObjectHandles(Mark mark)
    {
        var displayed = Document.ResolveArrow(mark);
        foreach (var (kind, point) in LocalObjectHandles(displayed))
            yield return (kind, displayed.Tool == Tool.ProcessConnector ? point : displayed.ToCanvas(point));
    }

    private IEnumerable<(ObjectHandle Kind, Pt Position)> LocalObjectHandles(Mark mark)
    {
        switch (mark.Tool)
        {
            case Tool.Arrow:
                var arrow = mark;
                yield return (mark.SourceBlockId == null ? ObjectHandle.Start : ObjectHandle.None, new Pt(arrow.X, arrow.Y));
                yield return (mark.TargetBlockId == null ? ObjectHandle.End : ObjectHandle.None, new Pt(arrow.EndX, arrow.EndY));
                if (mark.SourceBlockId == null && (new Pt(arrow.EndX - arrow.X, arrow.EndY - arrow.Y)).Length * Zoom > 26)
                    yield return (ObjectHandle.Bend, RenderEngine.ArrowMidpoint(arrow));
                break;
            case Tool.Line:
                yield return (ObjectHandle.Start, new Pt(mark.X, mark.Y));
                yield return (ObjectHandle.End, new Pt(mark.EndX, mark.EndY));
                break;
            case Tool.Ellipse:
                var start = new Pt(mark.X, mark.Y);
                yield return (ObjectHandle.EllipseEdge, start + (new Pt(mark.EndX, mark.EndY) - start) * EllipseEdge);
                break;
            case Tool.Text:
                yield return (ObjectHandle.None, new Pt(mark.X, mark.Y));
                break;
            case Tool.Step:
                yield return (ObjectHandle.None, new Pt(mark.X + mark.Bounds().Width / 2, mark.Y));
                break;
            case Tool.Pen:
                if (mark.Points.Count > 0)
                {
                    yield return (ObjectHandle.None, mark.Points[0]);
                    if (mark.Points.Count > 1) yield return (ObjectHandle.None, mark.Points[^1]);
                }
                break;
            case Tool.ProcessConnector:
                var source = Document.Objects.Find(item => item.Id == mark.SourceBlockId);
                var target = Document.Objects.Find(item => item.Id == mark.TargetBlockId);
                if (source != null) yield return (ObjectHandle.None, source.BlockPort(mark.SourcePort));
                if (target != null) yield return (ObjectHandle.None, target.BlockPort(mark.TargetPort));
                break;
            default:
                yield return (ObjectHandle.End, new Pt(mark.EndX, mark.EndY));
                break;
        }
    }

    private ObjectHandle HitObjectHandle(Pt point, Mark selected)
    {
        double nearest = 9 / Zoom;
        ObjectHandle found = ObjectHandle.None;
        foreach (var (kind, position) in ObjectHandles(selected))
        {
            double distance = (point - position).Length;
            if (kind == ObjectHandle.None || distance >= nearest) continue;
            nearest = distance;
            found = kind;
        }
        return found;
    }

    private void MoveObjectHandle(Mark mark, Pt point)
    {
        point = mark.FromCanvas(point);
        switch (objectHandle)
        {
            case ObjectHandle.Start:
                mark.X = point.X;
                mark.Y = point.Y;
                break;
            case ObjectHandle.End:
                mark.EndX = point.X;
                mark.EndY = point.Y;
                break;
            case ObjectHandle.EllipseEdge:
                mark.EndX = mark.X + (point.X - mark.X) / EllipseEdge;
                mark.EndY = mark.Y + (point.Y - mark.Y) / EllipseEdge;
                break;
            case ObjectHandle.Bend:
                var delta = new Pt(mark.EndX - mark.X, mark.EndY - mark.Y);
                var offset = point - new Pt((mark.X + mark.EndX) / 2, (mark.Y + mark.EndY) / 2);
                mark.ArrowCurve = (offset.Y * delta.X - offset.X * delta.Y) / Math.Max(1, .75 * delta.Length * delta.Length);
                mark.ArrowControl1 = mark.ArrowControl2 = null;
                break;
        }
    }
}
