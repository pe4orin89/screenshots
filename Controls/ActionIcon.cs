using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Screenshots.Controls;

public sealed class ActionIcon : Viewbox
{
    private readonly Path _path = new() { StrokeThickness = 1.85, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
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
                "capture" => "M5,7 H7 L9,4 H15 L17,7 H19 Q22,7 22,10 V17 Q22,20 19,20 H5 Q2,20 2,17 V10 Q2,7 5,7 Z M12,9 A4,4 0 1 1 11.99,9",
                "open" => "M2.5,17.5 V6.5 Q2.5,4.5 4.5,4.5 H9 L11.5,7 H18 Q20,7 20,9 V10 M3,18 L5.5,11 Q5.9,10 7,10 H20 Q22,10 21.5,12 L19.5,18 Q19,20 17,20 H5 Q2.5,20 2.5,17.5",
                "paste" => "M8,5 H7 Q4,5 4,8 V18 Q4,21 7,21 H17 Q20,21 20,18 V8 Q20,5 17,5 H16 M10,3 H14 Q16,3 16,5 Q16,7 14,7 H10 Q8,7 8,5 Q8,3 10,3 Z M8,12 H16 M8,16 H13",
                "copy" => "M10,8 H18.5 Q21,8 21,10.5 V18.5 Q21,21 18.5,21 H10 Q7.5,21 7.5,18.5 V10.5 Q7.5,8 10,8 Z M4.5,16 Q2.5,16 2.5,13.5 V5.5 Q2.5,3 5,3 H13.5 Q16,3 16,5",
                "save" => "M12,3 V15 M7.5,10.5 L12,15 16.5,10.5 M3.5,15.5 V18 Q3.5,21 6.5,21 H17.5 Q20.5,21 20.5,18 V15.5",
                "image" => "M6,4 H18 Q21,4 21,7 V17 Q21,20 18,20 H6 Q3,20 3,17 V7 Q3,4 6,4 Z M3,16 L8,11 13,16 16,13 21,18 M15.5,7.5 A1.4,1.4 0 1 1 15.49,7.5",
                "theme" => "M12,3 A9,9 0 1 1 11.99,3",
                "more" => "M5,11 A1,1 0 1 1 4.99,11 M12,11 A1,1 0 1 1 11.99,11 M19,11 A1,1 0 1 1 18.99,11",
                "trash" => "M4,6 H20 M9,6 V3 H15 V6 M6,6 L7,21 H17 L18,6 M10,10 V17 M14,10 V17",
                "restore" => "M4,10 V4 M4,10 H10 M4,10 C7,1 20,3 20,12 C20,20 10,24 5,17",
                "undo" => "M8.5,4.5 L3,10 8.5,15.5 M3,10 H15.5 A5,5 0 0 1 15.5,20 H13",
                "redo" => "M15.5,4.5 L21,10 15.5,15.5 M21,10 H8.5 A5,5 0 0 0 8.5,20 H11",
                "fit" => "M3,9 V3 H9 M15,3 H21 V9 M21,15 V21 H15 M9,21 H3 V15 M8,8 H16 V16 H8 Z",
                "styles" => "M3,7 H6 M11,7 H21 M3,17 H13 M18,17 H21 M8.5,4.5 A2.5,2.5 0 1 1 8.49,4.5 M15.5,14.5 A2.5,2.5 0 1 1 15.49,14.5",
                "layers" => "M12,3 L22,8 12,13 2,8 Z M2,12 L12,17 22,12 M2,16 L12,21 22,16",
                "settings" => "M9.5,4 L10,2.5 H14 L14.5,4 Q15,6 17,5.7 L19,5.3 21,8.7 19.6,10 Q18,12 19.6,14 L21,15.3 19,18.7 17,18.3 Q15,18 14.5,20 L14,21.5 H10 L9.5,20 Q9,18 7,18.3 L5,18.7 3,15.3 4.4,14 Q6,12 4.4,10 L3,8.7 5,5.3 7,5.7 Q9,6 9.5,4 Z M12,8.5 A3.5,3.5 0 1 1 11.99,8.5",
                "window" => "M3,4 H21 V20 H3 Z M3,9 H21 M6,6.5 H7",
                "monitor" => "M3,4 H21 V16 H3 Z M12,16 V21 M7,21 H17",
                "clock" => "M12,3 A9,9 0 1 1 11.99,3 M12,7 V12 L16,14",
                "rotate" => "M4,9 A8,8 0 1 1 5,18 M4,4 V9 H9",
                "ocr" => "M3,8 V3 H8 M16,3 H21 V8 M3,16 V21 H8 M16,21 H21 V16 M8,8 H16 M12,8 V17",
                "stitch" => "M3,3 H21 V21 H3 Z M3,12 H21 M6,9 L9,6 12,9 M12,18 L15,15 18,18",
                "erase" => "M3,15 L12,4 Q13,3 14,4 L21,10 Q22,11 21,12 L13,21 H8 Z M7,10 L16,18 M13,21 H22",
                "pin" => "M8,4 H16 M9,4 V9 L6,13 V15 H18 V13 L15,9 V4 M12,15 V21",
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
