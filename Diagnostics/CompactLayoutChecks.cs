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
                        foreach (var size in new[] { new Size(600, 440), new Size(1420, 900) })
                        {
                            Layout(content, size);
                            var workspace = (FrameworkElement)editor.FindName("Workspace");
                            Require(editor.FindName("PropertiesPane") == null, "A permanent inspector took space from the screenshot");
                            Require(workspace.ActualWidth >= size.Width - 2 && workspace.ActualHeight >= size.Height - 170, "Editor chrome consumes too much space");
                            var tools = (StackPanel)editor.FindName("ToolsPanel");
                            var extra = (ToggleButton)editor.FindName("MoreToolsButton");
                            var island = (FrameworkElement)editor.FindName("AnnotationBar");
                            var required = new[] { EditorTool.Select, EditorTool.RegionSelect, EditorTool.Arrow, EditorTool.Rectangle,
                                EditorTool.Text, EditorTool.Step, EditorTool.ProcessBlock };
                            var buttons = tools.Children.OfType<ToggleButton>().ToArray();
                            Require(buttons.Select(button => (EditorTool)button.Tag).SequenceEqual(required), "The primary tool order changed");
                            Require(extra.ContextMenu.Items.Count + required.Length == MainWindow.EditorTools.Count, "A tool is missing from the island or its menu");
                            Require(!extra.ContextMenu.Items.OfType<MenuItem>().Any(item => Equals(item.Tag, EditorTool.RegionSelect)),
                                "Region selection is duplicated in the overflow menu");
                            Require(island.ActualWidth < size.Width && Math.Abs(island.TranslatePoint(new Point(island.ActualWidth / 2, 0), workspace).X - size.Width / 2) <= 1,
                                "The island is clipped or off-centre at the minimum window width");
                            var imageButton = (Button)editor.FindName("ImageMenuButton");
                            var chevron = Descendants(imageButton).OfType<Chevron>().Single();
                            Require(chevron.TranslatePoint(new Point(chevron.ActualWidth, 0), imageButton).X < imageButton.ActualWidth,
                                "The Image dropdown chevron is clipped");
                            Require(imageButton.ContextMenu.Items.OfType<MenuItem>().All(item => item.Icon is ActionIcon),
                                "An image menu action has no icon");
                            var commands = (Grid)((Border)editor.FindName("CommandsBar")).Child;
                            var mainActions = (FrameworkElement)commands.Children[0];
                            Require(mainActions.DesiredSize.Width <= mainActions.ActualWidth + 1, "Command buttons overlap at minimum width");
                            var frame = (FrameworkElement)editor.FindName("CanvasFrame");
                            var bounds = frame.TransformToAncestor((FrameworkElement)editor.FindName("CanvasScroll")).TransformBounds(new Rect(frame.RenderSize));
                            Require(Math.Abs(bounds.Left + bounds.Width / 2 - workspace.ActualWidth / 2) < 2 && Math.Abs(bounds.Top + bounds.Height / 2 - ((FrameworkElement)editor.FindName("CanvasScroll")).ActualHeight / 2) < 2, "Fit image is no longer centred");
                            VerifyIslandOverCanvas(editor);
                            if (size.Width == 600)
                            {
                                var region = buttons.Single(button => Equals(button.Tag, EditorTool.RegionSelect));
                                region.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                                Require(region.IsChecked == true && extra.IsChecked == false &&
                                    ((DrawingSurface)editor.FindName("Surface")).Tool == EditorTool.RegionSelect,
                                    "The island button did not activate region copying");
                                buttons[0].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                            }
                            if (size.Width == 1420) Save(content, size, Path.Combine(root, "compact-" + theme + "-preview.png"));
                        }
                    }
                    finally { editor.DisposeRenderPreview(); }
                }
            }
            finally { App.Settings = previous; ThemeService.Apply("blue"); }
        });
        check("The island follows a small canvas and floats over the full viewport at 400%", () =>
        {
            var editor = new MainWindow(true, true);
            try
            {
                editor.PrepareRenderPreview(SelfTest.MakeSample(320, 170), EditorTool.Arrow);
                var content = (FrameworkElement)editor.Content;
                Layout(content, new Size(1000, 720));
                VerifyIslandOverCanvas(editor);
                var zoom = (ComboBox)editor.FindName("ZoomCombo");
                Require(zoom.Text == "100%", "The small canvas is not at its fitted size");
                zoom.SelectedItem = zoom.Items.OfType<ComboBoxItem>().Single(i => Equals(i.Content, "400%"));
                Layout(content, new Size(600, 440));
                var scroll = (ScrollViewer)editor.FindName("CanvasScroll");
                scroll.ScrollToHorizontalOffset(scroll.ScrollableWidth);
                scroll.ScrollToVerticalOffset(scroll.ScrollableHeight);
                Layout(content, new Size(600, 440));
                VerifyIslandOverCanvas(editor);
                var workspace = (FrameworkElement)editor.FindName("Workspace");
                var island = (FrameworkElement)editor.FindName("AnnotationBar");
                var centre = island.TranslatePoint(new Point(island.ActualWidth / 2, island.ActualHeight / 2), workspace);
                Save(content, new Size(600, 440), Path.Combine(root, "canvas-under-island-400.png"));
                var beside = VisualTreeHelper.HitTest(workspace, new Point(12, centre.Y))?.VisualHit;
                var middle = VisualTreeHelper.HitTest(workspace, centre)?.VisualHit;
                Require(beside != null && scroll.IsAncestorOf(beside),
                    "The island intercepts the canvas outside its buttons: " + beside?.GetType().Name);
                Require(middle != null && (middle == island || island.IsAncestorOf(middle)), "Canvas input passes through the tool buttons");

                var grip = (Thumb)editor.FindName("ToolIslandGrip");
                Require(grip.Visibility == Visibility.Visible && grip.ActualWidth >= 18,
                    $"The tool island drag grip is not laid out: {grip.Visibility}, width {grip.ActualWidth}");
                editor.PlaceToolIsland(new Point(8, 150));
                Layout(content, new Size(600, 440));
                var origin = island.TranslatePoint(new Point(), workspace);
                var revealed = VisualTreeHelper.HitTest(workspace, centre)?.VisualHit;
                Require((origin - new Point(8, 150)).Length < 1 && revealed != null && scroll.IsAncestorOf(revealed),
                    "Moving the island did not reveal the canvas underneath");
                editor.PlaceToolIsland(new Point(900, 700));
                var options = (FrameworkElement)editor.FindName("OptionsBar");
                var optionsRight = options.TranslatePoint(new Point(options.ActualWidth, 0), workspace).X;
                var islandBottom = island.TranslatePoint(new Point(0, island.ActualHeight), workspace).Y;
                Require(optionsRight <= workspace.ActualWidth - 7 && islandBottom <= workspace.ActualHeight - 7,
                    "Dragging left part of the island or its options outside the viewport");
                editor.PlaceToolIsland(null);
                VerifyIslandOverCanvas(editor);
            }
            finally { editor.DisposeRenderPreview(); }
        });
        check("At 110% both scrollbars are thin, reach the image edges, and have a themed junction", () =>
        {
            var editor = new MainWindow(true, true);
            string previousTheme = ThemeService.CurrentId;
            try
            {
                editor.PrepareRenderPreview(SelfTest.MakeSample(960, 540), EditorTool.Select);
                var content = (FrameworkElement)editor.Content;
                var size = new Size(1000, 680);
                Layout(content, size);
                var zoom = (ComboBox)editor.FindName("ZoomCombo");
                var zoom110 = new ComboBoxItem { Content = "110%" };
                zoom.Items.Add(zoom110);
                zoom.SelectedItem = zoom110;
                Layout(content, size);
                var scroll = (ScrollViewer)editor.FindName("CanvasScroll");
                var vertical = (ScrollBar)scroll.Template.FindName("PART_VerticalScrollBar", scroll);
                var horizontal = (ScrollBar)scroll.Template.FindName("PART_HorizontalScrollBar", scroll);
                var viewport = (FrameworkElement)scroll.Template.FindName("PART_ScrollContentPresenter", scroll);
                Require(zoom.Text == "110%" && vertical.Visibility == Visibility.Visible && horizontal.Visibility == Visibility.Visible,
                    "The example does not overflow both sides of the viewport at 110%");
                Require(Math.Abs(vertical.ActualWidth - 8) < .5 && Math.Abs(horizontal.ActualHeight - 8) < .5,
                    $"Scrollbar thickness: vertical {vertical.ActualWidth}, horizontal {horizontal.ActualHeight}. Expected 8 each.");

                ScrollBar.ScrollToHorizontalOffsetCommand.Execute(scroll.ScrollableWidth, horizontal);
                ScrollBar.ScrollToVerticalOffsetCommand.Execute(scroll.ScrollableHeight, vertical);
                Layout(content, size);
                var frame = (FrameworkElement)editor.FindName("CanvasFrame");
                var frameEnd = frame.TranslatePoint(new Point(frame.ActualWidth, frame.ActualHeight), viewport);
                Require((frameEnd - new Point(viewport.ActualWidth, viewport.ActualHeight)).Length < 1.5,
                    $"The scrollbars cannot reach the image edge. Image end {frameEnd}, viewport {viewport.RenderSize}, " +
                    $"offsets {scroll.HorizontalOffset}/{scroll.ScrollableWidth}, {scroll.VerticalOffset}/{scroll.ScrollableHeight}.");

                var right = vertical.TranslatePoint(new Point(vertical.ActualWidth / 2, 0), content).X;
                var bottom = horizontal.TranslatePoint(new Point(0, horizontal.ActualHeight / 2), content).Y;
                foreach (var theme in ThemeService.Choices)
                {
                    ThemeService.Apply(theme.Id);
                    Layout(content, size);
                    var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
                    bitmap.Render(content);
                    var pixel = new byte[4];
                    bitmap.CopyPixels(new Int32Rect((int)right, (int)bottom, 1, 1), pixel, 4, 0);
                    var workspace = ThemeService.Color("WorkspaceBrush");
                    Require(Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]) == workspace,
                        $"The scrollbar junction differs from the workspace in {theme.Id}");
                }
                zoom.SelectedItem = zoom.Items.OfType<ComboBoxItem>().Single(item => Equals(item.Content, "100%"));
                Layout(content, size);
                Require(vertical.Visibility == Visibility.Collapsed && horizontal.Visibility == Visibility.Collapsed,
                    "The scrollbars reserve space when the image fits");
            }
            finally { editor.DisposeRenderPreview(); ThemeService.Apply(previousTheme); }
        });
        check("Top options and layers overlay never resize or move the screenshot; focus mode restores the view", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings(); var editor = new MainWindow(true, true);
            try
            {
                editor.PrepareRenderPreview(Sample(), EditorTool.Text); var content = (FrameworkElement)editor.Content; var size = new Size(1180, 760); Layout(content, size);
                var surface = (DrawingSurface)editor.FindName("Surface"); var workspace = (FrameworkElement)editor.FindName("Workspace"); Require(editor.FindName("PropertiesPane") == null && ((FrameworkElement)editor.FindName("OptionsBar")).Visibility == Visibility.Visible, "Tool options are unavailable");
                var delay = (ComboBox)editor.FindName("DelayCombo"); delay.SelectedIndex = 1; Require(((TextBlock)editor.FindName("CaptureCaption")).Text.Contains("3"), "Capture delay is inaccessible"); delay.SelectedIndex = 0;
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
                Require(workspace.ActualHeight >= size.Height - 1 && ((FrameworkElement)editor.FindName("ToolIslandRow")).Visibility == Visibility.Collapsed, "Focus mode left the island visible");
                Click(editor, "FocusExit"); Layout(content, size); Require(ReferenceEquals(image, surface.Image) && ((FrameworkElement)editor.FindName("ToolIslandRow")).Visibility == Visibility.Visible, "Leaving focus lost the document");
            }
            finally { editor.DisposeRenderPreview(); App.Settings = previous; }
        });
        check("Text controls follow tool context and its option popups fit all themes", () =>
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
                        var bar = (FrameworkElement)editor.FindName("OptionsBar"); var font = (ComboBox)editor.FindName("FontInput"); var fontSize = (TextBox)editor.FindName("FontSizeInput");
                        Require(font.IsEnabled && font.Text.Length > 0 && fontSize.Text.Length > 0, "Text font controls missing");
                        foreach (var control in Descendants(bar).OfType<Control>().Where(c => c.Visibility == Visibility.Visible && c.ActualHeight > 0 && c.TemplatedParent == null))
                        { var b = control.TransformToAncestor(bar).TransformBounds(new Rect(control.RenderSize)); Require(b.Left >= 0 && b.Right <= bar.ActualWidth && b.Top >= 0 && b.Bottom <= bar.ActualHeight, "Options control clipped: " + control.Name + " " + b); }
                        var tools = (StackPanel)editor.FindName("ToolsPanel"); tools.Children.OfType<ToggleButton>().Single(b => Equals(b.Tag, EditorTool.Arrow)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Layout(content, size);
                        Require(!font.IsEnabled && font.Text == "" && fontSize.Text == "" , "Font fields show unrelated values");
                        foreach (string name in new[] { "ColorPopup", "ShapePopup", "StylesPopup", "TransformPopup", "LayersPopup", "CanvasPopup", "TextOptionsPopup" })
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
    private static void VerifyIslandOverCanvas(MainWindow editor)
    {
        var workspace = (FrameworkElement)editor.FindName("Workspace");
        var canvas = (FrameworkElement)editor.FindName("CanvasFrame");
        var island = (FrameworkElement)editor.FindName("AnnotationBar");
        var scroll = (ScrollViewer)editor.FindName("CanvasScroll");
        var viewport = (FrameworkElement)scroll.Template.FindName("PART_ScrollContentPresenter", scroll);
        var view = viewport.TransformToAncestor(workspace).TransformBounds(new Rect(viewport.RenderSize));
        var scrollBounds = scroll.TransformToAncestor(workspace).TransformBounds(new Rect(scroll.RenderSize));
        var bounds = canvas.TransformToAncestor(workspace).TransformBounds(new Rect(canvas.RenderSize));
        bounds.Intersect(view);
        var bar = island.TransformToAncestor(workspace).TransformBounds(new Rect(island.RenderSize));
        Require(Math.Abs(scrollBounds.Top) < .5 && Math.Abs(scrollBounds.Height - workspace.ActualHeight) < .5,
            "The island takes vertical space away from the canvas");
        double islandTop = Math.Max(view.Top + 8, bounds.Top - bar.Height - 6);
        Require(!bounds.IsEmpty && Math.Abs(bar.Top - islandTop) < 1.5 &&
            Math.Abs((bar.Left + bar.Right - bounds.Left - bounds.Right) / 2) < 1.5,
            $"Island was detached from the visible canvas: {bar}, {bounds}");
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
