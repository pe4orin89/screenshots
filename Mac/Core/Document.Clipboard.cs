namespace Screenshots.Mac.Core;

public sealed partial class Document
{
    public Mark[] CopySelection()
    {
        var ids = selected.ToHashSet();
        foreach (var edge in SelectedObjects.Where(mark => mark.Tool == Tool.ProcessConnector))
        {
            if (edge.SourceBlockId is Guid source) ids.Add(source);
            if (edge.TargetBlockId is Guid target) ids.Add(target);
        }

        bool Includes(Guid? id) => id is Guid value && ids.Contains(value);
        return Objects.Where(mark => ids.Contains(mark.Id) ||
                Includes(mark.SourceBlockId) && Includes(mark.TargetBlockId))
            .Select(mark =>
            {
                var copy = ResolveArrow(mark).Clone();
                copy.IsScreenshotLayer = false;
                if (!Includes(copy.SourceBlockId))
                {
                    copy.SourceBlockId = null;
                    copy.TargetBlockId = null;
                }
                else if (!Includes(copy.TargetBlockId)) copy.TargetBlockId = null;
                return copy;
            }).ToArray();
    }

    public bool PasteSelection(IEnumerable<Mark> selection)
    {
        var copies = selection.Select(mark => mark.Clone()).ToArray();
        if (copies.Length == 0 || copies.Select(mark => mark.Id).Distinct().Count() != copies.Length) return false;
        var ids = copies.ToDictionary(mark => mark.Id, _ => Guid.NewGuid());
        var bounds = copies.Where(mark => mark.Tool != Tool.ProcessConnector).Select(mark => mark.CanvasBounds()).ToArray();
        if (bounds.Length == 0 || bounds.Any(box => !double.IsFinite(box.X + box.Y + box.Width + box.Height))) return false;
        double x = bounds.Min(box => box.X), y = bounds.Min(box => box.Y);
        double right = bounds.Max(box => box.X + box.Width), bottom = bounds.Max(box => box.Y + box.Height);
        double dx = Math.Max(-x, right + 20 <= Width ? 20 : -20);
        double dy = Math.Max(-y, bottom + 20 <= Height ? 20 : -20);
        if (x >= Width) dx = 20 - x;
        if (y >= Height) dy = 20 - y;

        Guid? Remap(Guid? id) => id is Guid value && ids.TryGetValue(value, out var copy) ? copy : null;
        Remember();
        foreach (var mark in copies)
        {
            mark.Id = ids[mark.Id];
            mark.SourceBlockId = Remap(mark.SourceBlockId);
            mark.TargetBlockId = Remap(mark.TargetBlockId);
            mark.IsScreenshotLayer = false;
            if (mark.Tool == Tool.ProcessConnector && (mark.SourceBlockId == null || mark.TargetBlockId == null)) continue;
            mark.Move(dx, dy);
            Objects.Add(mark);
        }
        SelectMany(copies.Where(mark => mark.Tool != Tool.ProcessConnector).Select(mark => mark.Id));
        return true;
    }
}
