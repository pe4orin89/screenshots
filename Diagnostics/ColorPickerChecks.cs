using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class ColorPickerChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("HSV color conversion preserves RGB values and alpha; rectangle and hue picks clamp at their edges", () =>
        {
            foreach (string hex in ColorPickerDialog.Presets.Append("#802A9BCC").Append("#0000FF7F"))
            {
                var color = (Color)ColorConverter.ConvertFromString(hex); var hsv = HsvColorSelector.ToHsv(color); var roundTrip = HsvColorSelector.FromHsv(hsv.H, hsv.S, hsv.V, color.A);
                Require(Math.Abs(color.R - roundTrip.R) <= 1 && Math.Abs(color.G - roundTrip.G) <= 1 && Math.Abs(color.B - roundTrip.B) <= 1 && color.A == roundTrip.A, "HSV changed the color: " + hex);
            }
            var selector = new HsvColorSelector { Width = 300, Height = 180, SelectedColor = Color.FromArgb(128, 255, 0, 0) }; Layout(selector, new Size(300, 180));
            selector.PickAt(selector.ColorArea.TopRight, false); Require(selector.SelectedColor == Color.FromArgb(128, 255, 0, 0), "Top right is not the pure hue");
            selector.PickAt(selector.ColorArea.TopLeft, false); Require(selector.SelectedColor == Color.FromArgb(128, 255, 255, 255), "Top left is not white");
            selector.PickAt(new Point(1000, 1000), false); Require(selector.SelectedColor == Color.FromArgb(128, 0, 0, 0), "Outside drag did not clamp to black");
            selector.PickAt(new Point(selector.HueArea.Left + 1, selector.HueArea.Top + selector.HueArea.Height / 2), true); selector.PickAt(selector.ColorArea.TopRight, false);
            Require(selector.SelectedColor.A == 128 && selector.SelectedColor.R <= 1 && selector.SelectedColor.G == 255 && selector.SelectedColor.B == 255, "Selecting a hue at black lost the hue or opacity");
        });
        check("Color dialog synchronises HEX, presets, opacity and selector without accepting partial codes", () =>
        {
            var dialog = new ColorPickerDialog(Colors.Red);
            try
            {
                var content = (FrameworkElement)dialog.Content; Layout(content, new Size(410, 575));
                var hex = Descendants(content).OfType<TextBox>().Single(x => x.Name == "HexInput"); var alpha = Descendants(content).OfType<Slider>().Single(x => x.Name == "AlphaInput"); var apply = Descendants(content).OfType<Button>().Single(x => x.Name == "ColorApplyButton"); var selector = Descendants(content).OfType<HsvColorSelector>().Single();
                hex.Text = "#8058A6FF"; Require(dialog.SelectedColor == Color.FromArgb(128, 88, 166, 255) && alpha.Value == 128 && selector.SelectedColor == dialog.SelectedColor && apply.IsEnabled, "Valid HEX did not update the controls");
                var old = dialog.SelectedColor; hex.Text = "#8"; Require(!apply.IsEnabled && dialog.SelectedColor == old, "Partial HEX changed the selected color");
                alpha.Value = 255; Require(apply.IsEnabled && hex.Text == "#FF58A6FF" && dialog.SelectedColor.A == 255, "Opacity did not repair the code");
                var swatch = Descendants(content).OfType<Button>().First(b => Equals(b.ToolTip, "#FFF0F0F0")); swatch.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Require(hex.Text == "#FFF0F0F0" && dialog.SelectedColor.R == 240, "Preset was not applied");
                Require(!ColorPickerDialog.TryParseHex("#GGGGGG", out _) && !ColorPickerDialog.TryParseHex("red", out _) && !ColorPickerDialog.TryParseHex("#12345", out _) && ColorPickerDialog.TryParseHex("#abcdef", out var color) && color.A == 255, "HEX validation is incorrect");
            }
            finally { dialog.Close(); }
        });
        check("Canvas presets change only the pending color until Apply and preserve dimensions, text and undo", () =>
        {
            var window = new MainWindow(true, true);
            try
            {
                ((Button)window.FindName("AddTabButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); var s = (DrawingSurface)window.FindName("Surface"); s.Add(new Annotation { Tool = EditorTool.Text, X = 40, Y = 60, Text = "Сохранить текст" });
                var colors = ((ColorChoice)window.FindName("CanvasColourInput")).Swatches; Require(colors.Children.Count == ColorPickerDialog.Presets.Length, "Canvas has no preset swatches");
                var original = s.Image; int history = s.ExportSession().Undo.Count;
                colors.Children.OfType<Button>().Single(b => Equals(b.Tag, "#FFF0F0F0")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Require(ReferenceEquals(original, s.Image), "Choosing a preset resized or recolored before Apply");
                var popup = (Popup)window.FindName("CanvasPopup"); var child = (FrameworkElement)popup.Child; Layout(child, new Size(300, 530));
                Descendants(child).OfType<Button>().Single(b => Equals(b.Content, L.T("Применить"))).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(s.CanvasColor == "#FFF0F0F0" && s.Image!.PixelWidth == 1280 && s.Image.PixelHeight == 720 && s.Objects.Single().Text == "Сохранить текст" && s.ExportSession().Undo.Count == history + 1, "Canvas color lost dimensions, content or atomic undo");
                s.Undo(); Require(ReferenceEquals(s.Image, original) && s.CanvasColor == "#FFFFFFFF", "Canvas color undo lost the original background");
            }
            finally { window.DisposeRenderPreview(); }
        });
        check("Color picker keeps Apply and Cancel visible in short windows, at larger text sizes and in every theme", () =>
        {
            try
            {
                foreach (string theme in ThemeService.Choices.Select(c => c.Id))
                {
                    ThemeService.Apply(theme); var dialog = new ColorPickerDialog(Color.FromArgb(180, 88, 166, 255));
                    try
                    {
                        var content = (FrameworkElement)dialog.Content;
                        foreach (var size in new[] { new Size(410, 575), new Size(360, 320) })
                        {
                            dialog.FontSize = size.Height < 400 ? 18 : 12; Layout(content, size);
                            foreach (var button in Descendants(content).OfType<Button>().Where(b => b.Name is "ColorApplyButton" or "ColorCancelButton"))
                            {
                                Rect bounds = button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize)); Require(bounds.Left >= 0 && bounds.Right <= size.Width && bounds.Top >= 0 && bounds.Bottom <= size.Height && button.ActualHeight >= 28, "Color dialog action is clipped: " + theme);
                            }
                            if (size.Height > 400) { var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content); Storage.SaveImage(bitmap, Path.Combine(root, "color-picker-" + theme + ".png")); }
                        }
                    }
                    finally { dialog.Close(); }
                }
            }
            finally { ThemeService.Apply("blue"); }
        });
    }
    private static void Layout(FrameworkElement element, Size size) { element.Measure(size); element.Arrange(new Rect(size)); element.UpdateLayout(); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
}
