using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class HelpAndEffectStrengthChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var next in Descendants(child)) yield return next; } }
    private static void Layout(FrameworkElement content, Size size) { content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout(); }
    private static void Save(FrameworkElement content, Size size, string path) { Layout(content, size); var image = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32); image.Render(content); Storage.SaveImage(image, path); }
    private static double Energy(BitmapSource image)
    {
        var bytes = PrototypeService.Pixels(image); double energy = 0;
        for (int y = 0; y < image.PixelHeight; y++) for (int x = 1; x < image.PixelWidth; x++) { int i = (y * image.PixelWidth + x) * 4; energy += Math.Pow(bytes[i] - bytes[i - 4], 2); }
        return energy;
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Replacement size field and Fit button share their top, bottom and baseline spacing at normal and large font sizes", () =>
        {
            var image = SelfTest.MakeSample(400, 180); var dialog = new PrototypeDialog(new(image, new Int32Rect(40, 40, 220, 60), new Point()), true);
            try
            {
                foreach (double font in new[] { 13.0, 18.0 })
                {
                    dialog.FontSize = font; var content = (FrameworkElement)dialog.Content; Layout(content, new Size(790, 740)); var nodes = Descendants(content).ToArray();
                    var field = nodes.OfType<TextBox>().Single(n => n.Name == "PrototypeSizeInput"); var fit = nodes.OfType<Button>().Single(n => n.Name == "PrototypeFitButton");
                    var a = field.TransformToAncestor(content).TransformBounds(new Rect(field.RenderSize)); var b = fit.TransformToAncestor(content).TransformBounds(new Rect(fit.RenderSize));
                    Require(Math.Abs(a.Top - b.Top) < 1 && Math.Abs(a.Bottom - b.Bottom) < 1 && b.Left - a.Right >= 7 && a.Height >= 28, "Replacement size controls do not align");
                }
            }
            finally { dialog.Close(); }
        });
        check("New-tab button border stays entirely inside the tab viewport with empty and populated tabs at multiple render scales", () =>
        {
            var window = new MainWindow(true, true);
            try
            {
                var content = (FrameworkElement)window.Content; var plus = (Button)window.FindName("AddTabButton"); var scroll = (ScrollViewer)window.FindName("TabsScroll");
                foreach (int count in new[] { 0, 1, 4 })
                {
                    while (window.HostedTabs.Count < count) plus.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                    foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
                    {
                        content.LayoutTransform = new ScaleTransform(scale, scale); Layout(content, new Size(1280 * scale, 820 * scale)); plus.ApplyTemplate();
                        var chrome = (FrameworkElement)plus.Template.FindName("Chrome", plus); var bounds = chrome.TransformToAncestor(scroll).TransformBounds(new Rect(chrome.RenderSize));
                        Require(bounds.Top >= .4 && bounds.Bottom <= scroll.ActualHeight - .4, "New-tab border is clipped at scale " + scale);
                    }
                }
                content.LayoutTransform = Transform.Identity;
            }
            finally { window.DisposeRenderPreview(); }
        });
        check("Editor help explains all tool shortcuts, right-click palette replacement and input scope and can search across sections", () =>
        {
            var sections = HelpContent.Create(); var tools = sections.Single(s => s.Title == L.T("Инструменты"));
            Require(MainWindow.EditorTools.All(t => tools.Entries.Any(e => e.Title == t.Label && e.Shortcut == t.Key)), "Help omits toolbar tools or uses different shortcuts");
            Require(sections.SelectMany(s => s.Entries).Any(e => e.Detail.Contains("ПРАВОЙ") && e.Detail.Contains("ПКМ")), "Help does not explain right-clicking a swatch");
            var dialog = new HelpWindow(); var window = new MainWindow(true, true);
            try
            {
                Require(window.FindName("EditorHelpMenuItem") is MenuItem && !Descendants((DependencyObject)window.FindName("OptionsBar")).OfType<ActionIcon>().Any(icon => icon.Kind == "info"), "Help menu is missing or the old toolbar info button remains");
                var content = (FrameworkElement)dialog.Content; Layout(content, new Size(880, 720)); var nodes = Descendants(content).ToArray(); var search = nodes.OfType<TextBox>().Single(x => x.Name == "HelpSearchInput");
                search.Text = "ПКМ"; Layout(content, new Size(880, 720)); Require(Descendants(content).OfType<TextBlock>().Any(t => t.Text.Contains("ПРАВОЙ")), "Search did not find a palette action in another section"); Save(content, new Size(880, 720), Path.Combine(root, "help-palette.png"));
                search.Text = ""; foreach (double font in new[] { 13.0, 18.0 }) { dialog.FontSize = font; Layout(content, new Size(660, 420)); var close = Descendants(content).OfType<Button>().Single(x => x.Name == "HelpCloseButton"); var bounds = close.TransformToAncestor(content).TransformBounds(new Rect(close.RenderSize)); Require(bounds.Bottom <= 420 && bounds.Right <= 660, "Help close action is clipped"); }
            }
            finally { dialog.Close(); window.DisposeRenderPreview(); }
        });
        check("Larger pixel blocks and blur radii reduce detail, preserve source pixels and persist in editable projects", () =>
        {
            var source = ImageOperations.Render(480, 200, dc => { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 480, 200)); for (int x = 0; x < 480; x += 8) dc.DrawRectangle(Brushes.Black, null, new Rect(x, 0, 4, 200)); });
            foreach (var tool in new[] { EditorTool.Pixelate, EditorTool.Blur })
            {
                var surface = new DrawingSurface(); surface.SetDocument(source); surface.Add(new Annotation { Tool = tool, X = 30, Y = 25, EndX = 450, EndY = 175, PixelSize = 2, BlurRadius = 1 });
                var weak = surface.RenderBitmap(); surface.UpdateSelected(a => { a.PixelSize = 100; a.BlurRadius = 80; }); var strong = surface.RenderBitmap();
                Require(Energy(strong) < Energy(weak) * .8 && ReferenceEquals(surface.Image, source), "Stronger effect did not reduce detail or changed the source: " + tool);
                var strongBytes = PrototypeService.Pixels(strong); surface.Undo(); Require(PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(PrototypeService.Pixels(weak)), "Effect strength undo failed"); surface.Redo(); Require(PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(strongBytes), "Effect strength redo failed");
                string path = Path.Combine(root, "strength-" + tool + ".shot"); ProjectFile.Save(path, surface.Snapshot()); var saved = ProjectFile.Load(path); var restored = new DrawingSurface(); restored.SetDocument(saved.Image, saved.Objects); Require(saved.Objects.Single().PixelSize == 100 && saved.Objects.Single().BlurRadius == 80 && PrototypeService.Pixels(restored.RenderBitmap()).SequenceEqual(strongBytes), "Project lost effect strength");
                Storage.SaveImage(strong, Path.Combine(root, "strength-" + tool + ".png"));
            }
        });
        check("Effect strength works before drawing and on selected effects, previews live and records one undo per slider drag", () =>
        {
            var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Pixelate); var surface = (DrawingSurface)window.FindName("Surface"); var slider = (Slider)window.FindName("RedactionStrengthSlider"); var button = (Button)window.FindName("ToolOptionsButton");
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                var popup = (Popup)window.FindName("ShapePopup");
                Require(Equals(popup.ReadLocalValue(Popup.IsOpenProperty), true) && slider.Maximum == 200, "A sole effect option did not open directly");
                slider.Value = 80;
                var cancel = (Button)window.FindName("CancelShapeOptionsButton");
                cancel.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(Equals(popup.ReadLocalValue(Popup.IsOpenProperty), false) && surface.CurrentStyle.PixelSize == 14 && !surface.CanUndo, "Cancel kept the preview value");
                slider.Value = 60; Require(surface.CurrentStyle.PixelSize == 60 && !surface.CanUndo, "Default strength did not update or created an empty undo");
                surface.Add(new Annotation { Tool = EditorTool.Pixelate, X = 50, Y = 50, EndX = 300, EndY = 180 }); int before = surface.ExportSession().Undo.Count; var image = surface.RenderBitmap();
                slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent }); slider.Value = 70; slider.Value = 90;
                Require(!PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(PrototypeService.Pixels(image)), "Strength slider did not update the image");
                slider.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseUpEvent }); Require(surface.ExportSession().Undo.Count == before + 1, "One slider drag created multiple undo steps"); surface.Undo(); Require(surface.Selected?.PixelSize == 14, "Slider undo did not restore the old strength");
                surface.Add(new Annotation { Tool = EditorTool.Blur, X = 50, Y = 210, EndX = 300, EndY = 300, BlurRadius = 40 }); Require(slider.Minimum == 1 && slider.Maximum == 100 && slider.Value == 40, "Selected blur uses the wrong strength range");
            }
            finally { window.DisposeRenderPreview(); }
        });
    }
}
