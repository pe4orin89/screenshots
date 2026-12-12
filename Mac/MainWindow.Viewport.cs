using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Grid workspace = null!;
    private readonly TranslateTransform islandOffset = new();
    private Point? islandPosition;
    private Vector islandPickup;
    private IPointer? islandPointer;
    private const double IslandInset = 8;
    private bool compactHeaderActions;

    private Border islandGrip = null!;

    private Border BuildIslandGrip()
    {
        var grip = new Border
        {
            Width = 19, Height = 30, Background = Brushes.Transparent,
            Child = new EditorIcon("grip", 16) { VerticalAlignment = VerticalAlignment.Center, Opacity = .65 },
            Cursor = new Cursor(StandardCursorType.SizeAll)
        };
        string hint = Words.T("Drag the tools · double-click to reset");
        ToolTip.SetTip(grip, hint);
        Avalonia.Automation.AutomationProperties.SetName(grip, hint);
        grip.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount >= 2) PlaceIsland(null);
            else
            {
                toolOptionsAction.ContextMenu?.Close();
                FlyoutBase.GetAttachedFlyout(toolOptionsAction)?.Hide();
                if (toolIsland.TranslatePoint(default, workspace) is Point origin)
                {
                    islandPickup = e.GetPosition(workspace) - origin;
                    islandPointer = e.Pointer;
                    e.Pointer.Capture(grip);
                }
            }
            e.Handled = true;
        };
        grip.PointerMoved += (_, e) =>
        {
            if (islandPointer != e.Pointer || !e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed) return;
            var pointer = e.GetPosition(workspace);
            PlaceIsland(new Point(pointer.X - islandPickup.X, pointer.Y - islandPickup.Y));
        };
        grip.PointerReleased += (_, e) =>
        {
            if (islandPointer == e.Pointer && e.InitialPressMouseButton == MouseButton.Left) e.Pointer.Capture(null);
        };
        grip.PointerCaptureLost += (_, _) => islandPointer = null;
        return islandGrip = grip;
    }

    private void PlaceIsland(Point? position)
    {
        islandPosition = position;
        PositionIsland();
    }

    private void PositionIsland()
    {
        if (islandPosition is not Point position)
        {
            islandOffset.X = islandOffset.Y = 0;
            return;
        }
        if (toolIsland.Bounds.Width == 0 ||
            toolIsland.TranslatePoint(default, workspace) is not Point current) return;
        double options = toolOptionsAction.IsVisible ? toolOptionsAction.Width + toolOptionsSlot.Margin.Left : 0;
        double x = Math.Clamp(position.X, IslandInset,
            Math.Max(IslandInset, workspace.Bounds.Width - toolIsland.Bounds.Width - options - IslandInset));
        double y = Math.Clamp(position.Y, IslandInset,
            Math.Max(IslandInset, workspace.Bounds.Height - toolIsland.Bounds.Height - IslandInset));
        if (Math.Abs(x - current.X) > .01) islandOffset.X += x - current.X;
        if (Math.Abs(y - current.Y) > .01) islandOffset.Y += y - current.Y;
    }

    private Border BuildZoomControl()
    {
        zoomAction = IconButton("chevron", "Zoom", ShowZoomMenu, height: 30);
        zoomAction.Width = 25;
        zoomAction.CornerRadius = new CornerRadius(0, 9, 9, 0);
        zoomCaption.Classes.Add("zoom-value");
        Avalonia.Automation.AutomationProperties.SetName(zoomCaption, Words.T("Zoom percentage"));
        ToolTip.SetTip(zoomCaption, Words.T("Zoom percentage"));
        zoomCaption.GotFocus += (_, _) => zoomCaption.SelectAll();
        zoomCaption.LostFocus += (_, _) => CommitZoom();
        zoomCaption.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter) CommitZoom();
            else if (e.Key == Key.Escape) zoomCaption.Text = ZoomText;
            else return;
            scene.Focus();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        var row = CompactRow(zoomCaption, zoomAction);
        row.Spacing = 0;
        return new Border
        {
            Child = row, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1),
            BorderBrush = Palette["Divider"], Background = Palette["Input"]
        };
    }

    private string ZoomText => documents.Count == 0 ? "—" :
        (scene.Zoom * 100).ToString("0.##", CultureInfo.CurrentCulture) + "%";

    private void CommitZoom()
    {
        var text = zoomCaption.Text?.Trim().TrimEnd('%').Trim();
        if (documents.Count > 0 && zoomCaption.Text != ZoomText &&
            double.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double percent) &&
            double.IsFinite(percent) && percent > 0)
            SetZoomPercent(percent);
        zoomCaption.Text = ZoomText;
    }

    private void SetZoomPercent(double percent)
    {
        scene.SetZoom(Math.Clamp(percent, 5, 800) / 100);
        viewport.UpdateLayout();
        var size = scene.Bounds.Size;
        if (scene.TranslatePoint(default, viewport) is Point origin)
        {
            var view = viewport.Viewport;
            double verticalSpace = view.Height - size.Height;
            double top = toolIslandRow.IsVisible && verticalSpace >= IslandCanvasMargin.Top + 1
                ? Math.Max(verticalSpace / 2, IslandCanvasMargin.Top + 1) : verticalSpace / 2;
            viewport.Offset += new Vector(origin.X - (view.Width - size.Width) / 2, origin.Y - top);
        }
        Changed();
    }

    private void StyleCanvasScrollbars()
    {
        viewport.Resources["ScrollBarSize"] = 8d;
        viewport.Resources["ScrollViewerScrollBarsSeparatorBackground"] = Palette["Workspace"];
        foreach (string resource in new[] { "ScrollBarBackground", "ScrollBarBackgroundPointerOver",
                     "ScrollBarTrackFill", "ScrollBarTrackFillPointerOver", "ScrollBarButtonBackground",
                     "ScrollBarButtonBackgroundPointerOver" })
            viewport.Resources[resource] = Palette["Workspace"];
        foreach (string resource in new[] { "ScrollBarButtonArrowForeground", "ScrollBarButtonArrowForegroundPointerOver",
                     "ScrollBarButtonArrowForegroundPressed", "ScrollBarButtonArrowForegroundDisabled" })
            viewport.Resources[resource] = Brushes.Transparent;
        foreach (string resource in new[] { "ScrollBarForeground", "ScrollBarPanningThumbBackground",
                     "ScrollBarThumbFillPointerOver", "ScrollBarThumbFillPressed" })
            viewport.Resources[resource] = Palette["Thumb"];
    }
}
