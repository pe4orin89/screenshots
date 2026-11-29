using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Screenshots.Controls;

public sealed class HsvColorSelector : FrameworkElement
{
    public static readonly DependencyProperty SelectedColorProperty = DependencyProperty.Register(nameof(SelectedColor), typeof(Color), typeof(HsvColorSelector), new FrameworkPropertyMetadata(Colors.Red, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnColorChanged));
    public Color SelectedColor { get => (Color)GetValue(SelectedColorProperty); set => SetValue(SelectedColorProperty, value); }
    public event Action<Color>? ColorChanged;
    private double _hue, _saturation = 1, _value = 1;
    private bool _fromHsv;
    private int _drag;
    internal Rect ColorArea => new(6, 6, Math.Max(1, ActualWidth - 44), Math.Max(1, ActualHeight - 12));
    internal Rect HueArea => new(ColorArea.Right + 12, 6, 20, ColorArea.Height);
    public HsvColorSelector()
    {
        Focusable = true; MinWidth = 180; MinHeight = 130; Cursor = Cursors.Cross;
        ToolTip = L.T("Справа — оттенок, в прямоугольнике — насыщенность и яркость. Стрелки меняют цвет, Page Up / Page Down — оттенок.");
        System.Windows.Automation.AutomationProperties.SetName(this, L.T("Выбор оттенка, насыщенности и яркости"));
    }
    private static void OnColorChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        var picker = (HsvColorSelector)sender; var color = (Color)args.NewValue;
        if (!picker._fromHsv)
        {
            var hsv = ToHsv(color);
            if (hsv.S > 0) picker._hue = hsv.H;
            picker._saturation = hsv.S; picker._value = hsv.V;
        }
        picker.InvalidateVisual(); picker.ColorChanged?.Invoke(color);
    }
    internal static (double H, double S, double V) ToHsv(Color color)
    {
        double r = color.R / 255.0, g = color.G / 255.0, b = color.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), delta = max - min;
        double hue = delta == 0 ? 0 : max == r ? (g - b) / delta % 6 : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
        return ((hue * 60 + 360) % 360, max == 0 ? 0 : delta / max, max);
    }
    internal static Color FromHsv(double hue, double saturation, double value, byte alpha = 255)
    {
        double h = ((hue % 360) + 360) % 360 / 60, s = Math.Clamp(saturation, 0, 1), v = Math.Clamp(value, 0, 1);
        double chroma = v * s, x = chroma * (1 - Math.Abs(h % 2 - 1)), m = v - chroma;
        (double r, double g, double b) = h switch { < 1 => (chroma, x, 0.0), < 2 => (x, chroma, 0.0), < 3 => (0.0, chroma, x), < 4 => (0.0, x, chroma), < 5 => (x, 0.0, chroma), _ => (chroma, 0.0, x) };
        byte Byte(double channel) => (byte)Math.Clamp(Math.Round((channel + m) * 255), 0, 255);
        return Color.FromArgb(alpha, Byte(r), Byte(g), Byte(b));
    }
    private void PublishHsv()
    {
        _fromHsv = true;
        try { SetCurrentValue(SelectedColorProperty, FromHsv(_hue, _saturation, _value, SelectedColor.A)); }
        finally { _fromHsv = false; }
        InvalidateVisual();
    }
    internal void PickAt(Point point, bool hue)
    {
        if (hue) _hue = Math.Clamp((point.Y - HueArea.Top) / HueArea.Height, 0, 1) * 359.999;
        else { _saturation = Math.Clamp((point.X - ColorArea.Left) / ColorArea.Width, 0, 1); _value = 1 - Math.Clamp((point.Y - ColorArea.Top) / ColorArea.Height, 0, 1); }
        PublishHsv();
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc); Rect area = ColorArea, hue = HueArea;
        dc.PushClip(new RectangleGeometry(area, 7, 7));
        dc.DrawRectangle(new LinearGradientBrush(Colors.White, FromHsv(_hue, 1, 1), new Point(0, 0), new Point(1, 0)), null, area);
        dc.DrawRectangle(new LinearGradientBrush(Colors.Transparent, Colors.Black, new Point(0, 0), new Point(0, 1)), null, area); dc.Pop();
        var spectrum = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        for (int i = 0; i <= 6; i++) spectrum.GradientStops.Add(new GradientStop(FromHsv(i * 60, 1, 1), i / 6.0));
        dc.DrawRoundedRectangle(spectrum, new Pen(Brushes.Gray, .7), hue, 5, 5);
        Point selection = new(area.Left + _saturation * area.Width, area.Top + (1 - _value) * area.Height);
        dc.DrawEllipse(null, new Pen(Brushes.Black, 3.5), selection, 5, 5); dc.DrawEllipse(null, new Pen(Brushes.White, 1.7), selection, 5, 5);
        double y = hue.Top + _hue / 360 * hue.Height;
        dc.DrawRoundedRectangle(null, new Pen(Brushes.Black, 4), new Rect(hue.Left - 2, y - 3, hue.Width + 4, 6), 2, 2);
        dc.DrawRoundedRectangle(null, new Pen(Brushes.White, 2), new Rect(hue.Left - 2, y - 3, hue.Width + 4, 6), 2, 2);
        if (IsKeyboardFocused) dc.DrawRoundedRectangle(null, new Pen((Brush?)TryFindResource("AccentBrush") ?? Brushes.DodgerBlue, 1), new Rect(1, 1, Math.Max(0, ActualWidth - 2), Math.Max(0, ActualHeight - 2)), 8, 8);
    }
    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e); if (e.ChangedButton != MouseButton.Left) return;
        var point = e.GetPosition(this); _drag = HueArea.Contains(point) ? 2 : ColorArea.Contains(point) ? 1 : 0;
        if (_drag == 0) return;
        Focus(); CaptureMouse(); PickAt(point, _drag == 2); e.Handled = true;
    }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (_drag > 0 && IsMouseCaptured) { PickAt(e.GetPosition(this), _drag == 2); e.Handled = true; } }
    protected override void OnMouseUp(MouseButtonEventArgs e) { base.OnMouseUp(e); if (_drag > 0 && e.ChangedButton == MouseButton.Left) { PickAt(e.GetPosition(this), _drag == 2); _drag = 0; ReleaseMouseCapture(); e.Handled = true; } }
    protected override void OnLostMouseCapture(MouseEventArgs e) { base.OnLostMouseCapture(e); _drag = 0; }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e); double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? .01 : .05;
        if (e.Key == Key.Left) _saturation = Math.Max(0, _saturation - step);
        else if (e.Key == Key.Right) _saturation = Math.Min(1, _saturation + step);
        else if (e.Key == Key.Up) _value = Math.Min(1, _value + step);
        else if (e.Key == Key.Down) _value = Math.Max(0, _value - step);
        else if (e.Key == Key.PageUp) _hue = (_hue + 5) % 360;
        else if (e.Key == Key.PageDown) _hue = (_hue + 355) % 360;
        else return;
        PublishHsv(); e.Handled = true;
    }
}
