using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class ColorSamplingAndSoftTextChecks
{
    private static void Require(bool condition, string error) { if (!condition) throw new InvalidOperationException(error); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static T Await<T>(Func<Task<T>> factory)
    {
        var dispatcher = Dispatcher.CurrentDispatcher; var previous = SynchronizationContext.Current; Task<T> task;
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
        try { task = factory(); } finally { SynchronizationContext.SetSynchronizationContext(previous); }
        var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) }; timer.Tick += (_, _) => frame.Continue = false;
        _ = task.ContinueWith(_ => dispatcher.InvokeAsync(() => frame.Continue = false), TaskScheduler.Default);
        timer.Start(); if (!task.IsCompleted) Dispatcher.PushFrame(frame); timer.Stop(); Require(task.IsCompleted, "Sampling did not finish"); return task.GetAwaiter().GetResult();
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Screen eyedropper samples exact physical pixels on negative monitor coordinates and clamps at desktop edges", () =>
        {
            var image = SelfTest.MakeSample(360, 240); var desktop = new Rect(-240, -80, 360, 240); var pixels = PrototypeService.Pixels(image);
            foreach (var point in new[] { new Point(-240, -80), new Point(-123, 12), new Point(119.9, 159.9), new Point(-900, 900) })
            {
                int x = Math.Clamp((int)Math.Floor(point.X - desktop.X), 0, 359), y = Math.Clamp((int)Math.Floor(point.Y - desktop.Y), 0, 239), i = (y * 360 + x) * 4;
                var expected = Color.FromRgb(pixels[i + 2], pixels[i + 1], pixels[i]); Require(ScreenColorSampler.Sample(image, desktop, point) == expected, "Sampled the wrong physical pixel");
                var overlay = new ColorSampleOverlay(image, desktop); try { overlay.MovePointer(point); Require(overlay.SampleColor == expected, "Overlay and sampler coordinates differ"); } finally { overlay.Close(); }
            }
        });
        check("Eyedropper hides complete native modal frames and selection overlays, then restores all original states", () =>
        {
            var main = new MainWindow(true, true); Window? modal = null; ColorPickerDialog? palette = null;
            try
            {
                var rootHandle = new WindowInteropHelper(main).EnsureHandle(); modal = new Window { Owner = main, Opacity = .73, IsHitTestVisible = false }; var modalHandle = new WindowInteropHelper(modal).EnsureHandle();
                palette = new ColorPickerDialog(Colors.Coral) { Owner = modal }; var handle = new WindowInteropHelper(palette).EnsureHandle();
                var surface = (DrawingSurface)main.FindName("Surface"); bool before = Native.IsAppCloaked(rootHandle);
                using (new DialogSamplingMask(palette))
                {
                    Require(Native.IsAppCloaked(handle) && Native.IsAppCloaked(modalHandle), "A native frame still obscures the screenshot");
                    Require(Native.IsAppCloaked(rootHandle) == before && main.Opacity == 1 && surface.SamplingOverlaysSuppressed, "Mask hid the main editor or left its selection tint");
                    Require(palette.Opacity == 0 && modal.Opacity == 0 && !palette.IsHitTestVisible, "Modal content was not masked");
                }
                Require(!Native.IsAppCloaked(handle) && !Native.IsAppCloaked(modalHandle) && !surface.SamplingOverlaysSuppressed, "Cloak or selection suppression leaked after sampling");
                Require(palette.Opacity == 1 && palette.IsHitTestVisible && modal.Opacity == .73 && !modal.IsHitTestVisible, "Original window states changed");
            }
            finally { palette?.Close(); modal?.Close(); main.DisposeRenderPreview(); }
        });
        check("Eyedropper accept, cancel and capture failure restore the palette without altering its current colour", () =>
        {
            var image = SelfTest.MakeSample(360, 240); var palette = new ColorPickerDialog(Colors.Salmon);
            try
            {
                foreach (int mode in new[] { 0, 1, 2 })
                {
                    bool failed = false; Color? picked = null;
                    try { picked = Await(() => ScreenColorSampler.PickAsync(palette, new Rect(-100, 0, 360, 240), _ => { Require(palette.Opacity == 0, "Palette was visible during capture"); if (mode == 2) throw new IOException("Capture failed"); return image; }, overlay => { overlay.MovePointer(new Point(-40, 65)); return mode == 0; })); }
                    catch (IOException) { failed = true; }
                    Require(palette.Opacity == 1 && palette.IsHitTestVisible && palette.SelectedColor == Colors.Salmon, "Sample, cancellation or failure changed the palette before acceptance");
                    Require(mode == 0 ? picked == ScreenColorSampler.Sample(image, new Rect(-100, 0, 360, 240), new Point(-40, 65)) : mode == 1 ? picked == null : failed, "Sampling returned the wrong result");
                }
            }
            finally { palette.Close(); }
        });
        check("Custom palette slots persist across dialogs and settings reloads and update canvas swatches without recolouring the canvas", () =>
        {
            var original = App.Settings; App.Settings = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(original))!;
            var main = new MainWindow(true, true); var first = new ColorPickerDialog(Colors.Red); var second = new ColorPickerDialog(Colors.Black);
            try
            {
                var surface = (DrawingSurface)main.FindName("Surface"); var before = surface.Image;
                var content = (FrameworkElement)first.Content; content.Measure(new Size(410, 650)); content.Arrange(new Rect(0, 0, 410, 650));
                Require(Descendants(content).OfType<Button>().Any(b => b.Name == "ScreenEyedropperButton"), "Common palette has no eyedropper");
                first.SetColor(Color.FromArgb(128, 42, 155, 204));
                var slot = Descendants(content).OfType<Button>().Single(b => b.Name == "PaletteSlot3"); var replace = (MenuItem)slot.ContextMenu.Items[0]; replace.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                string custom = "#802A9BCC"; Require(ColorPalette.Colors[3] == custom && App.Store.LoadSettings().PaletteColors[3] == custom, "Custom slot was not persisted");
                var other = (FrameworkElement)second.Content; other.Measure(new Size(410, 650)); other.Arrange(new Rect(0, 0, 410, 650));
                Require(Equals(Descendants(other).OfType<Button>().Single(b => b.Name == "PaletteSlot3").ToolTip, custom), "Another open palette did not update");
                Require(((ColorChoice)main.FindName("CanvasColourInput")).Swatches.Children.OfType<Button>().Any(b => Equals(b.Tag, custom)) && ReferenceEquals(before, surface.Image), "Canvas palette did not update or recoloured the document");
                Require(((ColorChoice)main.FindName("ColorInput")).Swatches.Children.OfType<Button>().Any(b => Equals(b.Tag, custom) && b.ContextMenu != null), "Annotation popup still has a different fixed palette");
                App.Settings = App.Store.LoadSettings(); Require(ColorPalette.Colors[3] == custom, "Restart lost a custom colour");
                slot = Descendants(content).OfType<Button>().Single(b => b.Name == "PaletteSlot3"); ((MenuItem)slot.ContextMenu.Items[1]).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Require(ColorPalette.Colors[3] == ColorPickerDialog.Presets[3], "Reset did not restore the standard colour");
            }
            finally { first.Close(); second.Close(); main.DisposeRenderPreview(); App.Settings = original; App.Store.SaveSettings(original); }
        });
        check("Text softening changes glyph edges while preserving the patch, other pixels, editable text and one-step undo", () =>
        {
            var background = Color.FromRgb(4, 20, 66); var source = ImageOperations.Render(480, 200, dc => dc.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, 480, 200)));
            var surface = new DrawingSurface(); surface.SetDocument(source); var input = surface.PrototypeInput(new Rect(60, 55, 300, 70));
            var text = PrototypeService.TextAnnotation("New label", "Old label", new Rect(6, 10, 180, 35), "Arial", 38, false, false, Colors.White);
            surface.ApplyPrototypeChange(PrototypeService.Change(input, background, text)); var sharp = surface.RenderBitmap(); surface.UpdateSelected(a => a.TextBlurRadius = 2); var soft = surface.RenderBitmap();
            var a = PrototypeService.Pixels(sharp); var b = PrototypeService.Pixels(soft); int different = 0; double sharpEnergy = 0, softEnergy = 0;
            for (int y = 0; y < 200; y++) for (int x = 0; x < 480; x++)
            {
                int i = (y * 480 + x) * 4; if (a[i] != b[i] || a[i + 1] != b[i + 1] || a[i + 2] != b[i + 2]) { different++; Require(x >= 50 && x <= 370 && y >= 45 && y <= 140, "Softening touched pixels outside the new label"); }
                if (x > 0) { sharpEnergy += Math.Pow(a[i] - a[i - 4], 2); softEnergy += Math.Pow(b[i] - b[i - 4], 2); }
            }
            Require(different > 100 && softEnergy < sharpEnergy * .85, "Softening did not reduce sharp text edges");
            Require(ReferenceEquals(surface.Image, source) && surface.Selected?.Tool == EditorTool.Text && surface.Selected.Text == "New label" && surface.Selected.Clone().TextBlurRadius == 2, "Softening flattened the editable label");
            var path = Path.Combine(root, "soft-text.shot"); ProjectFile.Save(path, surface.Snapshot()); var saved = ProjectFile.Load(path); var restored = new DrawingSurface(); restored.SetDocument(saved.Image, saved.Objects); Require(restored.Objects.Single(x => x.Tool == EditorTool.Text).TextBlurRadius == 2 && PrototypeService.Pixels(restored.RenderBitmap()).SequenceEqual(b), "Project lost the softened appearance");
            surface.UpdateSelected(x => x.Text = "Edited"); Require(!PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(b), "Cached soft text ignored editing"); surface.Undo(); Require(PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(b), "Undo did not restore the text raster");
            surface.Undo(); Require(PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(a), "Disabling softening did not restore sharp rendering");
            surface.Undo(); Require(surface.Objects.Count == 0 && PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(PrototypeService.Pixels(source)), "Replacement did not undo as one transaction");
            Storage.SaveImage(sharp, Path.Combine(root, "replacement-sharp.png")); Storage.SaveImage(soft, Path.Combine(root, "replacement-soft.png"));
        });
        check("Replacement softening checkbox and slider update the preview and preserve Apply at short dialog heights", () =>
        {
            var image = ImageOperations.Render(400, 140, dc => dc.DrawRectangle(Brushes.Navy, null, new Rect(0, 0, 400, 140)));
            var dialog = new PrototypeDialog(new(image, new Int32Rect(30, 30, 300, 70), new Point()), true);
            try
            {
                var content = (FrameworkElement)dialog.Content; content.Measure(new Size(790, 650)); content.Arrange(new Rect(0, 0, 790, 650)); content.UpdateLayout();
                var nodes = Descendants(content).ToArray(); var checkbox = nodes.OfType<CheckBox>().Single(x => x.Name == "PrototypeSoftenText"); var slider = nodes.OfType<Slider>().Single(x => x.Name == "PrototypeSoftnessSlider"); var preview = nodes.OfType<Image>().Single();
                nodes.OfType<TextBox>().Single(x => x.Name == "PrototypeTextInput").Text = "New text";
                Require(checkbox.IsChecked == true && slider.IsEnabled && slider.Value == .3 && dialog.BuildChange().Text?.TextBlurRadius == .3,
                    "New text replacements should default to 0.3 px of softening");
                checkbox.IsChecked = false;
                var sharp = PrototypeService.Pixels((BitmapSource)preview.Source);
                Require(!slider.IsEnabled && dialog.BuildChange().Text?.TextBlurRadius == 0, "Turning off softening should use sharp text");
                checkbox.IsChecked = true; slider.Value = 2;
                Require(slider.IsEnabled && !PrototypeService.Pixels((BitmapSource)preview.Source).SequenceEqual(sharp), "Checkbox did not update preview"); checkbox.IsChecked = false; Require(PrototypeService.Pixels((BitmapSource)preview.Source).SequenceEqual(sharp), "Disabling softening left a blurred preview");
                content.Measure(new Size(620, 410)); content.Arrange(new Rect(0, 0, 620, 410)); content.UpdateLayout(); var apply = nodes.OfType<Button>().Single(b => b.Name == "PrototypeApplyButton"); Require(apply.TransformToAncestor(content).TransformBounds(new Rect(apply.RenderSize)).Bottom <= 410, "Softness controls clipped Apply");
            }
            finally { dialog.Close(); }
        });
    }
}
