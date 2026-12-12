using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class AppearanceChecks
{
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("All three themes update existing controls and keep readable action colours", () =>
        {
            var capture = new Button { Content = "Снимок", Style = (Style)Application.Current.FindResource("CaptureButton") };
            var input = new TextBox { Text = "Читаемый текст", Style = (Style)Application.Current.FindResource(typeof(TextBox)) };
            var panel = new StackPanel { Width = 300 }; panel.Children.Add(capture); panel.Children.Add(input);
            var window = new Window { Content = panel, Style = (Style)Application.Current.FindResource(typeof(Window)) };
            Color? previous = null;
            try
            {
                foreach (string theme in ThemeService.Choices.Select(choice => choice.Id))
                {
                    ThemeService.Apply(theme); panel.Measure(new Size(300, 200)); panel.Arrange(new Rect(0, 0, 300, 200)); panel.UpdateLayout();
                    var background = ((SolidColorBrush)capture.Background).Color;
                    Require(previous == null || previous != background, "Existing button retained the previous theme"); previous = background;
                    Require(Contrast(background, ((SolidColorBrush)capture.Foreground).Color) >= 4.5, "Capture button lost contrast");
                    Require(Contrast(((SolidColorBrush)input.Background).Color, ((SolidColorBrush)input.Foreground).Color) >= 4.5, "Text field lost contrast");
                    foreach (string role in new[] { "Open", "Paste", "Stitch", "Copy", "Save" }) Require(Contrast(ThemeService.Color(role + "ButtonBrush"), ThemeService.Color(role + "ButtonTextBrush")) >= 4.5, role + " button is unreadable");
                    var renderedText = FindText(capture);
                    Require(renderedText == null || Contrast(background, ((SolidColorBrush)renderedText.Foreground).Color) >= 4.5, "Button caption ignored its foreground colour");
                    Storage.SaveImage(Preview(), Path.Combine(root, "theme-" + theme + "-preview.png"));
                }
                var store = new Storage(Path.Combine(root, "theme-settings")); store.SaveSettings(new AppSettings { Theme = "light" });
                Require(store.LoadSettings().Theme == "light", "Light theme preference was not persisted");
                Require(ThemeService.NextId == "blue" && ThemeService.NormalizeId("unknown") == "blue", "Three-theme cycle or fallback is incorrect");
            }
            finally { window.Close(); ThemeService.Apply("blue"); }
        });
        check("Dragging the horizontal scrollbar right increases the scroll position", () =>
        {
            var bar = new ScrollBar { Style = (Style)Application.Current.FindResource(typeof(ScrollBar)), Orientation = Orientation.Horizontal, Minimum = 0, Maximum = 100, Value = 40, ViewportSize = 20, Width = 300, Height = 12 };
            bar.Measure(new Size(300, 12)); bar.Arrange(new Rect(0, 0, 300, 12)); bar.ApplyTemplate(); bar.UpdateLayout();
            var track = (Track)bar.Template.FindName("PART_Track", bar);
            Require(track.ValueFromDistance(30, 0) > 0, "Horizontal dragging is inverted");
        });
        check("Button and selected tool hover stay visible after the fade and clear on exit", () =>
        {
            var button = new Button { Style = (Style)Application.Current.FindResource("SaveButton") };
            var toggle = new ToggleButton { IsChecked = true, Style = (Style)Application.Current.FindResource(typeof(ToggleButton)) };
            var panel = new StackPanel { Width = 240 };
            panel.Children.Add(button);
            panel.Children.Add(toggle);
            panel.Measure(new Size(240, 200));
            panel.Arrange(new Rect(panel.DesiredSize));
            panel.UpdateLayout();
            var buttonLayer = (Border)button.Template.FindName("HoverLayer", button);
            var toggleLayer = (Border)toggle.Template.FindName("HoverLayer", toggle);
            var toggleBase = (Border)toggle.Template.FindName("Chrome", toggle);
            var toggleShell = (Grid)toggle.Template.FindName("ToggleShell", toggle);
            Require(toggleShell.Children.IndexOf(toggleLayer) > toggleShell.Children.IndexOf(toggleBase),
                "Checked tool fill covers the hover layer");
            foreach (var layer in new[] { buttonLayer, toggleLayer }) EditorChrome.SetHighlighted(layer, true);
            WaitForHoverFade();
            Require(buttonLayer.Opacity == 1 && toggleLayer.Opacity == 1, "Hover disappeared after the transition");
            foreach (var layer in new[] { buttonLayer, toggleLayer }) EditorChrome.SetHighlighted(layer, false);
            WaitForHoverFade();
            Require(buttonLayer.Opacity == 0 && toggleLayer.Opacity == 0, "Hover remained after leaving the button");
        });
        check("Light theme styles modal controls and tray menus with readable text and live theme changes", () =>
        {
            ThemeService.Apply("light"); var dialog = new Views.ResizeDialog(1843, 1117); using var tray = new ThemedTrayMenu();
            try
            {
                tray.Items.Add("Открыть редактор"); tray.ApplyTheme();
                Require(tray.BackColor == ThemeService.DrawingColor("SurfaceBrush") && tray.Items[0].ForeColor == ThemeService.DrawingColor("TextBrush"), "Tray did not use the light palette");
                var content = (FrameworkElement)dialog.Content; content.Measure(new Size(480, 405)); content.Arrange(new Rect(0, 0, 480, 405)); content.UpdateLayout();
                Require(((SolidColorBrush)dialog.Background).Color.R > 220 && ((SolidColorBrush)dialog.Foreground).Color.R < 70, "Modal retained dark-theme colours");
                foreach (var control in Descendants(content).OfType<Control>().Where(c => c is Button or TextBox))
                {
                    Require(Contrast(((SolidColorBrush)control.Background).Color, ((SolidColorBrush)control.Foreground).Color) >= 4.5, "Modal control text is unreadable");
                }
                Require(Contrast(ThemeService.Color("SelectedBrush"), ThemeService.Color("AccentBrush")) >= 4.5, "Selected light-theme item is unreadable");
                var bitmap = new RenderTargetBitmap(480, 405, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content); bitmap.Freeze(); Storage.SaveImage(bitmap, Path.Combine(root, "resize-dialog-light.png"));
                ThemeService.Apply("graphite"); tray.ApplyTheme();
                Require(((SolidColorBrush)dialog.Background).Color.R < 70 && tray.BackColor == ThemeService.DrawingColor("SurfaceBrush"), "Existing modal or tray did not update on theme change");
            }
            finally { dialog.Close(); ThemeService.Apply("blue"); }
        });
    }
    private static void WaitForHoverFade()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(230) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject root)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static TextBlock? FindText(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); if (child is TextBlock text) return text; var found = FindText(child); if (found != null) return found; }
        return null;
    }
    private static double Contrast(Color first, Color second)
    {
        double L(Color color)
        {
            double Channel(byte value) { double n = value / 255.0; return n <= 0.04045 ? n / 12.92 : Math.Pow((n + 0.055) / 1.055, 2.4); }
            return 0.2126 * Channel(color.R) + 0.7152 * Channel(color.G) + 0.0722 * Channel(color.B);
        }
        double a = L(first), b = L(second); return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }
    private static TextBlock Label(string text, double size = 13)
    {
        var label = new TextBlock { Text = text, FontSize = size, FontFamily = new FontFamily("Segoe UI") }; label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush"); return label;
    }
    private static BitmapSource Preview()
    {
        const int width = 1040, height = 620;
        var grid = new Grid { Width = width, Height = height }; grid.SetResourceReference(Panel.BackgroundProperty, "BackgroundBrush");
        grid.SetResourceReference(TextElement.ForegroundProperty, "TextBrush"); grid.SetValue(TextElement.FontFamilyProperty, new FontFamily("Segoe UI")); grid.SetValue(TextElement.FontSizeProperty, 13.0);
        foreach (int row in new[] { 74, 64, 46, 408, 28 }) grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(row) });
        Border Fill(string key, UIElement child, int row)
        {
            var border = new Border { Child = child }; border.SetResourceReference(Border.BackgroundProperty, key); Grid.SetRow(border, row); grid.Children.Add(border); return border;
        }
        var title = new DockPanel { Margin = new Thickness(22, 0, 22, 0), VerticalAlignment = VerticalAlignment.Center };
        var themeLabel = Label("◐ " + ThemeService.CurrentName); themeLabel.HorizontalAlignment = HorizontalAlignment.Right; DockPanel.SetDock(themeLabel, Dock.Right); title.Children.Add(themeLabel);
        title.Children.Add(new Image { Source = new BitmapImage(new Uri("pack://application:,,,/Assets/AppIcon.png")), Width = 43, Height = 43, Margin = new Thickness(0, 0, 12, 0) });
        title.Children.Add(Label("Скриншоты", 22)); Fill("SurfaceBrush", title, 0);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 12, 16, 12) };
        foreach (var action in new[] { ("＋ Снимок", "CaptureButton"), ("Открыть", "OpenButton"), ("Вставить", "PasteButton"), ("Склеить", "StitchButton"), ("Копировать", "CopyButton"), ("Сохранить", "SaveButton") }) actions.Children.Add(new Button { Content = action.Item1, Style = (Style)Application.Current.FindResource(action.Item2), Margin = new Thickness(0, 0, 9, 0), Padding = new Thickness(15, 8, 15, 8) });
        Fill("ToolbarBrush", actions, 1);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(16, 7, 0, 7) };
        foreach (string name in new[] { "• Снимок 1", "• Снимок 2" }) tabs.Children.Add(new Button { Content = name + "   ×", Style = (Style)Application.Current.FindResource(typeof(Button)), Background = (Brush)Application.Current.FindResource(name.EndsWith('2') ? "SelectedBrush" : "CardAltBrush"), Margin = new Thickness(0, 0, 7, 0), Padding = new Thickness(13, 5, 13, 5) }); Fill("TabBarBrush", tabs, 2);
        var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) }); body.ColumnDefinitions.Add(new ColumnDefinition()); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) }); Grid.SetRow(body, 3); grid.Children.Add(body);
        var tools = new StackPanel { Margin = new Thickness(12) };
        tools.Children.Add(Label("ИНСТРУМЕНТЫ", 10));
        foreach (string tool in new[] { "↖  Выбрать", "↗  Стрелка", "□  Прямоугольник", "○  Эллипс", "✎  Перо", "T  Текст", "⊕  Лупа" }) tools.Children.Add(new ToggleButton { Content = tool, Style = (Style)Application.Current.FindResource(typeof(ToggleButton)), IsChecked = tool.Contains("Стрелка"), Margin = new Thickness(0, 3, 0, 0) });
        var left = new Border { Child = tools }; left.SetResourceReference(Border.BackgroundProperty, "ToolSurfaceBrush"); body.Children.Add(left);
        var canvas = new Border { Margin = new Thickness(14), CornerRadius = new CornerRadius(14) }; canvas.SetResourceReference(Border.BackgroundProperty, "WorkspaceBrush"); Grid.SetColumn(canvas, 1); body.Children.Add(canvas);
        var document = new Controls.DrawingSurface(); document.SetDocument(ImageOperations.Render(450, 260, dc => dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 450, 260))));
        document.Add(new Annotation { Tool = EditorTool.Text, X = 35, Y = 28, Text = "Важная деталь", Color = "#FF24364B", FontSize = 26, Bold = true });
        document.Add(new Annotation { Tool = EditorTool.Arrow, X = 48, Y = 190, EndX = 380, EndY = 120, Thickness = 11, ArrowCurve = -0.25, Color = "#FF25B6AF", ArrowRoundness = 0.65 });
        canvas.Child = new Image { Source = document.RenderBitmap(), Stretch = Stretch.Uniform, Margin = new Thickness(24) };
        var properties = new StackPanel { Margin = new Thickness(12) }; properties.Children.Add(Label("СВОЙСТВА", 10)); properties.Children.Add(new TextBlock { Text = "Стрелка", FontSize = 19, Margin = new Thickness(0, 7, 0, 13), Foreground = (Brush)Application.Current.FindResource("TextBrush") });
        foreach (string caption in new[] { "Цвет", "Форма стрелки" })
        {
            var content = new StackPanel(); content.Children.Add(Label(caption, 14)); content.Children.Add(new Slider { Style = (Style)Application.Current.FindResource(typeof(Slider)), Minimum = 0, Maximum = 1, Value = 0.58, Margin = new Thickness(0, 12, 0, 8) });
            if (caption == "Цвет") content.Children.Add(new TextBox { Text = "#FF25B6AF", Style = (Style)Application.Current.FindResource(typeof(TextBox)) });
            else content.Children.Add(Label("Изгиб и мягкие углы", 11));
            properties.Children.Add(new Border { Style = (Style)Application.Current.FindResource("PropertyCard"), Child = content });
        }
        var right = new Border { Child = properties }; right.SetResourceReference(Border.BackgroundProperty, "PropertiesSurfaceBrush"); Grid.SetColumn(right, 2); body.Children.Add(right);
        Fill("ToolbarBrush", new TextBlock { Text = "  Вкладки сохранены: 2", FontFamily = new FontFamily("Segoe UI"), FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Foreground = (Brush)Application.Current.FindResource("MutedBrush") }, 4);
        grid.Measure(new Size(width, height)); grid.Arrange(new Rect(0, 0, width, height)); grid.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(grid); bitmap.Freeze(); return bitmap;
    }
}
