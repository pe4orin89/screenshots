using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class SceneSurface
{
    private sealed record OriginalMark(Mark Mark, Affine? Transform, Pt ArrowEnd);
    private sealed record GroupGesture(Pt Start, Box? Frame, int Grip, OriginalMark[] Marks, Guid[] InitialSelection)
    {
        internal bool Started { get; set; }
        internal Pt? LastPoint { get; set; }
    }
    private GroupGesture? groupGesture;
    private Box? marquee;
    private static bool SelectableObject(Mark mark) => !mark.IsScreenshotLayer && mark.Tool != Tool.ProcessConnector;

    public void SelectAllObjects()
    {
        Tool = Tool.Select;
        ClearRegion();
        Document.SelectMany(Document.Objects.Where(SelectableObject).Select(mark => mark.Id));
        Rebuild();
        Changed?.Invoke();
    }

    private Mark[] GroupMarks()
    {
        var ids = Document.SelectedIds.ToHashSet();
        foreach (var edge in Document.SelectedObjects.Where(mark => mark.Tool == Tool.ProcessConnector))
        {
            if (edge.SourceBlockId is Guid source) ids.Add(source);
            if (edge.TargetBlockId is Guid target) ids.Add(target);
        }
        return Document.Objects.Where(mark => ids.Contains(mark.Id) && SelectableObject(mark)).ToArray();
    }

    internal Box? GroupBounds()
    {
        if (Document.SelectedIds.Count < 2) return null;
        var items = GroupMarks().Select(BoundsOf).ToArray();
        if (items.Length == 0) return null;
        double left = items.Min(b => b.X), top = items.Min(b => b.Y);
        return new(left, top, Math.Max(1, items.Max(b => b.X + b.Width) - left),
            Math.Max(1, items.Max(b => b.Y + b.Height) - top));
    }

    private static Pt[] SelectionGrips(Box box)
    {
        double x = box.X, y = box.Y, right = x + box.Width, bottom = y + box.Height;
        double middleX = x + box.Width / 2, middleY = y + box.Height / 2;
        return [new(x, y), new(middleX, y), new(right, y), new(right, middleY),
            new(right, bottom), new(middleX, bottom), new(x, bottom), new(x, middleY)];
    }

    private bool DrawGroupSelection(DrawingContext context)
    {
        if (Tool != Tool.Select || editing != null) return false;
        if (marquee is Box selection)
        {
            OutlineArea(context, new Rect(selection.X * Zoom, selection.Y * Zoom, selection.Width * Zoom, selection.Height * Zoom));
            return true;
        }
        if (GroupBounds() is not Box frame) return false;
        OutlineArea(context, new Rect(frame.X * Zoom, frame.Y * Zoom, frame.Width * Zoom, frame.Height * Zoom));
        foreach (Pt grip in SelectionGrips(frame)) Dot(context, ViewPoint(grip));
        return true;
    }

    private bool BeginGroupGesture(PointerPressedEventArgs e, Mark? hit)
    {
        if (Tool != Tool.Select) return false;
        bool extending = (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Shift)) != 0;
        if (GroupBounds() is Box frame)
        {
            Pt[] grips = SelectionGrips(frame);
            int grip = Enumerable.Range(0, grips.Length).MinBy(index => (grips[index] - down).Length);
            if (!e.KeyModifiers.HasFlag(KeyModifiers.Meta) && (grips[grip] - down).Length * Zoom < 9)
            {
                groupGesture = new(down, frame, grip, OriginalMarks(), []);
                e.Pointer.Capture(this);
                return true;
            }
            if (!extending && (hit == null ? frame.Contains(down) : Document.SelectedIds.Contains(hit.Id)))
            {
                groupGesture = new(down, frame, -1, OriginalMarks(), []);
                e.Pointer.Capture(this);
                return true;
            }
        }
        if (extending && hit != null)
        {
            Document.ToggleSelected(hit.Id);
            ClearRegion();
            Changed?.Invoke();
            return true;
        }
        if (hit != null || Document.Selected is Mark single && HitObjectHandle(down, single) != ObjectHandle.None ||
            HitBlock(down) is Mark block && (block.BlockPort(NearestPort(block, down)) - down).Length * Zoom <= 7) return false;

        groupGesture = new(down, null, -1, [], extending ? Document.SelectedIds.ToArray() : []);
        if (!extending) Document.SelectedId = null;
        ClearRegion();
        e.Pointer.Capture(this);
        return true;
    }

    private OriginalMark[] OriginalMarks() => GroupMarks().Select(mark =>
        new OriginalMark(mark, mark.Transform, mark.ToCanvas(new(mark.EndX, mark.EndY)))).ToArray();

    private static void ApplyGroupTransform(OriginalMark[] originals, Affine transform)
    {
        foreach (var item in originals)
        {
            var mark = item.Mark;
            if (mark.Tool == Tool.Arrow && mark.SourceBlockId != null)
            {
                var end = transform.Map(item.ArrowEnd);
                mark.EndX = end.X; mark.EndY = end.Y;
                mark.Transform = null; mark.Angle = 0;
            }
            else mark.Transform = transform.After(item.Transform);
        }
    }

    private static Affine ScaleFrame(Box source, Box target)
    {
        double sx = target.Width / source.Width, sy = target.Height / source.Height;
        return new() { M11 = sx, M22 = sy, OffsetX = target.X - source.X * sx, OffsetY = target.Y - source.Y * sy };
    }

    internal void TransformGroup(double width, double height, double turn)
    {
        if (GroupBounds() is not Box frame) return;
        var center = new Pt(frame.X + frame.Width / 2, frame.Y + frame.Height / 2);
        var target = new Box(center.X - width / 2, center.Y - height / 2, width, height);
        Document.Remember();
        ApplyGroupTransform(OriginalMarks(), Affine.Rotate(center, turn).After(ScaleFrame(frame, target)));
        Rebuild();
        Changed?.Invoke();
    }

    private bool UpdateGroupGesture(Pt point, KeyModifiers modifiers)
    {
        if (groupGesture is not { } gesture) return false;
        gesture.LastPoint = point;
        Pt delta = point - gesture.Start;
        if (!gesture.Started && delta.Length * Zoom < 5) return true;
        if (gesture.Frame == null)
        {
            gesture.Started = true;
            marquee = Box.Between(gesture.Start, point);
            InvalidateVisual();
            return true;
        }
        if (!gesture.Started) Document.Remember();
        gesture.Started = true;
        Box frame = gesture.Frame.Value;
        Affine transform = gesture.Grip < 0 ? new() { OffsetX = delta.X, OffsetY = delta.Y }
            : ScaleFrame(frame, ResizeGeometry.Drag(frame, gesture.Grip, SelectionGrips(frame)[gesture.Grip] + delta,
                modifiers.HasFlag(KeyModifiers.Shift)));
        ApplyGroupTransform(gesture.Marks, transform);
        Rebuild();
        return true;
    }

    private bool CompleteGroupGesture(PointerReleasedEventArgs e)
    {
        if (groupGesture is not { } gesture) return false;
        var point = World(e.GetPosition(this));
        if (point != gesture.LastPoint) UpdateGroupGesture(point, e.KeyModifiers);
        if (marquee is Box area)
        {
            var inside = Document.Objects.Where(SelectableObject).Where(mark =>
            {
                Box bounds = BoundsOf(mark);
                return area.Contains(new(bounds.X, bounds.Y)) && area.Contains(new(bounds.X + bounds.Width, bounds.Y + bounds.Height));
            });
            Document.SelectMany(gesture.InitialSelection.Concat(inside.Select(mark => mark.Id)));
        }
        ClearGroupGesture();
        e.Pointer.Capture(null);
        Changed?.Invoke();
        return true;
    }

    private void ClearGroupGesture()
    {
        groupGesture = null;
        marquee = null;
        InvalidateVisual();
    }
}
