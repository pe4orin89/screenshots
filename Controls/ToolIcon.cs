using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Screenshots.Models;

namespace Screenshots.Controls;

public static class ToolIcon
{
    public static FrameworkElement Create(EditorTool tool)
    {
        string data = tool switch
        {
            EditorTool.Select => "M5,3 L5,20 9,15 13,21 16,19 12,13 20,13 Z",
            EditorTool.RegionSelect => "M3,8 V3 H8 M11,3 H14 M17,3 H21 V8 M21,11 V14 M21,17 V21 H16 M13,21 H10 M7,21 H3 V16 M3,13 V11",
            EditorTool.Arrow => "M4,20 L20,4 M13,4 H20 V11",
            EditorTool.Line => "M4,20 L20,4",
            EditorTool.Rectangle => "M5,5 H19 Q21,5 21,7 V17 Q21,19 19,19 H5 Q3,19 3,17 V7 Q3,5 5,5 Z",
            EditorTool.ProcessBlock => "M6,5 H18 Q21,5 21,8 V17 Q21,20 18,20 H6 Q3,20 3,17 V8 Q3,5 6,5 M7,10 H17 M7,14 H14",
            EditorTool.ProcessConnector => "M3,6 H8 V18 H20 M15,13 L20,18 15,23",
            EditorTool.Ellipse => "M12,3 A9,9 0 1 1 11.99,3",
            EditorTool.Pen => "M4,20 L5,15 16,4 20,8 9,19 Z M13,7 L17,11 M5,15 L9,19",
            EditorTool.Highlight => "M4,15 L13,4 20,10 11,20 Z M3,22 H19 M7,12 L14,18",
            EditorTool.Text => "M4.5,8 V4.5 H19.5 V8 M12,4.5 V20 M8.5,20 H15.5",
            EditorTool.Pixelate => "M3,3 H8 V8 H3 Z M10,3 H15 V8 H10 Z M17,3 H22 V8 H17 Z M3,10 H8 V15 H3 Z M10,10 H15 V15 H10 Z M17,10 H22 V15 H17 Z M3,17 H8 V22 H3 Z M10,17 H15 V22 H10 Z M17,17 H22 V22 H17 Z",
            EditorTool.Blur => "M4,6 C8,2 16,2 20,6 M2,10 C7,6 17,6 22,10 M2,14 C7,18 17,18 22,14 M4,18 C8,22 16,22 20,18",
            EditorTool.Step => "M12,3 A9,9 0 1 1 11.99,3 M9,10 L12,8 V17 M9,17 H15",
            EditorTool.Spotlight => "M3,3 H21 V21 H3 Z M8,8 H16 V16 H8 Z M3,3 L8,8 M21,21 L16,16 M21,3 L16,8 M3,21 L8,16",
            EditorTool.Magnify => "M10,3 A7,7 0 1 1 9.99,3 M15,15 L22,22 M6,10 H14 M10,6 V14",
            EditorTool.Crop => "M7,2 V17 H22 M2,7 H17 V22",
            EditorTool.Eyedropper => "M4,20 L5,15 16,4 20,8 9,19 Z M13,4 L20,11 M4,20 L2,22",
            EditorTool.RemoveStrip => "M4,3 H20 V8 H4 Z M4,16 H20 V21 H4 Z M2,12 H22",
            _ => "M4,4 H20 V20 H4 Z"
        };
        var path = new Path { Data = Geometry.Parse(data), StrokeThickness = 1.85, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
        path.SetBinding(Shape.StrokeProperty, new Binding { Path = new PropertyPath(TextElement.ForegroundProperty), RelativeSource = RelativeSource.Self });
        var canvas = new Canvas { Width = 24, Height = 24, IsHitTestVisible = false }; canvas.Children.Add(path);
        return new Viewbox { Child = canvas, Width = 21, Height = 21, Stretch = Stretch.Uniform, IsHitTestVisible = false };
    }
}
