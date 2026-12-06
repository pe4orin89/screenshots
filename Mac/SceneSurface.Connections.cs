using Avalonia.Input;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class SceneSurface
{
    private Mark? editedConnection;
    private bool editSourcePort;

    private Mark? HitConnection(Pt point)
    {
        foreach (var edge in Document.Objects.AsEnumerable().Reverse())
        {
            if (edge.Tool != Tool.ProcessConnector ||
                Document.Objects.Find(mark => mark.Id == edge.SourceBlockId) is not { } source ||
                Document.Objects.Find(mark => mark.Id == edge.TargetBlockId) is not { } target) continue;
            var route = BlockConnection.Route(source, edge.SourcePort, target, edge.TargetPort);
            double tolerance = Math.Max(6 / Zoom, edge.Thickness / 2);
            for (int i = 1; i < route.Count; i++)
            {
                var segment = route[i] - route[i - 1];
                var offset = point - route[i - 1];
                double t = Math.Clamp((offset.X * segment.X + offset.Y * segment.Y) /
                    Math.Max(.000001, segment.Length * segment.Length), 0, 1);
                if ((offset - segment * t).Length <= tolerance) return edge;
            }
        }
        return null;
    }

    private bool BeginConnection(PointerPressedEventArgs e)
    {
        if (Tool is Tool.RegionSelect or Tool.Crop or Tool.RemoveStrip) return false;
        if (Document.Selected is { Tool: Tool.ProcessConnector } edge &&
            Document.Objects.Find(mark => mark.Id == edge.SourceBlockId) is Mark source &&
            Document.Objects.Find(mark => mark.Id == edge.TargetBlockId) is Mark target)
        {
            double from = (source.BlockPort(edge.SourcePort) - down).Length * Zoom;
            double to = (target.BlockPort(edge.TargetPort) - down).Length * Zoom;
            if (Math.Min(from, to) <= 9)
            {
                editedConnection = edge;
                editSourcePort = from <= to;
                StartConnection(e, editSourcePort ? target : source, editSourcePort ? edge.TargetPort : edge.SourcePort);
                return true;
            }
        }
        if (!BlockPortsEnabled || HitBlock(down) is not Mark block) return false;
        int port = NearestPort(block, down);
        if (Tool != Tool.ProcessConnector && (block.BlockPort(port) - down).Length > 7 / Zoom) return false;
        StartConnection(e, block, port);
        return true;
    }

    private void StartConnection(PointerPressedEventArgs e, Mark block, int port)
    {
        linkSource = block;
        sourcePort = port;
        linkPointer = down;
        pressed = true;
        dragging = false;
        draft = null;
        Region = null;
        e.Pointer.Capture(this);
    }

    private void CompleteConnection(Pt point, Mark fixedBlock)
    {
        if (!dragging || HitBlock(point) is not Mark target || target == fixedBlock) return;
        int port = NearestPort(target, point);
        if (editedConnection is { } edge)
        {
            if (editSourcePort ? edge.SourceBlockId == target.Id && edge.SourcePort == port :
                edge.TargetBlockId == target.Id && edge.TargetPort == port) return;
            Document.Remember();
            if (editSourcePort)
            {
                edge.SourceBlockId = target.Id;
                edge.SourcePort = port;
            }
            else
            {
                edge.TargetBlockId = target.Id;
                edge.TargetPort = port;
            }
            return;
        }

        Document.Remember();
        var connector = Defaults(Tool.ProcessConnector);
        connector.SourceBlockId = fixedBlock.Id;
        connector.TargetBlockId = target.Id;
        connector.SourcePort = sourcePort;
        connector.TargetPort = port;
        connector.Color = fixedBlock.ConnectorColor ?? connector.Color;
        Document.Objects.Insert(0, connector);
        Document.SelectedId = connector.Id;
    }
}
