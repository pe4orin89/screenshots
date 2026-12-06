using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private sealed record TabDrag(Document Document, Border Tab, IPointer Pointer, Point Start)
    {
        public bool Started { get; set; }
        public Point Position { get; set; } = Start;
    }

    private const double TabDragThreshold = 6;
    private const double TabDetachDistance = 34;
    private Grid tabStrip = null!;
    private ScrollViewer tabScroll = null!;
    private TabDrag? tabDrag;
    private readonly DispatcherTimer tabDragScroll = new() { Interval = TimeSpan.FromMilliseconds(32) };
    private readonly TranslateTransform tabDropOffset = new();
    private readonly Border tabDropMarker = new()
    {
        Width = 2, Height = 22, CornerRadius = new CornerRadius(1), IsVisible = false, IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
    };

    private Grid BuildTabStrip()
    {
        tabScroll = HorizontalStrip(tabs);
        tabDropMarker.Background = Palette["Accent"];
        tabDropMarker.RenderTransform = tabDropOffset;
        tabStrip = new Grid { ClipToBounds = true, Children = { tabScroll, tabDropMarker } };
        tabStrip.AddHandler(PointerMovedEvent, MoveTabDrag, RoutingStrategies.Tunnel);
        tabStrip.AddHandler(PointerReleasedEvent, ReleaseTabDrag, RoutingStrategies.Tunnel);
        tabStrip.PointerCaptureLost += (_, e) => { if (tabDrag?.Pointer == e.Pointer) CancelTabDrag(); };
        tabDragScroll.Tick += ScrollDraggedTab;
        Deactivated += (_, _) => CancelTabDrag();
        return tabStrip;
    }

    private void TrackTabDrag(Button title, Border tab, Document document)
    {
        title.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(title).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed) return;
            CancelTabDrag();
            tabDrag = new TabDrag(document, tab, e.Pointer, e.GetPosition(tabStrip));
        }, RoutingStrategies.Tunnel);
    }

    private bool IsInTabDropBand(Point point) =>
        new Rect(0, -8, tabStrip.Bounds.Width, tabStrip.Bounds.Height + 16).Contains(point);

    private (int Index, double Edge) TabDropTarget(TabDrag drag, Point position)
    {
        double x = tabStrip.TranslatePoint(position, tabs)!.Value.X;
        int index = 0;
        foreach (var tab in tabs.Children.OfType<Border>())
        {
            if (tab == drag.Tab) continue;
            if (x < tab.Bounds.Center.X) return (index, tab.Bounds.Left - tabs.Spacing / 2);
            index++;
        }
        return (index, tabs.Children[^1].Bounds.Left - tabs.Spacing / 2);
    }

    private void MoveTabDrag(object? sender, PointerEventArgs e)
    {
        if (tabDrag is not { } drag || drag.Pointer != e.Pointer) return;
        if (!e.GetCurrentPoint(tabStrip).Properties.IsLeftButtonPressed) { CancelTabDrag(); return; }
        drag.Position = e.GetPosition(tabStrip);
        if (!drag.Started)
        {
            var travel = new Vector(drag.Position.X - drag.Start.X, drag.Position.Y - drag.Start.Y);
            if (travel.Length < TabDragThreshold) return;
            e.Pointer.Capture(tabStrip);
            if (e.Pointer.Captured != tabStrip) { CancelTabDrag(); return; }
            drag.Started = true;
            drag.Tab.Opacity = .55;
            tabStrip.Cursor = new Cursor(StandardCursorType.DragMove);
        }
        e.Handled = true;
        UpdateTabDropMarker(drag);
        if (TabScrollDirection(drag.Position) == 0) tabDragScroll.Stop();
        else tabDragScroll.Start();
    }

    private void UpdateTabDropMarker(TabDrag drag)
    {
        if (!IsInTabDropBand(drag.Position)) { tabDropMarker.IsVisible = false; return; }
        var (index, edge) = TabDropTarget(drag, drag.Position);
        double x = tabs.TranslatePoint(new Point(edge, 0), tabStrip)!.Value.X;
        tabDropOffset.X = Math.Clamp(x, 0, Math.Max(0, tabStrip.Bounds.Width - tabDropMarker.Width));
        tabDropMarker.IsVisible = index != documents.IndexOf(drag.Document);
    }

    private int TabScrollDirection(Point position)
    {
        if (!IsInTabDropBand(position)) return 0;
        double edge = Math.Min(24, tabStrip.Bounds.Width / 4);
        if (position.X < edge && tabScroll.Offset.X > 0) return -1;
        if (position.X > tabStrip.Bounds.Width - edge && tabScroll.Offset.X < tabScroll.Extent.Width - tabScroll.Viewport.Width) return 1;
        return 0;
    }

    private void ScrollDraggedTab(object? sender, EventArgs e)
    {
        if (tabDrag is not { Started: true } drag) { tabDragScroll.Stop(); return; }
        int direction = TabScrollDirection(drag.Position);
        if (direction == 0) { tabDragScroll.Stop(); return; }
        double limit = Math.Max(0, tabScroll.Extent.Width - tabScroll.Viewport.Width);
        tabScroll.Offset = new Vector(Math.Clamp(tabScroll.Offset.X + 12 * direction, 0, limit), tabScroll.Offset.Y);
        tabScroll.UpdateLayout();
        UpdateTabDropMarker(drag);
    }

    private void ReleaseTabDrag(object? sender, PointerReleasedEventArgs e)
    {
        if (tabDrag is not { } drag || drag.Pointer != e.Pointer || e.InitialPressMouseButton != MouseButton.Left) return;
        var position = e.GetPosition(tabStrip);
        CancelTabDrag();
        if (!drag.Started) return;
        e.Handled = true;

        if (IsInTabDropBand(position))
        {
            int index = documents.IndexOf(drag.Document);
            int destination = TabDropTarget(drag, position).Index;
            if (index < 0 || index == destination) return;
            documents.RemoveAt(index);
            documents.Insert(destination, drag.Document);
            RebuildTabs();
            Changed();
        }
        else if (position.Y > tabStrip.Bounds.Height + TabDetachDistance || !new Rect(ClientSize).Inflate(8).Contains(e.GetPosition(this)))
            DetachTab(drag.Document, tabStrip.PointToScreen(position));
    }

    private void CancelTabDrag()
    {
        if (tabDrag is not { } drag) return;
        tabDrag = null;
        if (!drag.Started) return;
        tabDragScroll.Stop();
        tabDropMarker.IsVisible = false;
        drag.Tab.Opacity = 1;
        var cursor = tabStrip.Cursor;
        tabStrip.ClearValue(CursorProperty);
        cursor?.Dispose();
        if (drag.Pointer.Captured == tabStrip) drag.Pointer.Capture(null);
    }
}
