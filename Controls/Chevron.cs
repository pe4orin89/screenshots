using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Screenshots.Controls;

public sealed class Chevron : FrameworkElement
{
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Brush), typeof(Chevron), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public Brush? Stroke { get => (Brush?)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public Chevron()
    {
        Width = 10; Height = 6; IsHitTestVisible = false; SnapsToDevicePixels = true;
        SetBinding(StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) });
    }
    protected override void OnRender(DrawingContext dc)
    {
        var pen = new Pen(Stroke ?? Brushes.Gray, 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        var geometry = new StreamGeometry();
        using (var path = geometry.Open()) { path.BeginFigure(new Point(1, 1), false, false); path.LineTo(new Point(5, 5), true, false); path.LineTo(new Point(9, 1), true, false); }
        dc.DrawGeometry(null, pen, geometry);
    }
}
