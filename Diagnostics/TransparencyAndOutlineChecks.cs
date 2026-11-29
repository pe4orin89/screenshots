using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class TransparencyAndOutlineChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void Layout(FrameworkElement content, Size size) { content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout(); }
    private static int BluePixels(BitmapSource image) { var pixels = PrototypeService.Pixels(image); int count = 0; for (int i = 0; i < pixels.Length; i += 4) if (pixels[i + 3] > 100 && pixels[i] > pixels[i + 1] + 60 && pixels[i] > pixels[i + 2] + 60) count++; return count; }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Transparent canvases show a themed checkerboard in the editor while PNG, clipboard and project pixels retain true alpha", () =>
        {
            var window = new MainWindow(true, true);
            try
            {
                var source = ImageOperations.Render(240, 160, _ => { }); window.PrepareRenderPreview(source, EditorTool.Select); var surface = (DrawingSurface)window.FindName("Surface"); var content = (FrameworkElement)window.Content;
                foreach (var theme in ThemeService.Choices)
                {
                    ThemeService.Apply(theme.Id); Layout(content, new Size(1100, 800)); var frame = (Border)window.FindName("CanvasFrame");
                    Require(frame.Background is DrawingBrush, "Canvas still uses a solid white backdrop");
                    var visual = new RenderTargetBitmap(1100, 800, 96, 96, PixelFormats.Pbgra32); visual.Render(content); Storage.SaveImage(visual, Path.Combine(root, "transparent-editor-" + theme.Id + ".png"));
                    var colors = new HashSet<string>(); var bytes = PrototypeService.Pixels(visual);
                    for (int y = 40; y < 100; y += 4) for (int x = 40; x < 100; x += 4) { var point = surface.TranslatePoint(new Point(x, y), content); int i = ((int)point.Y * visual.PixelWidth + (int)point.X) * 4; colors.Add($"{bytes[i]}:{bytes[i + 1]}:{bytes[i + 2]}:{bytes[i + 3]}"); }
                    Require(colors.Count >= 2, "Transparent pixels are visually indistinguishable from a solid fill: " + theme.Id);
                    Require(PrototypeService.Pixels(surface.RenderBitmap()).Where((_, i) => i % 4 == 3).All(a => a == 0), "Editor checkerboard leaked into rendered pixels");
                }
                string png = Path.Combine(root, "true-transparency.png"); Storage.SaveImage(surface.RenderBitmap(), png); var loaded = Storage.LoadImage(png);
                Require(PrototypeService.Pixels(loaded).Where((_, i) => i % 4 == 3).All(a => a == 0) && PrototypeService.Pixels(surface.CopySelection().Image).Where((_, i) => i % 4 == 3).All(a => a == 0), "PNG or clipboard contains checker pixels");
                string project = Path.Combine(root, "transparent.shot"); ProjectFile.Save(project, surface.Snapshot()); Require(PrototypeService.Pixels(ProjectFile.Load(project).Image).Where((_, i) => i % 4 == 3).All(a => a == 0), "Project has a baked checkerboard");
                surface.SetDocument(ImageOperations.Render(240, 160, dc => dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 240, 160)))); var white = PrototypeService.Pixels(surface.RenderBitmap()); Require(white.All(b => b == 255), "Checkerboard changed opaque source pixels");
            }
            finally { window.DisposeRenderPreview(); ThemeService.Apply("blue"); }
        });
        check("Text outline colour and width change real glyph pixels, survive clone/project/clipboard and invalidate softened text caches", () =>
        {
            var source = ImageOperations.Render(480, 180, _ => { }); var surface = new DrawingSurface(); surface.SetDocument(source);
            surface.Add(new Annotation { Tool = EditorTool.Text, X = 55, Y = 40, Text = "Outline", FontFamily = "Arial", FontSize = 52, Color = "#FFFFFFFF", TextOutline = true, TextOutlineColor = "#FF2255EE", TextOutlineWidth = 2 });
            var thin = surface.RenderBitmap(); int thinCount = BluePixels(thin); surface.UpdateSelected(a => a.TextOutlineWidth = 8); var thick = surface.RenderBitmap(); Require(thinCount > 20 && BluePixels(thick) > thinCount * 1.4, "Outline width or colour did not affect the glyphs");
            var selection = surface.CopySelection(); var copied = selection.Objects?.Single() ?? throw new InvalidOperationException("Clipboard flattened text"); Require(copied.TextOutlineWidth == 8 && copied.TextOutlineColor == "#FF2255EE", "Clipboard flattened or lost custom outline");
            var clip = PrototypeService.Pixels(selection.Image); Require(clip.Take(selection.Image.PixelWidth * 4).Where((_, i) => i % 4 == 3).All(a => a == 0), "Clipboard clipped a thick outline at its edge");
            surface.UpdateSelected(a => a.TextBlurRadius = 1.5); var softBlue = surface.RenderBitmap(); surface.UpdateSelected(a => a.TextOutlineColor = "#FF22DD55"); var softGreen = surface.RenderBitmap(); Require(BluePixels(softBlue) > 20 && BluePixels(softGreen) == 0, "Soft-text cache retained the old outline colour");
            var path = Path.Combine(root, "outline-text.shot"); ProjectFile.Save(path, surface.Snapshot()); var saved = ProjectFile.Load(path); var restored = new DrawingSurface(); restored.SetDocument(saved.Image, saved.Objects); Require(saved.Objects.Single().TextOutlineColor == "#FF22DD55" && saved.Objects.Single().TextOutlineWidth == 8 && PrototypeService.Pixels(restored.RenderBitmap()).SequenceEqual(PrototypeService.Pixels(softGreen)), "Project lost outline parameters or appearance");
            surface.Undo(); Require(PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(PrototypeService.Pixels(softBlue)), "Undo did not restore the old outline");
            Storage.SaveImage(thick, Path.Combine(root, "text-outline.png"));
        });
        check("Replacement outline checkbox, numeric width and slider preview the same editable result that Apply creates", () =>
        {
            var source = ImageOperations.Render(400, 180, dc => dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 400, 180))); var dialog = new PrototypeDialog(new(source, new Int32Rect(35, 35, 300, 85), new Point()), true);
            try
            {
                var content = (FrameworkElement)dialog.Content; Layout(content, new Size(790, 740)); var nodes = Descendants(content).ToArray(); var input = nodes.OfType<TextBox>().Single(x => x.Name == "PrototypeTextInput"); var checkbox = nodes.OfType<CheckBox>().Single(x => x.Name == "PrototypeTextOutline"); var width = nodes.OfType<TextBox>().Single(x => x.Name == "PrototypeOutlineWidthInput"); var slider = nodes.OfType<Slider>().Single(x => x.Name == "PrototypeOutlineWidthSlider"); var preview = nodes.OfType<Image>().Single();
                input.Text = "Outline"; var sharp = PrototypeService.Pixels((BitmapSource)preview.Source); checkbox.IsChecked = true; width.Text = "3,5"; Require(slider.Value == 3.5 && dialog.BuildChange().Text is { TextOutline: true, TextOutlineWidth: 3.5, TextOutlineColor: "#FF000000" }, "Outline settings do not reach the applied text");
                slider.Value = 6; Require(width.Text == "6" && dialog.BuildChange().Text!.TextOutlineWidth == 6 && !PrototypeService.Pixels((BitmapSource)preview.Source).SequenceEqual(sharp), "Outline slider did not update input and preview");
                checkbox.IsChecked = false; Require(!dialog.BuildChange().Text!.TextOutline && PrototypeService.Pixels((BitmapSource)preview.Source).SequenceEqual(sharp), "Turning outline off left a visible stroke");
                checkbox.IsChecked = true; foreach (double font in new[] { 13.0, 18.0 }) { dialog.FontSize = font; Layout(content, new Size(620, 410)); var apply = nodes.OfType<Button>().Single(x => x.Name == "PrototypeApplyButton"); Require(apply.TransformToAncestor(content).TransformBounds(new Rect(apply.RenderSize)).Bottom <= 410, "Outline options clipped Apply"); }
                dialog.FontSize = 13; var image = new RenderTargetBitmap(790, 740, 96, 96, PixelFormats.Pbgra32); Layout(content, new Size(790, 740)); image.Render(content); Storage.SaveImage(image, Path.Combine(root, "replacement-outline-dialog.png"));
            }
            finally { dialog.Close(); }
        });
        check("Saved text styles preserve custom outline colour and width while legacy outline styles retain their default appearance", () =>
        {
            var styles = App.Settings.TextStyles; var style = new SavedTextStyle { Name = "Outline check", Outline = true, OutlineColor = "#FF8833CC", OutlineWidth = 3.5 };
            var roundTrip = JsonSerializer.Deserialize<SavedTextStyle>(JsonSerializer.Serialize(style))!; Require(roundTrip.OutlineColor == style.OutlineColor && roundTrip.OutlineWidth == style.OutlineWidth, "Saved style lost custom outline");
            App.Settings.TextStyles = new List<SavedTextStyle> { roundTrip }; var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(600, 300), EditorTool.Text); var surface = (DrawingSurface)window.FindName("Surface"); surface.Add(new Annotation { Tool = EditorTool.Text, X = 40, Y = 40, Text = "Style" });
                ((ComboBox)window.FindName("StylesInput")).SelectedItem = roundTrip; ((Button)window.FindName("ApplyTextStyleButton")).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); Require(surface.Selected is { TextOutline: true, TextOutlineColor: "#FF8833CC", TextOutlineWidth: 3.5 }, "Applying a style ignored custom outline settings");
                var legacy = JsonSerializer.Deserialize<Annotation>("{\"TextOutline\":true,\"FontSize\":32}")!; Require(legacy.TextOutlineColor == "#FF000000" && DrawingSurface.OutlineWidth(legacy) == 2, "Legacy outline defaults changed");
            }
            finally { window.DisposeRenderPreview(); App.Settings.TextStyles = styles; }
        });
    }
}
