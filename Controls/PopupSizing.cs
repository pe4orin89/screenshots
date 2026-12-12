using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Screenshots.Controls;

public static class PopupSizing
{
    internal readonly record struct Room(double Above, double Below)
    {
        internal double Height => Math.Max(Above, Below);

        internal CustomPopupPlacement[] Place(Size popup, Size target, bool preferAbove = false, bool alignRight = false, double gap = 0)
        {
            var (preferred, other) = preferAbove ? (Above, Below) : (Below, Above);
            bool useOtherSide = popup.Height + gap > preferred && other > preferred;
            bool above = useOtherSide ? !preferAbove : preferAbove;
            double x = alignRight ? target.Width - popup.Width : 0;
            double y = above ? -popup.Height - gap : target.Height + gap;
            return [new CustomPopupPlacement(new Point(x, y), PopupPrimaryAxis.Horizontal)];
        }
    }

    internal static Room? AvailableRoom(FrameworkElement anchor, FrameworkElement? host = null)
    {
        if (PresentationSource.FromVisual(anchor) == null) return null;
        var anchorTop = anchor.PointToScreen(new Point());
        var anchorBottom = anchor.PointToScreen(new Point(anchor.ActualWidth, anchor.ActualHeight));
        var center = new System.Drawing.Point((int)((anchorTop.X + anchorBottom.X) / 2), (int)((anchorTop.Y + anchorBottom.Y) / 2));
        var workArea = System.Windows.Forms.Screen.FromPoint(center).WorkingArea;
        double top = workArea.Top, bottom = workArea.Bottom;
        host ??= Window.GetWindow(anchor)?.Content as FrameworkElement;
        if (host is { ActualHeight: > 0 } && PresentationSource.FromVisual(host) != null)
        {
            top = Math.Max(top, host.PointToScreen(new Point()).Y);
            bottom = Math.Min(bottom, host.PointToScreen(new Point(0, host.ActualHeight)).Y);
        }
        double dpi = VisualTreeHelper.GetDpi(anchor).DpiScaleY;
        return new Room(Math.Floor(Math.Max(0, anchorTop.Y - top) / dpi), Math.Floor(Math.Max(0, bottom - anchorBottom.Y) / dpi));
    }

    internal static void Fit(Popup popup, Room room, bool preferAbove = false)
    {
        var panel = (FrameworkElement)popup.Child;
        panel.MaxHeight = Math.Max(1, room.Height - panel.Margin.Top - panel.Margin.Bottom);
        popup.CustomPopupPlacementCallback = (size, target, _) => room.Place(size, target, preferAbove);
        popup.Placement = PlacementMode.Custom;
    }

    public static readonly DependencyProperty FitDropDownProperty = DependencyProperty.RegisterAttached(
        "FitDropDown", typeof(bool), typeof(PopupSizing), new PropertyMetadata(false, OnFitDropDownChanged));

    public static bool GetFitDropDown(DependencyObject element) => (bool)element.GetValue(FitDropDownProperty);
    public static void SetFitDropDown(DependencyObject element, bool value) => element.SetValue(FitDropDownProperty, value);

    private static void OnFitDropDownChanged(DependencyObject element, DependencyPropertyChangedEventArgs e)
    {
        if (element is not ComboBox combo) return;
        if ((bool)e.NewValue) combo.DropDownOpened += FitComboBox;
        else combo.DropDownOpened -= FitComboBox;
    }

    private static void FitComboBox(object? sender, EventArgs e)
    {
        if (sender is not ComboBox combo || combo.Template?.FindName("PART_Popup", combo) is not Popup popup ||
            AvailableRoom(combo) is not { } room) return;
        popup.PlacementTarget = combo;
        Fit(popup, room, preferAbove: Equals(combo.Tag, "OpenAbove"));
    }
}
