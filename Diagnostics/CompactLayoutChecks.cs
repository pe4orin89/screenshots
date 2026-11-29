using System;
using System.Globalization;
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

public static class CompactLayoutChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Compact editor gives the screenshot the available space and keeps every tool accessible", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings();
            try
            {
                foreach (string theme in ThemeService.Choices.Select(choice => choice.Id))
                {
                    ThemeService.Apply(theme);
                    var editor = new MainWindow(true, true);
                    try
                    {
                        editor.PrepareRenderPreview(Sample(), EditorTool.Select);
                        var content = (FrameworkElement)editor.Content;
                        foreach (var size in new[] { new Size(1000, 560), new Size(1420, 900) })
                        {
                            Layout(content, size);
                            var workspace = (FrameworkElement)editor.FindName("Workspace");
                            var pane = (FrameworkElement)editor.FindName("PropertiesPane");
                            Require(pane.Visibility == Visibility.Collapsed, "Empty inspector took space from the screenshot");
                            Require(workspace.ActualWidth >= size.Width - 2 && workspace.ActualHeight >= size.Height - 170, "Editor chrome consumes too much space");
                            var tools = (StackPanel)editor.FindName("ToolsPanel"); var scroll = (ScrollViewer)editor.FindName("ToolsScroll");
                            Require(tools.Children.Count == Enum.GetValues<EditorTool>().Length - 3, "Tool missing from the compact row");
                            Require(tools.ActualWidth <= scroll.ViewportWidth + 1, "Some tool icons are clipped at the minimum window width");
                            var commands = (Grid)((Border)editor.FindName("CommandsBar")).Child;
                            var mainActions = (FrameworkElement)commands.Children[0];
                            Require(mainActions.DesiredSize.Width <= mainActions.ActualWidth + 1, "Command buttons overlap at minimum width");
                            var frame = (FrameworkElement)editor.FindName("CanvasFrame");
                            var bounds = frame.TransformToAncestor(workspace).TransformBounds(new Rect(frame.RenderSize));
                            Require(Math.Abs(bounds.Left + bounds.Width / 2 - workspace.ActualWidth / 2) < 2 && Math.Abs(bounds.Top + bounds.Height / 2 - workspace.ActualHeight / 2) < 2, "Fit image is no longer centred");
                            if (size.Width == 1420) Save(content, size, Path.Combine(root, "compact-" + theme + "-preview.png"));
                        }
                    }
                    finally { editor.DisposeRenderPreview(); }
                }
            }
            finally { App.Settings = previous; ThemeService.Apply("blue"); }
        });
        check("Top options and layers overlay never resize or move the screenshot; focus mode restores the view", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings(); var editor = new MainWindow(true, true);
            try
            {
                editor.PrepareRenderPreview(Sample(), EditorTool.Text); var content = (FrameworkElement)editor.Content; var size = new Size(1180, 760); Layout(content, size);
                var surface = (DrawingSurface)editor.FindName("Surface"); var workspace = (FrameworkElement)editor.FindName("Workspace"); var pane = (FrameworkElement)editor.FindName("PropertiesPane");
                Require(pane.Visibility == Visibility.Collapsed && ((FrameworkElement)editor.FindName("OptionsBar")).Visibility == Visibility.Visible, "Permanent inspector remains");
                var delay = (ComboBox)editor.FindName("DelayCombo"); delay.SelectedIndex = 1; Require(((Button)editor.FindName("CaptureActionButton")).Content.ToString()!.Contains("3 с"), "Capture delay is inaccessible"); delay.SelectedIndex = 0;
                surface.Add(new Annotation { Tool = EditorTool.Text, Text = "Test", X = 200, Y = 100 }); Layout(content, size);
                var point = new Point(260, 180); var expected = surface.TranslatePoint(point, content); double width = workspace.ActualWidth;
                var layers = (Popup)editor.FindName("LayersPopup");
                Click(editor, "PropertiesButton"); Layout(content, size);
                // WPF defers native popup creation until the owner is loaded. This render-only owner stays off screen.
                Require(Equals(layers.ReadLocalValue(Popup.IsOpenProperty), true), "Layers did not request opening");
                Require(workspace.ActualWidth == width && (surface.TranslatePoint(point, content) - expected).Length < .1, "Layers moved the image");
                Layout((FrameworkElement)layers.Child, new Size(280, 500));
                Descendants(layers.Child).OfType<Button>().First(b => Equals(b.Content, "×")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(Equals(layers.ReadLocalValue(Popup.IsOpenProperty), false), "Layers cannot close");
                foreach (int i in Enumerable.Range(0, 6))
                {
                    surface.Select(i % 2 == 0 ? null : surface.Objects[0]); Layout(content, size);
                    Require(workspace.ActualWidth == width && (surface.TranslatePoint(point, content) - expected).Length < .1, "A missed selection moved the image");
                }
                var image = surface.Image; Click(editor, "FocusButton"); Layout(content, size);
                Require(workspace.ActualHeight >= size.Height - 1 && ((FrameworkElement)editor.FindName("OptionsBar")).Visibility == Visibility.Collapsed, "Focus mode left options visible");
                Click(editor, "FocusExit"); Layout(content, size); Require(ReferenceEquals(image, surface.Image) && pane.Visibility == Visibility.Collapsed, "Leaving focus lost the document");
            }
            finally { editor.DisposeRenderPreview(); App.Settings = previous; }
        });
        check("Font controls keep a fixed position, clear outside text context, and every option popup fits all themes", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings();
            try
            {
                foreach (string theme in ThemeService.Choices.Select(c => c.Id))
                {
                    ThemeService.Apply(theme); var editor = new MainWindow(true, true);
                    try
                    {
                        editor.PrepareRenderPreview(Sample(), EditorTool.Text); var content = (FrameworkElement)editor.Content; var size = new Size(1000, 560); Layout(content, size);
                        var bar = (FrameworkElement)editor.FindName("OptionsBar"); var font = (ComboBox)editor.FindName("FontInput"); var fontSize = (TextBox)editor.FindName("FontSizeInput"); var origin = font.TranslatePoint(new Point(), bar);
                        Require(font.IsEnabled && font.Text.Length > 0 && fontSize.Text.Length > 0, "Text font controls missing");
                        foreach (var control in Descendants(bar).OfType<Control>().Where(c => c.Visibility == Visibility.Visible && c.ActualHeight > 0 && c.TemplatedParent == null))
                        { var b = control.TransformToAncestor(bar).TransformBounds(new Rect(control.RenderSize)); Require(b.Left >= 0 && b.Right <= bar.ActualWidth && b.Top >= 0 && b.Bottom <= bar.ActualHeight, "Options control clipped: " + control.Name + " " + b); }
                        var tools = (StackPanel)editor.FindName("ToolsPanel"); tools.Children.OfType<ToggleButton>().Single(b => Equals(b.Tag, EditorTool.Arrow)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Layout(content, size);
                        Require(!font.IsEnabled && font.Text == "" && fontSize.Text == "" && (font.TranslatePoint(new Point(), bar) - origin).Length < .01, "Font fields moved or show unrelated values");
                        foreach (string name in new[] { "ColorPopup", "ShapePopup", "StylesPopup", "TransformPopup", "LayersPopup", "CanvasPopup" })
                        {
                            var popup = (Popup)editor.FindName(name); var child = (FrameworkElement)popup.Child; child.Measure(new Size(310, 540)); child.Arrange(new Rect(child.DesiredSize)); child.UpdateLayout();
                            Require(child.ActualWidth <= 310 && child.ActualHeight <= 540, "Popup exceeds available area: " + name);
                            foreach (var button in Descendants(child).OfType<Button>().Where(b => b.IsVisible)) Require(button.ActualHeight >= 24, "Popup action is unusable");
                        }
                    }
                    finally { editor.DisposeRenderPreview(); }
                }
            }
            finally { App.Settings = previous; ThemeService.Apply("blue"); }
        });
    }
    private static void Click(MainWindow editor, string name) => ((ButtonBase)editor.FindName(name)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    private static void Layout(FrameworkElement content, Size size) { content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout(); }
    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var descendant in Descendants(child)) yield return descendant; }
    }
    private static void Save(Visual visual, Size size, string path)
    { var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual); bitmap.Freeze(); Storage.SaveImage(bitmap, path); }
    private static BitmapSource Sample() => ImageOperations.Render(1100, 680, dc =>
    {
        Brush B(string hex) => new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        void Text(string value, int size, string hex, double x, double y) => dc.DrawText(new FormattedText(value, CultureInfo.GetCultureInfo("ru-RU"), FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, B(hex), 1), new Point(x, y));
        dc.DrawRectangle(B("#F5F7FA"), null, new Rect(0, 0, 1100, 680));
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1100, 64));
        Text("Проект", 20, "#172D43", 30, 18); Text("Обзор       Задачи       Материалы", 14, "#62758C", 178, 24);
        Text("План релиза", 32, "#172D43", 60, 108); Text("Пример снимка для проверки интерфейса", 15, "#62758C", 62, 156);
        for (int i = 0; i < 3; i++)
        {
            var card = new Rect(60 + i * 330, 215, 310, 128); dc.DrawRoundedRectangle(Brushes.White, new Pen(B("#E0E7EF"), 1), card, 10, 10);
            Text(new[] { "Захват", "Разметка", "Экспорт" }[i], 19, "#172D43", card.X + 22, card.Y + 22);
            Text(new[] { "Область и окно", "Стрелки и подписи", "Сохранить и скопировать" }[i], 14, "#62758C", card.X + 22, card.Y + 62);
        }
        dc.DrawRoundedRectangle(Brushes.White, new Pen(B("#E0E7EF"), 1), new Rect(60, 372, 970, 230), 10, 10);
        Text("Рабочие материалы", 19, "#172D43", 84, 395);
        for (int i = 0; i < 3; i++)
        { dc.DrawLine(new Pen(B("#E9EEF4"), 1), new Point(84, 442 + i * 48), new Point(1006, 442 + i * 48)); Text(new[] { "Главный экран", "Подсказки для пользователя", "Настройки приложения" }[i], 14, "#415B75", 84, 455 + i * 48); Text("Готово", 13, "#168576", 905, 455 + i * 48); }
    });
}
