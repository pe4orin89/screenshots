using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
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
                "capture" => "M3,7 H7 L9,4 H15 L17,7 H21 V20 H3 Z M12,9 A3.5,3.5 0 1 1 11.99,9",
                "open" => "M3,19 V6 H9 L11,9 H21 L18,19 Z M3,10 H21",
                "paste" => "M8,5 H5 V21 H19 V5 H16 M9,3 H15 V7 H9 Z M8,11 H16 M8,15 H14",
                "copy" => "M9,9 H21 V21 H9 Z M15,6 V3 H3 V15 H6",
                "save" => "M12,3 V15 M7,10 L12,15 17,10 M4,16 V21 H20 V16",
                "image" => "M3,4 H21 V20 H3 Z M3,16 L8,11 13,16 17,12 21,16 M16,7 A1,1 0 1 1 15.99,7",
                "theme" => "M12,3 A9,9 0 1 1 11.99,3",
                "more" => "M5,11 A1,1 0 1 1 4.99,11 M12,11 A1,1 0 1 1 11.99,11 M19,11 A1,1 0 1 1 18.99,11",
                "trash" => "M4,6 H20 M9,6 V3 H15 V6 M6,6 L7,21 H17 L18,6 M10,10 V17 M14,10 V17",
                "restore" => "M4,10 V4 M4,10 H10 M4,10 C7,1 20,3 20,12 C20,20 10,24 5,17",
                "undo" => "M9,5 L3,10 9,15 M3,10 H14 C21,10 21,20 14,20",
                "redo" => "M15,5 L21,10 15,15 M21,10 H10 C3,10 3,20 10,20",
                "fit" => "M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M9,21 H3 V15 M8,8 H16 V16 H8 Z",
                "styles" => "M3,6 H10 M15,6 H21 M10,3 V9 M3,12 H14 M19,12 H21 M14,9 V15 M3,18 H7 M12,18 H21 M7,15 V21",
                "layers" => "M3,5 H21 V10 H3 Z M3,14 H21 V19 H3 Z",
                "settings" => "M9,3 H15 L16,6 19,6 22,11 20,13 20,16 17,20 14,20 12,22 9,20 6,20 3,16 4,13 2,11 5,6 8,6 Z M12,9 A3,3 0 1 1 11.99,9",
                "window" => "M3,4 H21 V20 H3 Z M3,8 H21 M6,6 H7",
                "monitor" => "M2,4 H22 V17 H2 Z M12,17 V21 M7,21 H17",
                "clock" => "M12,3 A9,9 0 1 1 11.99,3 M12,7 V12 L16,14",
                "rotate" => "M4,9 A8,8 0 1 1 5,18 M4,4 V9 H9",
                "ocr" => "M8,4 H4 V8 M16,4 H20 V8 M20,16 V20 H16 M8,20 H4 V16 M8,9 V7 H16 V9 M12,7 V17 M9,17 H15",
                "stitch" => "M3,3 H21 V10 H3 Z M3,14 H21 V21 H3 Z M6,12 H18",
                "erase" => "M7,20 L2,15 12,4 21,12 14,20 Z M7,10 L16,18 M14,20 H22",
                "pin" => "M14,3 L21,10 17,11 14,17 7,10 13,7 Z M10,14 L3,21",
                "tray" => "M12,3 V14 M8,10 L12,14 16,10 M4,13 V21 H20 V13",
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
        _path.SetBinding(Shape.StrokeProperty, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
        _themeHalf.SetBinding(Shape.FillProperty, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
        var canvas = new Canvas { Width = 24, Height = 24 }; canvas.Children.Add(_themeHalf); canvas.Children.Add(_path); Child = canvas; Kind = _kind;
    }
}
