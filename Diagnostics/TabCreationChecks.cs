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

public static class TabCreationChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Empty tabs persist beside screenshots without creating placeholder images or losing the active tab", () =>
        {
            string directory = Path.Combine(root, "empty-tabs-" + Guid.NewGuid().ToString("N")[..8]);
            var store = new Storage(directory); var workspace = new ScreenshotWorkspace(); var surface = new DrawingSurface();
            surface.SetDocument(SelfTest.MakeSample(320, 200)); surface.Add(new Annotation { Tool = EditorTool.Text, Text = "Сохранить эту разметку", X = 20, Y = 30 });
            var screenshot = workspace.Add(surface.ExportSession(), "Первый снимок"); var empty = workspace.AddEmpty();
            surface.RestoreSession(empty.State);
            Require(surface.Image == null && surface.Objects.Count == 0 && !surface.CanUndo && surface.ExportSession().Document == null && !empty.IsDirty, "Empty tab still contains the previous screenshot");
            store.Workspace.Save(workspace.Tabs, empty.Id); store.Workspace.Save(workspace.Tabs, empty.Id);
            var loaded = new Storage(directory).Workspace.Load(); workspace.Restore(loaded.Tabs, loaded.ActiveId);
            Require(loaded.Warnings.Count == 0 && workspace.Tabs.Count == 2 && workspace.Active?.Id == empty.Id && workspace.Active.IsEmpty, "Restart lost the empty tab or selected the screenshot instead");
            Require(Directory.GetFiles(Path.Combine(directory, "workspace"), "tab-*.png").Length == 1, "Empty tab allocated a fake image");
            surface.RestoreSession(workspace.Tabs.Single(t => t.Id == screenshot.Id).State);
            Require(surface.Image!.PixelWidth == 320 && surface.Objects.Single().Text == "Сохранить эту разметку", "Empty tab overwrote the screenshot");
            workspace.Close(empty.Id); store.Workspace.Save(workspace.Tabs, workspace.Active?.Id);
            Require(new Storage(directory).Workspace.Load().Tabs.All(t => !t.IsEmpty), "Closed empty tab returned after restart");
        });
        check("Plus opens a real sketch canvas; pasted images and undo remain independent of other tabs", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings(); var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Select);
                var surface = (DrawingSurface)window.FindName("Surface");
                surface.Add(new Annotation { Tool = EditorTool.Text, X = 40, Y = 60, Text = "Исходный снимок" });
                var tabs = (StackPanel)window.FindName("TabsPanel");
                Click(window, "AddTabButton");
                Require(surface.Image?.PixelWidth == 1280 && surface.CanvasColor == "#FFFFFFFF" && tabs.Children.Count == 3 && ((TextBlock)window.FindName("TabsCount")).Text.EndsWith("2"), "Plus did not create a white sketch canvas");
                surface.PasteImage(SelfTest.MakeSample(240, 160));
                Require(surface.Image!.PixelWidth == 1280 && surface.Objects.Count == 1 && surface.Objects[0].Tool == EditorTool.Image && surface.CanUndo && tabs.Children.Count == 3 && ((TextBlock)window.FindName("TabsCount")).Text.EndsWith("2"), "Pasting did not create an editable image on the sketch");
                var first = (Button)((StackPanel)((Border)tabs.Children[0]).Child).Children[0];
                first.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(surface.Image!.PixelWidth == 640 && surface.Objects.Single().Text == "Исходный снимок" && surface.CanUndo, "First tab lost edits or undo history");
                surface.Undo(); Require(surface.Objects.Count == 0, "First tab cannot undo independently");
                Click(window, "AddTabButton"); window.InsertClipboardDocument(SelfTest.MakeSample(180, 100), true);
                Require(tabs.Children.Count == 5 && surface.Image!.PixelWidth == 180, "Explicit paste into a new tab reused an existing empty tab");
            }
            finally { window.DisposeRenderPreview(); App.Settings = previous; }
        });
        check("New-tab button and empty-page actions fit the compact layout in all three themes", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings();
            try
            {
                foreach (string theme in ThemeService.Choices.Select(choice => choice.Id))
                {
                    ThemeService.Apply(theme); var window = new MainWindow(true, true);
                    try
                    {
                        Click(window, "AddTabButton"); var content = (FrameworkElement)window.Content;
                        content.Measure(new Size(1000, 560)); content.Arrange(new Rect(0, 0, 1000, 560)); content.UpdateLayout();
                        var strip = (FrameworkElement)window.FindName("TabsStrip"); var plus = (Button)window.FindName("AddTabButton");
                        var bounds = plus.TransformToAncestor(strip).TransformBounds(new Rect(plus.RenderSize));
                        Require(strip.Visibility == Visibility.Visible && bounds.Top >= 0 && bounds.Bottom <= strip.ActualHeight && plus.ActualWidth >= 26, "Plus button is clipped");
                        var empty = (FrameworkElement)window.FindName("CanvasFrame"); var workspace = (FrameworkElement)window.FindName("Workspace");
                        bounds = empty.TransformToAncestor(workspace).TransformBounds(new Rect(empty.RenderSize));
                        Require(bounds.Left >= 0 && bounds.Top >= 0 && bounds.Right <= workspace.ActualWidth && bounds.Bottom <= workspace.ActualHeight, "Sketch canvas is clipped at minimum window size");
                        var bitmap = new RenderTargetBitmap(1000, 560, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content); bitmap.Freeze();
                        Storage.SaveImage(bitmap, Path.Combine(root, "empty-tab-" + theme + ".png"));
                    }
                    finally { window.DisposeRenderPreview(); }
                }
            }
            finally { App.Settings = previous; ThemeService.Apply("blue"); }
        });
    }
    private static void Click(MainWindow window, string name) => ((ButtonBase)window.FindName(name)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
}
