using System;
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
                        editor.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Select);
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
                        var overflow = (FrameworkElement)editor.FindName("MoreToolsButton");
                        foreach (var button in new FrameworkElement[] { capture, image, more, overflow })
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
                            bitmap.Render(menu); bitmap.Freeze();
                            foreach (var item in items.Where(i => i.IsEnabled && i.Visibility == Visibility.Visible && !i.IsChecked && i.Icon is FrameworkElement))
                                Require(IconHasInk(menu, item, bitmap), $"The {theme} menu reserved space but did not draw the icon for {item.Header}");
                            Storage.SaveImage(bitmap, Path.Combine(root, "menu-" + theme + "-" + button.Name + ".png"));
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
        check("Command menus, fonts and layers show fitting lists and scroll in a short viewport", () =>
        {
            var editor = new MainWindow(true, true);
            try
            {
                editor.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Text);
                var menu = ((Button)editor.FindName("ImageMenuButton")).ContextMenu;
                menu.MaxHeight = 740;
                Layout(menu);
                Require(menu.ActualHeight > 240, "The image menu fixture must have more than a few rows");
                var menuScroll = Descendants(menu).OfType<ScrollViewer>().First();
                Require(menuScroll.ComputedVerticalScrollBarVisibility == Visibility.Collapsed, "A fitting menu has a vertical scrollbar");
                menu.MaxHeight = 190;
                Layout(menu);
                Require(menuScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible && menuScroll.ScrollableHeight > 0, "The clipped menu has no way to reach the bottom");

                var font = (ComboBox)editor.FindName("FontInput");
                font.ItemsSource = Enumerable.Range(1, 17).Select(index => "Sample font " + index).ToArray();
                font.ApplyTemplate();
                var dropdown = (Popup)font.Template.FindName("PART_Popup", font);
                var panel = (Border)dropdown.Child;
                var scroll = (ScrollViewer)panel.Child;
                PopupSizing.Fit(dropdown, new PopupSizing.Room(100, 780));
                Layout(panel);
                Require(panel.DesiredSize.Height > 280 && scroll.ComputedVerticalScrollBarVisibility == Visibility.Collapsed, "A fitting font list was held to the former 280-pixel cap");
                PopupSizing.Fit(dropdown, new PopupSizing.Room(430, 170), preferAbove: true);
                Layout(panel);
                Require(panel.DesiredSize.Height <= 430 && scroll.ComputedVerticalScrollBarVisibility == Visibility.Visible, "Font list did not scroll in the smaller space");
                var placement = dropdown.CustomPopupPlacementCallback(panel.DesiredSize, new Size(220, 32), new Point()).Single();
                Require(placement.Point.Y == -panel.DesiredSize.Height, "Font list did not use the space above the anchor");

                var surface = (DrawingSurface)editor.FindName("Surface");
                for (int index = 0; index < 12; index++)
                    surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = index * 4, Y = 25, EndX = index * 4 + 18, EndY = 45 });
                var layers = (Popup)editor.FindName("LayersPopup");
                var layersCard = (Border)layers.Child;
                var objects = (ListBox)editor.FindName("ObjectsList");
                PopupSizing.Fit(layers, new PopupSizing.Room(740, 30), preferAbove: true);
                Layout(layersCard);
                var layersScroll = Descendants(objects).OfType<ScrollViewer>().First();
                Require(objects.ActualHeight > 180 && layersScroll.ComputedVerticalScrollBarVisibility == Visibility.Collapsed, "Layers held a fitting list to the old cap");
                PopupSizing.Fit(layers, new PopupSizing.Room(280, 30), preferAbove: true);
                Layout(layersCard);
                Require(layersScroll.ComputedVerticalScrollBarVisibility == Visibility.Visible && layersCard.DesiredSize.Height <= 280,
                    "The layers list did not shrink and scroll to fit the window");
            }
            finally { editor.DisposeRenderPreview(); }
        });
    }
    private static void Layout(FrameworkElement element)
    {
        element.Measure(new Size(500, double.PositiveInfinity));
        element.Arrange(new Rect(element.DesiredSize));
        element.UpdateLayout();
    }
    private static bool IconHasInk(ContextMenu menu, MenuItem item, BitmapSource bitmap)
    {
        var icon = (FrameworkElement)item.Icon;
        var bounds = icon.TransformToAncestor(menu).TransformBounds(new Rect(icon.RenderSize));
        int width = (int)Math.Floor(bounds.Width), height = (int)Math.Floor(bounds.Height);
        if (width <= 2 || height <= 2) return false;
        byte[] pixels = new byte[width * height * 4];
        bitmap.CopyPixels(new Int32Rect((int)Math.Ceiling(bounds.X), (int)Math.Ceiling(bounds.Y), width, height), pixels, width * 4, 0);
        Color background = ThemeService.Color(item.IsHighlighted ? "HoverBrush" : "CardBrush");
        return Enumerable.Range(0, width * height).Count(i =>
            Math.Abs(pixels[i * 4] - background.B) + Math.Abs(pixels[i * 4 + 1] - background.G) + Math.Abs(pixels[i * 4 + 2] - background.R) > 70) >= 6;
    }
    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
}
