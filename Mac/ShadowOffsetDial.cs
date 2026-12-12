using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

internal sealed class ShadowOffsetDial : Control
{
    private const double Limit = ShadowSettings.OffsetLimit;
    private Vector offset;
    internal event Action? Changed;

    internal Vector Offset
    {
        get => offset;
        set
        {
            var next = new Vector(Math.Clamp(value.X, -Limit, Limit), Math.Clamp(value.Y, -Limit, Limit));
            if (offset == next) return;
            offset = next;
            InvalidateVisual();
            Changed?.Invoke();
        }
    }

    private Point Center => new(Bounds.Width / 2, Bounds.Height / 2);
    private double Radius => Math.Max(1, Math.Min(Bounds.Width, Bounds.Height) / 2 - 6);

    internal ShadowOffsetDial()
    {
        Width = Height = 86;
        Focusable = true;
        Cursor = new Cursor(StandardCursorType.Cross);
        string hint = Words.T("Drag to position the shadow. Arrow keys move by 1 px, Shift by 5 px. Home resets the offset.");
        ToolTip.SetTip(this, hint);
        AutomationProperties.SetName(this, Words.T("Shadow offset"));
        AutomationProperties.SetHelpText(this, hint);
        GotFocus += (_, _) => InvalidateVisual();
        LostFocus += (_, _) => InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        var palette = EditorStyles.Current;
        var axis = new Pen(palette["Border"], 1);
        var center = Center;
        double radius = Radius;
        context.DrawEllipse(palette["Input"], IsFocused ? new Pen(palette["Accent"], 1) : axis, center, radius, radius);
        context.DrawLine(axis, center.WithX(center.X - radius), center.WithX(center.X + radius));
        context.DrawLine(axis, center.WithY(center.Y - radius), center.WithY(center.Y + radius));
        context.DrawEllipse(palette["Muted"], null, center, 2, 2);
        var handle = center;
        if (offset.Length > 0)
        {
            double distance = radius * Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y)) / Limit;
            handle += offset * (distance / offset.Length);
            context.DrawLine(new Pen(palette["Accent"], 1.5), center, handle);
        }
        context.DrawEllipse(palette["Accent"], new Pen(palette["Input"], 1.5), handle, 5, 5);
    }

    internal void PickAt(Point point)
    {
        Vector direction = point - Center;
        // Map the circular rim to the full X/Y range without changing the angle.
        double extent = Math.Max(Math.Abs(direction.X), Math.Abs(direction.Y));
        double weight = extent == 0 ? 0 : Limit * Math.Min(1, direction.Length / Radius) / extent;
        Offset = new Vector(Math.Round(direction.X * weight), Math.Round(direction.Y * weight));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        e.Pointer.Capture(this);
        PickAt(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (e.Pointer.Captured == this) PickAt(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (e.Pointer.Captured != this) return;
        PickAt(e.GetPosition(this));
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 5 : 1;
        switch (e.Key)
        {
            case Key.Left: Offset += new Vector(-step, 0); break;
            case Key.Right: Offset += new Vector(step, 0); break;
            case Key.Up: Offset += new Vector(0, -step); break;
            case Key.Down: Offset += new Vector(0, step); break;
            case Key.Home: Offset = default; break;
            default: return;
        }
        e.Handled = true;
    }
}
