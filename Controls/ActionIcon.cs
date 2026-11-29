using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Screenshots.Controls;

public sealed class ActionIcon : Viewbox
{
    private readonly Path _path = new() { StrokeThickness = 1.7, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
    private readonly Path _themeHalf = new() { Data = Geometry.Parse("M12,3 A9,9 0 0 0 12,21 Z"), Visibility = Visibility.Collapsed };
    private string _kind = "more";
    public string Kind
    {
        get => _kind;
        set
        {
            _kind = value;
            _themeHalf.Visibility = value == "theme" ? Visibility.Visible : Visibility.Collapsed;
            _path.Data = Geometry.Parse(value switch
            {
                "open" => "M3,19 V6 H9 L11,9 H21 L18,19 Z M3,10 H21",
                "paste" => "M8,5 H5 V21 H19 V5 H16 M9,3 H15 V7 H9 Z M8,11 H16 M8,15 H14",
                "image" => "M3,4 H21 V20 H3 Z M3,16 L8,11 13,16 17,12 21,16 M16,7 A1,1 0 1 1 15.99,7",
                "theme" => "M12,3 A9,9 0 1 1 11.99,3",
                "more" => "M5,11 A1,1 0 1 1 4.99,11 M12,11 A1,1 0 1 1 11.99,11 M19,11 A1,1 0 1 1 18.99,11",
                "trash" => "M4,6 H20 M9,6 V3 H15 V6 M6,6 L7,21 H17 L18,6 M10,10 V17 M14,10 V17",
                "restore" => "M4,10 V4 M4,10 H10 M4,10 C7,1 20,3 20,12 C20,20 10,24 5,17",
                "undo" => "M9,5 L3,10 9,15 M3,10 H14 C21,10 21,20 14,20",
                "redo" => "M15,5 L21,10 15,15 M21,10 H10 C3,10 3,20 10,20",
                "fit" => "M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M9,21 H3 V15 M8,8 H16 V16 H8 Z",
                "properties" => "M3,4 H21 V20 H3 Z M15,4 V20 M18,8 H19 M18,12 H19 M18,16 H19",
                "focus" => "M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M9,21 H3 V15",
                "info" => "M12,3 A9,9 0 1 1 11.99,3 M12,10 V17 M12,6 V7",
                "close" => "M6,6 L18,18 M18,6 L6,18",
                "plus" => "M5,12 H19 M12,5 V19",
                _ => "M4,4 H20 V20 H4 Z"
            });
        }
    }
    public ActionIcon()
    {
        Width = Height = 18; Stretch = Stretch.Uniform; IsHitTestVisible = false;
        _path.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) });
        _themeHalf.SetBinding(Shape.FillProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) });
        var canvas = new Canvas { Width = 24, Height = 24 }; canvas.Children.Add(_themeHalf); canvas.Children.Add(_path); Child = canvas; Kind = _kind;
    }
}
