using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Screenshots.Models;

namespace Screenshots.Controls;

internal sealed class ShadowOffsetDial : Control
{
    private const double HandleRadius = 4.5;
    private Vector _offset;
    internal event Action? OffsetChanged;

    internal Vector Offset
    {
        get => _offset;
        set
        {
            double limit = ShadowSettings.OffsetLimit;
            var next = new Vector(Math.Clamp(value.X, -limit, limit), Math.Clamp(value.Y, -limit, limit));
            if (_offset == next) return;
            _offset = next;
            InvalidateVisual();
            OffsetChanged?.Invoke();
        }
    }

    private Point Center => new(ActualWidth / 2, ActualHeight / 2);
    private double Radius => Math.Max(1, Math.Min(ActualWidth, ActualHeight) / 2 - HandleRadius - 1);

    internal ShadowOffsetDial()
    {
        Width = Height = 78;
        Focusable = true;
        Cursor = Cursors.Cross;
        ToolTip = L.T("Перетащите точку, чтобы задать направление и расстояние. Стрелки сдвигают тень на 1 px.");
        AutomationProperties.SetHelpText(this, (string)ToolTip);
        SetResourceReference(BackgroundProperty, "InputBrush");
        SetResourceReference(BorderBrushProperty, "BorderBrush");
        SetResourceReference(ForegroundProperty, "AccentBrush");
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var center = Center;
        double radius = Radius;
        var rim = new Pen(IsKeyboardFocused ? Foreground : BorderBrush, 1);
        var axis = new Pen(BorderBrush, 1);
        dc.DrawEllipse(Background, rim, center, radius, radius);
        dc.DrawLine(axis, center - new Vector(radius, 0), center + new Vector(radius, 0));
        dc.DrawLine(axis, center - new Vector(0, radius), center + new Vector(0, radius));
        dc.DrawEllipse(BorderBrush, null, center, 2, 2);

        var handle = center;
        if (_offset.LengthSquared > 0)
        {
            double scaledRadius = radius * MaxComponent(_offset) / ShadowSettings.OffsetLimit;
            handle += _offset * (scaledRadius / _offset.Length);
            dc.DrawLine(new Pen(Foreground, 1.5), center, handle);
        }
        dc.DrawEllipse(Foreground, new Pen(Background, 1.5), handle, HandleRadius, HandleRadius);
    }

    private static double MaxComponent(Vector vector) => Math.Max(Math.Abs(vector.X), Math.Abs(vector.Y));

    internal void PickAt(Point point)
    {
        var direction = point - Center;
        double extent = MaxComponent(direction);
        if (extent == 0) { Offset = new Vector(); return; }
        // Keep the angle and map the edge of the dial to the existing X/Y limits.
        double weight = ShadowSettings.OffsetLimit * Math.Min(1, direction.Length / Radius) / extent;
        Offset = new Vector(Math.Round(direction.X * weight), Math.Round(direction.Y * weight));
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        CaptureMouse();
        PickAt(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsMouseCaptured) PickAt(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!IsMouseCaptured) return;
        PickAt(e.GetPosition(this));
        ReleaseMouseCapture();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        double step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 5 : 1;
        switch (e.Key)
        {
            case Key.Left: Offset += new Vector(-step, 0); break;
            case Key.Right: Offset += new Vector(step, 0); break;
            case Key.Up: Offset += new Vector(0, -step); break;
            case Key.Down: Offset += new Vector(0, step); break;
            case Key.Home: Offset = new Vector(); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property == IsKeyboardFocusedProperty || e.Property == BackgroundProperty ||
            e.Property == BorderBrushProperty || e.Property == ForegroundProperty)
            InvalidateVisual();
    }
}
