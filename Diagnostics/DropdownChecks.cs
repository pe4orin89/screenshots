using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class DropdownChecks
{
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Menu separators stretch equally, dropdown chevrons are centred and delay matches its label", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings { LastRegion = new Rect(20, 30, 320, 180) };
            try
            {
                foreach (string theme in ThemeService.Choices.Select(choice => choice.Id))
                {
                    ThemeService.Apply(theme); var editor = new MainWindow(true, true);
                    try
                    {
                        var content = (FrameworkElement)editor.Content;
                        content.Measure(new Size(1000, 620)); content.Arrange(new Rect(0, 0, 1000, 620)); content.UpdateLayout();
                        Require(editor.FindName("LongCaptureButton") == null, "Removed capture button is still present");
                        var capture = (Button)editor.FindName("CaptureMenuButton"); var image = (Button)editor.FindName("ImageMenuButton"); var more = (Button)editor.FindName("MoreMenuButton");
                        foreach (var button in new[] { capture, image })
                        {
                            var arrow = Descendants(button).OfType<Chevron>().Single();
                            var bounds = arrow.TransformToAncestor(button).TransformBounds(new Rect(arrow.RenderSize));
                            Require(Math.Abs(bounds.Top + bounds.Height / 2 - button.ActualHeight / 2) <= 0.6, "Dropdown chevron is not vertically centred");
                            if (button == capture) Require(Math.Abs(bounds.Left + bounds.Width / 2 - button.ActualWidth / 2) <= 0.6, "Split-button chevron is not horizontally centred");
                        }
                        foreach (var button in new[] { capture, image, more })
                        {
                            var menu = button.ContextMenu; menu.PlacementTarget = button; menu.ApplyTemplate();
                            menu.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); menu.Arrange(new Rect(menu.DesiredSize)); menu.UpdateLayout();
                            var items = menu.Items.OfType<MenuItem>().ToArray();
                            Require(!items.Any(i => Equals(i.Tag, "scroll") || i.Header?.ToString()?.Contains("длинный", StringComparison.OrdinalIgnoreCase) == true), "Removed mode remains in a menu");
                            foreach (var separator in menu.Items.OfType<Separator>())
                            {
                                var line = (FrameworkElement)separator.Template.FindName("SeparatorLine", separator);
                                var bounds = line.TransformToAncestor(separator).TransformBounds(new Rect(line.RenderSize));
                                double left = bounds.Left, right = separator.ActualWidth - bounds.Right;
                                Require(Math.Abs(left - right) <= 0.5 && line.ActualWidth > menu.ActualWidth * 0.7, "Separator has uneven or reserved menu gutters: " + left + ", " + right);
                            }
                            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(menu.ActualWidth), (int)Math.Ceiling(menu.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                            bitmap.Render(menu); bitmap.Freeze(); Storage.SaveImage(bitmap, Path.Combine(root, "menu-" + theme + "-" + button.Name + ".png"));
                        }
                        var delay = (ComboBox)editor.FindName("DelayCombo"); var label = (TextBlock)editor.FindName("DelayMenuLabel"); var row = (FrameworkElement)editor.FindName("DelayMenuRow");
                        double labelCentre = label.TranslatePoint(new Point(label.ActualWidth / 2, label.ActualHeight / 2), row).Y;
                        double controlCentre = delay.TranslatePoint(new Point(delay.ActualWidth / 2, delay.ActualHeight / 2), row).Y;
                        Require(delay.Margin == new Thickness(0) && Math.Abs(labelCentre - controlCentre) <= 0.6, "Delay combo is shifted above its caption");
                        var repeat = (MenuItem)editor.FindName("RepeatRegionMenuItem");
                        Require(repeat.IsEnabled && repeat.ToolTip?.ToString()?.Contains("320 × 180") == true && repeat.Header.ToString() == "Снять ту же область", "Repeat-region action has no clear description");
                    }
                    finally { editor.DisposeRenderPreview(); }
                }
                App.Settings.LastRegion = null; var empty = new MainWindow(true, true);
                try { Require(!((MenuItem)empty.FindName("RepeatRegionMenuItem")).IsEnabled, "Repeat-region action is enabled before selecting an area"); }
                finally { empty.DisposeRenderPreview(); }
            }
            finally { App.Settings = previous; ThemeService.Apply("blue"); }
        });
    }
    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
}
