using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Flyout Options(Button anchor, string title, Control body)
    {
        var flyout = new Flyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10), LastChildFill = true };
        var close = IconButton("close", "Close", () => flyout.Hide(), height: 24); close.Classes.Add("close");
        DockPanel.SetDock(close, Dock.Right); header.Children.Add(close);
        header.Children.Add(new TextBlock { Text = Words.T(title), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var panel = new StackPanel { Spacing = 8 }; panel.Children.Add(header);
        panel.Children.Add(new ScrollViewer { Content = body, MaxHeight = Math.Max(180, ClientSize.Height - 210), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        flyout.Content = panel; flyout.ShowAt(anchor); return flyout;
    }
    private void ShowColours(Button anchor)
    {
        var mark = Active.Selected ?? preferences.For(scene.Tool);
        var panel = new StackPanel { Width = 270, Spacing = 14 };
        Flyout flyout = null!;
        var values = new[] { "#FFFFFFFF", "#FFE5E7EB", "#FFD1D5DB", "#FF6B7280", "#FF252528", "#FF000000", "#FFEA6474", "#FFFFD166", "#FFFFEDC2", "#FFDDEFE5", "#FF4DBF8D", "#FF53D8CB", "#FFD9E9F5", "#FF5AA5FF", "#FFA88CFF", "#FFF0DDF1" };
        void Add(string title, string initial, Action<Mark, string> change)
        {
            string selected = initial;
            var group = new StackPanel { Spacing = 7 };
            var caption = new DockPanel(); var sample = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.Parse(initial)), BorderBrush = Palette["Border"], BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(sample, Dock.Right); caption.Children.Add(sample);
            caption.Children.Add(new TextBlock { Text = Words.T(title), FontSize = 11, VerticalAlignment = VerticalAlignment.Center }); group.Children.Add(caption);
            var swatches = new WrapPanel { Orientation = Orientation.Horizontal };
            foreach (string value in values)
            {
                string colour = value;
                var button = new Button { Width = 24, Height = 24, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(0, 0, 7, 7), CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.Parse(value)), BorderBrush = initial == value ? Palette["Accent"] : Palette["Border"], BorderThickness = new Thickness(initial == value ? 2 : 1) };
                ToolTip.SetTip(button, value);
                button.Click += (_, _) => { selected = colour; Change(m => change(m, colour)); sample.Background = new SolidColorBrush(Color.Parse(colour)); foreach (var sibling in swatches.Children.OfType<Button>()) { sibling.BorderBrush = sibling == button ? Palette["Accent"] : Palette["Border"]; sibling.BorderThickness = new Thickness(sibling == button ? 2 : 1); } };
                swatches.Children.Add(button);
            }
            group.Children.Add(swatches);
            var palette = Command("Palette…", "Colour", () => Run(async () =>
            {
                flyout.Hide(); string? value = await Colour(this, selected);
                if (value != null) Change(m => change(m, value));
            }));
            palette.HorizontalAlignment = HorizontalAlignment.Stretch; group.Children.Add(palette); panel.Children.Add(group);
        }
        Add(mark.Tool == Tool.Step ? "Number colour" : mark.Tool == Tool.ProcessConnector ? "Arrow colour" : "Colour", mark.Color, (m, c) => { m.Color = c; if (m.Tool == Tool.Step) m.StepColorsSeparated = true; });
        if (mark.Tool is Tool.Rectangle or Tool.Ellipse or Tool.Text or Tool.ProcessBlock or Tool.Step)
            Add(mark.Tool == Tool.Step ? "Circle colour" : "Fill", mark.Fill, (m, c) => { m.Fill = c; if (m.Tool == Tool.Step) m.StepColorsSeparated = true; });
        if (mark.Tool == Tool.ProcessBlock) Add("Arrow colour", mark.ConnectorColor ?? mark.Color, (m, c) => m.ConnectorColor = c);
        flyout = Options(anchor, "Colour", panel);
    }
    private void ShapeOptions(Button anchor)
    {
        var mark = Active.Selected ?? preferences.For(scene.Tool);
        var panel = new StackPanel { Width = 260, Spacing = 10 };
        var changes = new List<Action<Mark>>();
        void Add(string caption, double initial, double min, double max, Action<Mark, double> apply)
        {
            var input = Number(initial, 60); input.Height = 28; input.MinHeight = 0;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            row.Children.Add(new TextBlock { Text = Words.T(caption), FontSize = 11, VerticalAlignment = VerticalAlignment.Center }); Grid.SetColumn(input, 1); row.Children.Add(input); panel.Children.Add(row);
            var slider = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(initial, min, max) };
            slider.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) input.Text = slider.Value.ToString("0.##", CultureInfo.InvariantCulture); };
            input.LostFocus += (_, _) => { if (double.TryParse(input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)) slider.Value = Math.Clamp(value, min, max); };
            panel.Children.Add(slider); changes.Add(m => apply(m, Read(input, min, max)));
        }
        bool effect = mark.Tool is Tool.Pixelate or Tool.Blur or Tool.Magnify;
        if (effect)
        {
            double initial = mark.Tool == Tool.Pixelate ? mark.PixelSize : mark.Tool == Tool.Magnify ? mark.Magnification : mark.BlurRadius;
            Add(mark.Tool == Tool.Magnify ? "Magnification" : "Strength", initial, mark.Tool == Tool.Pixelate ? 2 : 1, mark.Tool == Tool.Magnify ? 8 : mark.Tool == Tool.Pixelate ? 200 : 100,
                (m, v) => { if (m.Tool == Tool.Pixelate) m.PixelSize = v; else if (m.Tool == Tool.Magnify) m.Magnification = v; else m.BlurRadius = v; });
        }
        else
        {
            Add("Thickness", mark.Thickness, 1, 80, (m, v) => m.Thickness = v);
            if (mark.Tool == Tool.Arrow)
            {
                Add("Bend", mark.ArrowCurve, -1, 1, (m, v) => { m.ArrowCurve = v; m.ArrowControl1 = m.ArrowControl2 = null; });
                Add("Roundness", mark.ArrowRoundness, 0, 1, (m, v) => m.ArrowRoundness = v);
                panel.Children.Add(Command("Straighten", "Straighten", () => Change(m => { m.ArrowCurve = 0; m.ArrowControl1 = m.ArrowControl2 = null; })));
            }
        }
        Flyout flyout = null!;
        var apply = Command("Apply", "Apply", () => { Change(m => { foreach (var change in changes) change(m); }); flyout.Hide(); }, "capture");
        apply.HorizontalAlignment = HorizontalAlignment.Right; apply.Margin = new Thickness(0, 6, 0, 0); panel.Children.Add(apply);
        flyout = Options(anchor, effect ? "Strength" : "Shape", panel);
    }
    private void FontOptions(Button anchor)
    {
        var mark = Active.Selected ?? preferences.For(scene.Tool);
        var panel = new StackPanel { Width = 250, Spacing = 10 };
        var input = Number(mark.FontSize, 70); input.Height = 28; input.MinHeight = 0;
        var slider = new Slider { Minimum = 6, Maximum = 120, Value = Math.Clamp(mark.FontSize, 6, 120) };
        slider.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) input.Text = slider.Value.ToString("0.##", CultureInfo.InvariantCulture); };
        panel.Children.Add(input); panel.Children.Add(slider);
        Flyout flyout = null!;
        panel.Children.Add(Command("Apply", "Apply", () => { Change(m => m.FontSize = Read(input, 6, 600)); flyout.Hide(); }, "capture"));
        flyout = Options(anchor, "Font size", panel);
    }
    private void FontList(Button anchor)
    {
        var mark = Active.Selected ?? preferences.For(scene.Tool);
        var fonts = new ListBox { Width = 260, Height = 300, ItemsSource = FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().OrderBy(name => name).ToArray(), SelectedItem = mark.FontFamily, Background = Palette["Input"], Foreground = Palette["Text"] };
        var flyout = Options(anchor, "Font", fonts);
        fonts.SelectionChanged += (_, _) => { if (fonts.SelectedItem is string family) { Change(m => m.FontFamily = family); flyout.Hide(); } };
    }
}
