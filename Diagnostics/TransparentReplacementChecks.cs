using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class TransparentReplacementChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static byte[] Bytes(BitmapSource image) => PrototypeService.Pixels(image);
    private static byte[] Premultiplied(BitmapSource image) { var converted = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0); var pixels = new byte[image.PixelWidth * image.PixelHeight * 4]; converted.CopyPixels(pixels, image.PixelWidth * 4, 0); return pixels; }
    private static Color Pixel(BitmapSource image, int x, int y) { var bytes = Bytes(image); int i = (y * image.PixelWidth + x) * 4; return Color.FromArgb(bytes[i + 3], bytes[i + 2], bytes[i + 1], bytes[i]); }
    private static int RedPixels(BitmapSource image, Int32Rect area)
    { var bytes = Bytes(new CroppedBitmap(image, area)); int count = 0; for (int i = 0; i < bytes.Length; i += 4) if (bytes[i + 3] > 60 && bytes[i + 2] > bytes[i + 1] + 60 && bytes[i + 2] > bytes[i] + 60) count++; return count; }
    private static BitmapSource Source() => ImageOperations.Render(500, 180, dc => { dc.DrawText(new FormattedText("ORIGINAL LONG LABEL", L.Culture, FlowDirection.LeftToRight, new Typeface("Arial"), 32, Brushes.Red, 1), new Point(55, 48)); dc.DrawRectangle(Brushes.Blue, null, new Rect(5, 5, 10, 10)); });
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var next in Descendants(child)) yield return next; } }
    private static void Await(Func<Task> factory, Action? during = null)
    {
        var dispatcher = Dispatcher.CurrentDispatcher; var previous = SynchronizationContext.Current; Task task;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        try { task = factory(); } finally { SynchronizationContext.SetSynchronizationContext(previous); }
        during?.Invoke(); var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) }; timer.Tick += (_, _) => frame.Continue = false;
        _ = task.ContinueWith(_ => dispatcher.InvokeAsync(() => frame.Continue = false), TaskScheduler.Default); timer.Start(); if (!task.IsCompleted) Dispatcher.PushFrame(frame); timer.Stop(); Require(task.IsCompleted, "Replacement analysis timed out"); task.GetAwaiter().GetResult();
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Erase and text replacement leave no seam against a matching opaque background at fractional zoom", () =>
        {
            var background = Color.FromRgb(217, 229, 241);
            var area = new Rect(37, 33, 151, 87);
            var source = ImageOperations.Render(240, 160, dc =>
            {
                dc.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, 240, 160));
                dc.DrawRectangle(Brushes.Red, null, new Rect(70, 65, 75, 12));
            });
            foreach (bool replace in new[] { false, true })
            {
                var surface = new DrawingSurface();
                surface.SetDocument(source);
                var input = surface.PrototypeInput(area);
                var estimated = PrototypeService.EstimateBackground(input.Image, input.Area).Color;
                Require(estimated == background, "The fixture does not have a matching background");
                var text = replace ? PrototypeService.TextAnnotation("NEW", "OLD", new Rect(33, 28, 62, 18),
                    "Arial", 18, false, false, Colors.Navy) : null;
                surface.ApplyPrototypeChange(PrototypeService.Change(input, estimated, text));
                surface.SuppressSamplingOverlays(true);
                var host = new Border { Child = surface };
                foreach (double zoom in new[] { .73, 1.1, 1.25 })
                {
                    surface.Zoom = zoom;
                    surface.LayoutTransform = new ScaleTransform(zoom, zoom);
                    var size = new Size(Math.Ceiling(source.PixelWidth * zoom), Math.Ceiling(source.PixelHeight * zoom));
                    host.Measure(size);
                    host.Arrange(new Rect(size));
                    host.UpdateLayout();
                    var image = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
                    image.Render(host);
                    byte[] pixels = Premultiplied(image);
                    int left = (int)Math.Round(area.Left * zoom), top = (int)Math.Round(area.Top * zoom);
                    int right = (int)Math.Round(area.Right * zoom), bottom = (int)Math.Round(area.Bottom * zoom);
                    for (int y = top - 4; y <= bottom + 4; y++)
                    for (int x = left - 4; x <= right + 4; x++)
                    {
                        if (x > left + 4 && x < right - 4 && y > top + 4 && y < bottom - 4) continue;
                        int index = (y * image.PixelWidth + x) * 4;
                        Require(pixels[index + 3] == 255 && Math.Abs(pixels[index + 2] - background.R) <= 1 &&
                            Math.Abs(pixels[index + 1] - background.G) <= 1 && Math.Abs(pixels[index] - background.B) <= 1,
                            $"Visible seam at {x},{y}, zoom {zoom}, replacement {replace}, alpha {pixels[index + 3]}");
                    }
                }
            }
        });
        check("A shorter replacement removes original raster letters on transparent background in preview and export and undoes in one step", () =>
        {
            var source = Source(); var surface = new DrawingSurface(); surface.SetDocument(source); var area = new Rect(40, 35, 400, 85); var input = surface.PrototypeInput(area);
            var text = PrototypeService.TextAnnotation("X", "ORIGINAL LONG LABEL", new Rect(15, 13, 300, 32), "Arial", 32, false, false, Colors.LimeGreen);
            Require(RedPixels(source, new Int32Rect(40, 35, 400, 85)) > 200, "Regression source has no old text");
            var preview = PrototypeService.Preview(input, Colors.Transparent, text); Require(RedPixels(preview, input.Area) == 0, "Old letters bleed through a transparent preview patch");
            surface.ApplyPrototypeChange(PrototypeService.Change(input, Colors.Transparent, text)); var result = surface.RenderBitmap(); Require(RedPixels(result, new Int32Rect(40, 35, 400, 85)) == 0 && Pixel(result, 390, 90).A == 0 && Pixel(result, 8, 8) == Colors.Blue && ReferenceEquals(surface.Image, source), "Replacement left ghost letters, an opaque fill or changed source pixels");
            var contextual = new CroppedBitmap(result, new Int32Rect((int)input.DocumentOrigin.X, (int)input.DocumentOrigin.Y, input.Image.PixelWidth, input.Image.PixelHeight)); Require(Bytes(contextual).SequenceEqual(Bytes(preview)), "Preview and committed result disagree");
            Require(surface.Objects.Count == 2 && surface.Objects.Single(a => a.Tool == EditorTool.Image).ReplacesUnderlay && surface.ExportSession().Undo.Count == 1, "Replacement lost editable layers or atomic undo");
            var path = Path.Combine(root, "transparent-replacement.png"); Storage.SaveImage(result, path); var loaded = Storage.LoadImage(path);
            // PNG stores straight alpha; compare premultiplied channels to allow its one-level rounding.
            int delta = Premultiplied(loaded).Zip(Premultiplied(result), (a, b) => Math.Abs(a - b)).Max();
            Require(delta <= 1 && Pixel(loaded, 390, 90).A == 0 && RedPixels(loaded, new Int32Rect(40, 35, 400, 85)) == 0, "PNG changed replacement alpha or visible pixels: " + delta);
            surface.Undo(); Require(surface.Objects.Count == 0 && Bytes(surface.RenderBitmap()).SequenceEqual(Bytes(source)), "Undo failed to restore original letters"); surface.Redo(); Require(Bytes(surface.RenderBitmap()).SequenceEqual(Bytes(result)), "Redo lost transparent replacement");
        });
        check("Transparent and semitransparent erase patches replace lower RGBA instead of blending old content underneath", () =>
        {
            var source = ImageOperations.Render(200, 120, dc => dc.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 200, 120)));
            foreach (byte alpha in new byte[] { 0, 80, 128, 255 })
            {
                var surface = new DrawingSurface(); surface.SetDocument(source); var input = surface.PrototypeInput(new Rect(30, 20, 120, 70)); surface.ApplyPrototypeChange(PrototypeService.Change(input, Color.FromArgb(alpha, 200, 220, 240), null));
                var pixel = Pixel(surface.RenderBitmap(), 80, 50); Require(pixel.A == alpha && (alpha == 0 || Math.Abs(pixel.R - 200) <= 2 && Math.Abs(pixel.G - 220) <= 2 && Math.Abs(pixel.B - 240) <= 2), "Patch composited over opaque old pixels at alpha " + alpha); Require(Pixel(surface.RenderBitmap(), 10, 10) == Colors.Red, "Patch cleared pixels outside the selection");
            }
        });
        check("Transparent replacement clears lower editable objects, preserves upper layers and composes overlapping masks in clipboard and projects", () =>
        {
            var surface = new DrawingSurface(); surface.SetDocument(ImageOperations.Render(320, 200, _ => { }));
            surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = 40, Y = 30, EndX = 260, EndY = 170, Fill = "#FFFF0000", Color = "#FFFF0000", Thickness = 1 });
            surface.ApplyPrototypeChange(PrototypeService.Change(surface.PrototypeInput(new Rect(100, 70, 80, 50)), Colors.Transparent, null)); var patch = surface.Selected!;
            surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = 120, Y = 80, EndX = 135, EndY = 95, Fill = "#FF00FF00", Color = "#FF00FF00", Thickness = 1 });
            Require(Pixel(surface.RenderBitmap(), 160, 100).A == 0 && Pixel(surface.RenderBitmap(), 80, 100) == Colors.Red && Pixel(surface.RenderBitmap(), 125, 85) == Colors.Lime, "Mask did not respect the layer order");
            surface.Select(patch); surface.MoveSelected(-40, 0); Require(Pixel(surface.RenderBitmap(), 80, 100).A == 0 && Pixel(surface.RenderBitmap(), 160, 100) == Colors.Red, "Moving a mask did not move its clear footprint"); surface.Undo();
            surface.ApplyPrototypeChange(PrototypeService.Change(surface.PrototypeInput(new Rect(150, 60, 60, 80)), Colors.Transparent, null)); Require(Pixel(surface.RenderBitmap(), 160, 100).A == 0 && Pixel(surface.RenderBitmap(), 190, 100).A == 0, "Overlapping masks cancelled each other");
            surface.SelectAll(); var selection = surface.CopySelection(); Require(selection.Objects!.Count(a => a.ReplacesUnderlay) == 2, "Clipboard lost replacement metadata");
            var bounds = Rect.Empty; foreach (var a in surface.Objects) bounds.Union(surface.Bounds(a)); double padding = Math.Max(3, surface.Objects.Max(a => a.Thickness * AnnotationTransforms.Scale(a)) + 2); bounds.Inflate(padding, padding);
            Require(Pixel(selection.Image, (int)(170 - bounds.X), (int)(100 - bounds.Y)).A == 0, "Clipboard preview brought back masked objects");
            var path = Path.Combine(root, "transparent-layers.shot"); ProjectFile.Save(path, surface.Snapshot()); var saved = ProjectFile.Load(path); var restored = new DrawingSurface(); restored.SetDocument(saved.Image, saved.Objects); Require(saved.Objects.Count(a => a.ReplacesUnderlay) == 2 && Bytes(restored.RenderBitmap()).SequenceEqual(Bytes(surface.RenderBitmap())), "Project did not restore clear layers");
        });
        check("Rotated replacement masks follow their image transform and effect sampling honours only the layers below each effect", () =>
        {
            var source = ImageOperations.Render(300, 200, dc => dc.DrawRectangle(Brushes.Red, null, new Rect(0, 0, 300, 200))); var surface = new DrawingSurface(); surface.SetDocument(source);
            surface.ApplyPrototypeChange(PrototypeService.Change(surface.PrototypeInput(new Rect(100, 60, 80, 60)), Colors.Transparent, null)); surface.UpdateSelected(a => a.Angle = 45);
            Require(Pixel(surface.RenderBitmap(), 140, 90).A == 0 && Pixel(surface.RenderBitmap(), 102, 62) == Colors.Red, "Clear footprint ignored image rotation");
            surface.SetDocument(Source()); surface.ApplyPrototypeChange(PrototypeService.Change(surface.PrototypeInput(new Rect(30, 20, 430, 120)), Colors.Transparent, null));
            surface.Add(new Annotation { Tool = EditorTool.Magnify, X = 40, Y = 30, EndX = 440, EndY = 130, Magnification = 2, Color = "#FF0000FF", Thickness = 1 }); Require(RedPixels(surface.RenderBitmap(), new Int32Rect(45, 35, 390, 90)) == 0, "Magnification resampled erased original text");
            surface.SetDocument(source); surface.Add(new Annotation { Tool = EditorTool.Magnify, X = 50, Y = 30, EndX = 250, EndY = 170, Magnification = 2, Thickness = 1 }); surface.ApplyPrototypeChange(PrototypeService.Change(surface.PrototypeInput(new Rect(120, 70, 50, 50)), Colors.Transparent, null));
            Require(Pixel(surface.RenderBitmap(), 140, 90).A == 0 && Pixel(surface.RenderBitmap(), 80, 90) == Colors.Red, "An upper mask leaked into a lower effect or failed to clear it");
        });
        check("Transparent dialog enables Apply, preserves typed text through asynchronous OCR and shows original letters only when requested", () =>
        {
            var source = Source(); var input = new PrototypeInput(source, new Int32Rect(40, 35, 400, 85), new Point()); var dialog = new PrototypeDialog(input, true);
            try
            {
                var content = (FrameworkElement)dialog.Content; content.Measure(new Size(790, 740)); content.Arrange(new Rect(0, 0, 790, 740)); content.UpdateLayout(); var nodes = Descendants(content).ToArray();
                var text = nodes.OfType<TextBox>().Single(t => t.Name == "PrototypeTextInput"); var preview = nodes.OfType<Image>().Single(); var original = nodes.OfType<CheckBox>().Single(t => Equals(t.Content, L.T("Показать оригинал"))); var apply = nodes.OfType<Button>().Single(t => t.Name == "PrototypeApplyButton");
                Await(dialog.AnalyzeAsync, () => text.Text = "X"); Require(text.Text == "X" && apply.IsEnabled, "OCR overwrote user typing or transparent background disabled Apply");
                var undo = nodes.OfType<Button>().Single(b => b.Name == "PrototypeUndoButton");
                var redo = nodes.OfType<Button>().Single(b => b.Name == "PrototypeRedoButton");
                undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Require(text.Text.Contains("ORIGINAL", StringComparison.OrdinalIgnoreCase) && redo.IsEnabled,
                    "Undo after early typing did not restore the detected text");
                redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Require(text.Text == "X" && !redo.IsEnabled, "Redo did not restore typing done during analysis");
                var changed = SelfTest.RenderImage(preview.Source); Require(Bytes(new CroppedBitmap(changed, new Int32Rect(250, 40, 160, 75))).Where((_, i) => i % 4 == 3).All(a => a == 0), "Old raster tail is visible in replacement preview");
                original.IsChecked = true; Require(Bytes(SelfTest.RenderImage(preview.Source)).SequenceEqual(Bytes(source)), "Show original does not show the source"); original.IsChecked = false; Require(Bytes(SelfTest.RenderImage(preview.Source)).SequenceEqual(Bytes(changed)), "Turning original off kept the old text");
                Require(VisualTreeHelper.GetParent(preview) is Border { Background: DrawingBrush }, "Transparent preview has no checkerboard");
                var surface = new DrawingSurface(); surface.SetDocument(source); surface.ApplyPrototypeChange(dialog.BuildChange()); Require(Bytes(surface.RenderBitmap()).SequenceEqual(Bytes(changed)), "Applied transparent result differs from preview");
                content.UpdateLayout(); var image = new RenderTargetBitmap(790, 740, 96, 96, PixelFormats.Pbgra32); image.Render(content); Storage.SaveImage(image, Path.Combine(root, "transparent-replacement-dialog.png"));
            }
            finally { dialog.Close(); }
        });
        check("Saved text replacements reopen from either layer and update the same pair with one undo", () =>
        {
            foreach (bool legacy in new[] { false, true })
            {
                var surface = new DrawingSurface();
                var source = Source();
                surface.SetDocument(source);
                var original = PrototypeService.TextAnnotation("Edited label", "ORIGINAL",
                    new Rect(24, 21, 240, 32), "Arial", 24.5, true, true, Colors.Navy);
                original.TextOutline = true;
                original.TextOutlineWidth = 1.75;
                original.TextOutlineColor = "#FFFFE084";
                original.TextBlurRadius = legacy ? 0 : .7;
                surface.ApplyPrototypeChange(PrototypeService.Change(
                    surface.PrototypeInput(new Rect(40, 35, 400, 85)), Colors.AliceBlue, original));
                var snapshot = surface.Snapshot();
                if (legacy) snapshot.Objects.Single(a => a.Tool == EditorTool.Text).TextReplacementPatchId = null;
                string path = Path.Combine(root, legacy ? "legacy-reopen-replacement.shot" : "reopen-replacement.shot");
                ProjectFile.Save(path, snapshot);

                var editor = new MainWindow(true, true);
                try
                {
                    editor.PrepareRenderPreview(source, EditorTool.Select);
                    var loaded = ProjectFile.Load(path);
                    surface = (DrawingSurface)editor.FindName("Surface");
                    surface.SetDocument(loaded.Image, loaded.Objects, loaded.CanvasColor);
                    var patch = surface.Objects.Single(a => a.ReplacesUnderlay);
                    var text = surface.Objects.Single(a => a.Tool == EditorTool.Text);
                    Require(text.TextReplacementPatchId == (legacy ? (Guid?)null : patch.Id), "The saved project changed the replacement link");
                    var button = (Button)editor.FindName("EditTextReplacementButton");
                    Require(button.Visibility == Visibility.Collapsed, "Layers shows the edit button without a selection");
                    surface.Select(patch);
                    Require(button.Visibility == Visibility.Visible && surface.SelectedTextReplacement()?.Text.Id == text.Id,
                        "Layers cannot reopen the replacement from its patch");
                    surface.Select(text);
                    var pair = surface.SelectedTextReplacement();
                    Require(pair?.Patch.Id == patch.Id && button.Visibility == Visibility.Visible,
                        "Layers cannot reopen the replacement from its label");

                    var before = Bytes(surface.RenderBitmap());
                    var edit = surface.OpenTextReplacement(patch, text);
                    Require(edit.Background == Colors.AliceBlue && RedPixels(edit.Input.Image, edit.Input.Area) > 200,
                        "The dialog lost the chosen background colour or the original text");
                    var dialog = new PrototypeDialog(edit);
                    PrototypeChange update;
                    try
                    {
                        var content = (FrameworkElement)dialog.Content;
                        content.Measure(new Size(790, 740));
                        content.Arrange(new Rect(0, 0, 790, 740));
                        content.UpdateLayout();
                        var textInput = Descendants(content).OfType<TextBox>().Single(t => t.Name == "PrototypeTextInput");
                        var initial = dialog.BuildChange().Text!;
                        Require(textInput.Text == "Edited label" && initial.FontFamily == "Arial" && initial.FontSize == 24.5 &&
                            initial.Bold && initial.Italic && initial.Color == original.Color && initial.TextOutline &&
                            initial.TextOutlineWidth == 1.75 && Math.Abs(initial.TextBlurRadius - original.TextBlurRadius) < .001,
                            "Reopening reset text or formatting");
                        textInput.Text = "Updated label";
                        update = dialog.BuildChange() with
                        {
                            Patch = PrototypeService.BackgroundPatch(edit.Patch.PixelWidth, edit.Patch.PixelHeight, Colors.Beige)
                        };
                    }
                    finally { dialog.Close(); }
                    Require(!surface.CanUndo && Bytes(surface.RenderBitmap()).SequenceEqual(before),
                        "Editing and closing the modal changed the document");

                    var preview = SelfTest.RenderImage(edit.Preview(update));
                    Require(surface.UpdateTextReplacement(patch.Id, text.Id, update), "Could not apply the revised replacement");
                    var saved = surface.Objects.Single(a => a.Tool == EditorTool.Text);
                    var result = surface.RenderBitmap();
                    var crop = new Int32Rect((int)edit.Input.DocumentOrigin.X, (int)edit.Input.DocumentOrigin.Y,
                        preview.PixelWidth, preview.PixelHeight);
                    Require(surface.Objects.Count == 2 && saved.Id == text.Id && saved.Text == "Updated label" &&
                        saved.TextReplacementPatchId == patch.Id && saved.X == text.X && saved.Y == text.Y &&
                        Pixel(result, 390, 90) == Colors.Beige &&
                        Bytes(new CroppedBitmap(result, crop)).SequenceEqual(Bytes(preview)) &&
                        surface.ExportSession().Undo.Count == 1, "Applying duplicated layers, moved text, or differed from the preview");
                    surface.Undo();
                    Require(Bytes(surface.RenderBitmap()).SequenceEqual(before), "Undo did not restore the former replacement");
                }
                finally { editor.DisposeRenderPreview(); }
            }
        });
        check("Black text on transparent background retains its ink colour and alpha-aware font matching finds a plausible installed font", () =>
        {
            var image = ImageOperations.Render(280, 90, dc => dc.DrawText(new FormattedText("BLACK", L.Culture, FlowDirection.LeftToRight, new Typeface("Arial"), 32, Brushes.Black, 1), new Point(20, 20)));
            var bounds = PrototypeService.Measure("BLACK", "Arial", 32, false, false).BuildGeometry(new Point(20, 20)).Bounds; var ink = PrototypeService.EstimateInk(image, bounds, Colors.Transparent); Require(ink == Colors.Black, "Transparent black text became white or invisible");
            var result = FontMatchService.Match(image, new("BLACK", bounds, 99), Colors.Transparent, ink, new[] { "Arial", "Segoe UI", "Consolas" }, CancellationToken.None); Require(result.Count == 3 && result[0].Family == "Arial" && result[0].Size > 27 && result[0].Size < 37, "Transparent font matching ignored alpha");
        });
        check("Replacement ink sampling uses the background around each OCR word and ignores unrelated pixels between words", () =>
        {
            var ink = Color.FromRgb(242, 207, 89);
            var label = PrototypeService.Measure("TEXT", "Arial", 26, false, false);
            var first = new Point(26, 34);
            var second = new Point(246, 34);
            var image = ImageOperations.Render(360, 132, dc =>
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 360, 132));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(34, 53, 65)), null, new Rect(14, 23, 120, 55));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(55, 37, 68)), null, new Rect(230, 23, 120, 55));
                dc.DrawRectangle(Brushes.DarkGreen, null, new Rect(140, 23, 80, 55));
                label.SetForegroundBrush(new SolidColorBrush(ink));
                dc.DrawText(label, first);
                dc.DrawText(label, second);
            });
            var words = new[] { label.BuildGeometry(first).Bounds, label.BuildGeometry(second).Bounds };
            var estimated = PrototypeService.EstimateInk(image, Rect.Union(words[0], words[1]), Colors.White, words);
            Require(PrototypeService.Distance(estimated, ink) < 6, $"Read a panel or divider colour as text: {estimated}");
        });
        check("Replacement ink sampling retains low-contrast stroke colours and translucent text on a transparent background", () =>
        {
            foreach (var (ink, background) in new[]
            {
                (Color.FromRgb(39, 49, 66), Color.FromRgb(24, 35, 48)),
                (Color.FromArgb(96, 55, 160, 210), Colors.Transparent)
            })
            {
                var origin = new Point(22.5, 16.25);
                var label = PrototypeService.Measure("NOTE", "Arial", 32, true, false);
                label.SetForegroundBrush(new SolidColorBrush(ink));
                var image = ImageOperations.Render(180, 75, dc =>
                {
                    dc.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, 180, 75));
                    dc.DrawText(label, origin);
                });
                var estimated = PrototypeService.EstimateInk(image, label.BuildGeometry(origin).Bounds, background);
                Require(PrototypeService.Distance(estimated, ink) < 6, $"Expected text colour {ink}, got {estimated}");
            }
        });
    }
}
