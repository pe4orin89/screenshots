namespace Screenshots.Mac.Core;

public static class BlockConnection
{
    private const double Clearance = 16;

    private static Pt Outward(int port) => port switch
    {
        0 => new(-1, 0),
        1 => new(0, -1),
        3 => new(0, 1),
        _ => new(1, 0)
    };

    private static Pt Outward(Mark mark, int port)
    {
        if (mark.Transform == null && mark.Angle == 0) return Outward(port);
        var bounds = mark.Bounds();
        var center = mark.ToCanvas(new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2));
        var delta = mark.BlockPort(port) - center;
        if (delta.Length < 1e-6) return Outward(port);
        return Math.Abs(delta.X) >= Math.Abs(delta.Y) ? new(Math.Sign(delta.X), 0) : new(0, Math.Sign(delta.Y));
    }

    public static IReadOnlyList<Pt> Route(Mark source, int sourcePort, Mark? target, int targetPort, Pt pointer = default)
    {
        var start = source.BlockPort(sourcePort);
        var end = target?.BlockPort(targetPort) ?? pointer;
        var sourceDirection = Outward(source, sourcePort);
        var targetDirection = target == null ? Outward(targetPort) : Outward(target, targetPort);
        double lead = Clearance;
        double gap = Along(end - start, sourceDirection);
        if (target != null && sourceDirection + targetDirection == default && gap > 0)
            lead = Math.Min(lead, gap / 2);
        var exit = start + sourceDirection * lead;
        var entry = target == null ? end : end + targetDirection * lead;
        var sourceBox = source.CanvasBounds();
        var targetBox = target?.CanvasBounds() ?? new Box(end.X, end.Y, 0, 0);
        double left = Math.Min(sourceBox.X, targetBox.X) - Clearance;
        double right = Math.Max(sourceBox.X + sourceBox.Width, targetBox.X + targetBox.Width) + Clearance;
        double top = Math.Min(sourceBox.Y, targetBox.Y) - Clearance;
        double bottom = Math.Max(sourceBox.Y + sourceBox.Height, targetBox.Y + targetBox.Height) + Clearance;

        Pt[] ViaX(double x) => new[] { exit, new Pt(x, exit.Y), new Pt(x, entry.Y), entry };
        Pt[] ViaY(double y) => new[] { exit, new Pt(exit.X, y), new Pt(entry.X, y), entry };
        bool sourceHorizontal = sourceDirection.X != 0;
        bool targetHorizontal = target == null ? sourceHorizontal : targetDirection.X != 0;
        Pt[] preferred = (sourceHorizontal, targetHorizontal) switch
        {
            (true, true) => ViaX((exit.X + entry.X) / 2),
            (false, false) => ViaY((exit.Y + entry.Y) / 2),
            (true, false) => new[] { exit, new Pt(entry.X, exit.Y), entry },
            _ => new[] { exit, new Pt(exit.X, entry.Y), entry }
        };

        var candidates = new List<Pt[]>
        {
            preferred, ViaX(left), ViaX(right), ViaY(top), ViaY(bottom)
        };
        foreach (double x in new[] { left, right })
            foreach (double y in new[] { top, bottom })
            {
                candidates.Add(new[] { exit, new Pt(x, exit.Y), new Pt(x, y), new Pt(entry.X, y), entry });
                candidates.Add(new[] { exit, new Pt(exit.X, y), new Pt(x, y), new Pt(x, entry.Y), entry });
            }

        var clearPaths = candidates
            .Select(path => path.Where((point, index) => index == 0 || point != path[index - 1]).ToArray())
            .Where(path => path.Zip(path.Skip(1)).All(segment =>
                !Crosses(sourceBox, segment.First, segment.Second) && !Crosses(targetBox, segment.First, segment.Second)))
            .ToArray();
        double Length(Pt[] path) => path.Zip(path.Skip(1)).Sum(segment => (segment.Second - segment.First).Length);
        var middle = clearPaths.Where(path => path.Length < 2 ||
                Along(path[1] - exit, sourceDirection) >= 0 &&
                (target == null || Along(path[^2] - entry, targetDirection) >= 0))
            .MinBy(Length) ?? clearPaths.MinBy(Length) ?? preferred;
        var route = middle.Prepend(start).Append(end).ToArray();
        return route.Where((point, index) => index == 0 || point != route[index - 1]).ToArray();
    }

    private static double Along(Pt delta, Pt direction) => delta.X * direction.X + delta.Y * direction.Y;

    private static bool Crosses(Box box, Pt a, Pt b)
    {
        if (a.Y == b.Y)
            return a.Y > box.Y && a.Y < box.Y + box.Height &&
                Math.Max(a.X, b.X) > box.X && Math.Min(a.X, b.X) < box.X + box.Width;
        return a.X > box.X && a.X < box.X + box.Width &&
            Math.Max(a.Y, b.Y) > box.Y && Math.Min(a.Y, b.Y) < box.Y + box.Height;
    }
}
