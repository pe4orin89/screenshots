using Avalonia;
using Avalonia.Media;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class SceneSurface
{
    private enum ObjectHandle
    {
        None, Start, End, BendFirst, BendSecond, EllipseEdge, Rotate,
        ImageTopLeft, ImageTop, ImageTopRight, ImageRight, ImageBottomRight, ImageBottom, ImageBottomLeft, ImageLeft
    }
    private ObjectHandle objectHandle;
    private Pt objectGripOffset;
    private Affine objectGripTransform = new();
    private double objectStartAngle;
    private Box objectGripBounds;
    private Pt objectStart;
    private Pt objectEnd;
    private Pt lastObjectGripPoint;

    private bool CanRotate(Mark mark) => Tool == Tool.Select && mark.Tool != Tool.ProcessConnector &&
        mark.SourceBlockId == null;
    private const double EllipseEdge = .8535533905932738;
    private static readonly Pen HandleStroke = new(new SolidColorBrush(Avalonia.Media.Color.Parse("#FF28313D")), 1.25);
    private static readonly Pen SelectionWhite = new(Brushes.White, 2);
    private static readonly Pen SelectionDash = new(HandleStroke.Brush, 1, new DashStyle(new[] { 4d, 4d }, 0));

    private bool ObjectHandlesEnabled => Tool is not (Tool.RegionSelect or Tool.Crop or Tool.RemoveStrip or Tool.CanvasResize);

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
        foreach (var (kind, point) in ObjectPathHandles(selected))
            Dot(context, ViewPoint(point), kind == ObjectHandle.None ? 2.5 : 3.5);
        if (CanRotate(selected)) DrawRotationGrip(context, selected.Bounds(), selected.FullTransform());
    }

    private IEnumerable<(ObjectHandle Kind, Pt Position)> ObjectPathHandles(Mark mark)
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
                if (mark.SourceBlockId == null && (mark.ToCanvas(new(arrow.EndX, arrow.EndY)) -
                    mark.ToCanvas(new(arrow.X, arrow.Y))).Length * Zoom > 30)
                {
                    yield return (ObjectHandle.BendFirst, RenderEngine.ArrowPoint(arrow, 1d / 3));
                    yield return (ObjectHandle.BendSecond, RenderEngine.ArrowPoint(arrow, 2d / 3));
                }
                break;
            case Tool.Line:
                yield return (ObjectHandle.Start, new Pt(mark.X, mark.Y));
                yield return (ObjectHandle.End, new Pt(mark.EndX, mark.EndY));
                break;
            case Tool.Ellipse:
                var start = new Pt(mark.X, mark.Y);
                yield return (ObjectHandle.EllipseEdge, start + (new Pt(mark.EndX, mark.EndY) - start) * EllipseEdge);
                break;
            case Tool.Image:
                var imageBounds = mark.Bounds();
                for (int grip = 0; grip < 8; grip++)
                    yield return ((ObjectHandle)((int)ObjectHandle.ImageTopLeft + grip), Grip(imageBounds, grip));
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
        foreach (var (kind, position) in ObjectPathHandles(selected))
        {
            double distance = (point - position).Length;
            if (kind == ObjectHandle.None || distance >= nearest) continue;
            nearest = distance;
            found = kind;
        }
        if (CanRotate(selected) && (point - RotationPoint(selected.Bounds(), selected.FullTransform())).Length < nearest)
            return ObjectHandle.Rotate;
        return found;
    }

    private void BeginObjectHandle(Mark mark, ObjectHandle handle, Pt pointer)
    {
        objectHandle = handle;
        objectGripTransform = mark.FullTransform();
        objectGripBounds = mark.Bounds();
        objectStart = new Pt(mark.X, mark.Y);
        objectEnd = new Pt(mark.EndX, mark.EndY);
        lastObjectGripPoint = pointer;
        if (handle == ObjectHandle.Rotate)
            objectStartAngle = Direction(objectGripTransform.Map(mark.Bounds().Center), pointer);
        else
        {
            var position = ObjectPathHandles(mark).First(item => item.Kind == handle).Position;
            objectGripOffset = objectGripTransform.Unmap(pointer) - objectGripTransform.Unmap(position);
        }
    }

    private void MoveObjectHandle(Mark mark, Pt pointer, bool shift)
    {
        lastObjectGripPoint = pointer;
        if (objectHandle == ObjectHandle.Rotate)
        {
            var center = objectGripTransform.Map(mark.Bounds().Center);
            double degrees = Turn(Direction(center, pointer) - objectStartAngle, shift);
            mark.Angle = 0;
            mark.Transform = Affine.Rotate(center, degrees).After(objectGripTransform);
            return;
        }

        if (mark.Angle != 0)
        {
            mark.Angle = 0;
            mark.Transform = objectGripTransform;
        }
        var point = objectGripTransform.Unmap(pointer) - objectGripOffset;
        if (objectHandle is >= ObjectHandle.ImageTopLeft and <= ObjectHandle.ImageLeft)
        {
            int grip = (int)objectHandle - (int)ObjectHandle.ImageTopLeft;
            mark.SetImageBounds(ResizeGeometry.Drag(objectGripBounds, grip, point, shift));
            return;
        }
        switch (objectHandle)
        {
            case ObjectHandle.Start:
                if (mark.ArrowControl1 is Pt first) mark.ArrowControl1 = first + point - new Pt(mark.X, mark.Y);
                mark.X = point.X;
                mark.Y = point.Y;
                break;
            case ObjectHandle.End:
                if (shift && mark.Tool is Tool.Rectangle or Tool.ProcessBlock or Tool.Highlight)
                    point = ConstrainObjectCorner(point);
                if (mark.ArrowControl2 is Pt second) mark.ArrowControl2 = second + point - new Pt(mark.EndX, mark.EndY);
                mark.EndX = point.X;
                mark.EndY = point.Y;
                break;
            case ObjectHandle.EllipseEdge:
                var corner = objectStart + (point - objectStart) * (1 / EllipseEdge);
                if (shift) corner = ConstrainObjectCorner(corner);
                mark.EndX = corner.X;
                mark.EndY = corner.Y;
                break;
            case ObjectHandle.BendFirst:
            case ObjectHandle.BendSecond:
                bool firstGrip = objectHandle == ObjectHandle.BendFirst;
                var curve = RenderEngine.ArrowControlPoints(mark);
                var delta = (point - RenderEngine.ArrowPoint(mark, firstGrip ? 1d / 3 : 2d / 3)) * (9d / 4);
                mark.ArrowControl1 = firstGrip ? curve.Control1 + delta : curve.Control1;
                mark.ArrowControl2 = firstGrip ? curve.Control2 : curve.Control2 + delta;
                break;
        }
    }
    private Pt ConstrainObjectCorner(Pt corner)
    {
        if (objectGripBounds.Width == 0 || objectGripBounds.Height == 0) return corner;
        bool right = objectEnd.X >= objectStart.X, bottom = objectEnd.Y >= objectStart.Y;
        int grip = (right, bottom) switch { (true, true) => 4, (true, false) => 2, (false, true) => 6, _ => 0 };
        return Grip(ResizeGeometry.Drag(objectGripBounds, grip, corner, proportional: true), grip);
    }
}
