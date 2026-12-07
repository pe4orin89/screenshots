using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class PrototypeAndWindowChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static DrawingSurface Surface(MainWindow window) => (DrawingSurface)window.FindName("Surface");
    private static byte[] Pixels(BitmapSource source) => PrototypeService.Pixels(source);
    private static void Equal(BitmapSource a, BitmapSource b) => Require(a.PixelWidth == b.PixelWidth && a.PixelHeight == b.PixelHeight && Pixels(a).SequenceEqual(Pixels(b)), "Image content changed unexpectedly");
    public static void Run(string root, Action<string, Action> check)
    {
        DialogAnalysisCheck(root, check);
        check("A detached tab keeps its identity, editable objects, undo and save path and returns to the main editor", () =>
        {
            var window = new MainWindow(true, true); MainWindow? child = null;
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Select); Surface(window).Add(new Annotation { Tool = EditorTool.Text, X = 50, Y = 60, Text = "Before detaching" });
                var tab = window.HostedTabs.Single(); tab.SavedPath = Path.Combine(root, "detached.shot"); Guid id = tab.Id; var expected = Surface(window).RenderBitmap();
                child = window.DetachTab(id, false); if (child == null) throw new InvalidOperationException("Detach failed"); Require(window.HostedTabs.Count == 0 && child.HostedTabs.Single().Id == id && ReferenceEquals(tab, child.HostedTabs[0]), "Detaching copied or lost the document");
                Equal(expected, Surface(child).RenderBitmap()); Require(Surface(child).CanUndo && child.HostedTabs[0].SavedPath == tab.SavedPath, "Detaching lost history or save path");
                Surface(child).UpdateSelected(a => a.Text = "Edited in another window"); Require(child.ReturnToMain() && child.HostedTabs.Count == 0 && window.HostedTabs.Single().Id == id, "Return did not restore the original tab");
                Require(Surface(window).Objects.Single().Text == "Edited in another window", "Return lost edits"); Surface(window).Undo(); Require(Surface(window).Objects.Single().Text == "Before detaching", "Return lost undo history");
                var restored = App.Store.Workspace.Load(); Require(restored.Tabs.Count(t => t.Id == id) == 1 && restored.Tabs.Single(t => t.Id == id).SavedPath == tab.SavedPath, "Disk session duplicated the tab or lost its path");
            }
            finally { child?.DisposeRenderPreview(); window.DisposeRenderPreview(); }
        });
        check("All editor windows save through one session and closing a detached editor returns all of its tabs", () =>
        {
            var window = new MainWindow(true, true); MainWindow? child = null;
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(500, 300), EditorTool.Select); var first = window.HostedTabs.Single().Id; child = window.DetachTab(first, false)!;
                ((Button)window.FindName("AddTabButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); var second = window.HostedTabs.Single().Id;
                ((Button)child.FindName("AddTabButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); var third = child.HostedTabs.Last().Id;
                Require(child.SaveAllWindows(), "Shared session did not save"); var saved = App.Store.Workspace.Load(); Require(new[] { first, second, third }.All(id => saved.Tabs.Count(t => t.Id == id) == 1), "One window overwrote the other window's tabs");
                child.DisposeRenderPreview(); child = null; Require(window.HostedTabs.Count == 3 && window.HostedTabs.Select(t => t.Id).Distinct().Count() == 3, "Closing detached window lost or duplicated its tabs");
            }
            finally { child?.DisposeRenderPreview(); window.DisposeRenderPreview(); }
        });
        check("Prototype erase samples surrounding background, preserves source pixels and is one undo operation", () =>
        {
            var source = ImageOperations.Render(400, 180, dc =>
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(229, 235, 242)), null, new Rect(0, 0, 400, 180));
                dc.DrawText(new FormattedText("Old label", L.Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 28, Brushes.Black, 1), new Point(80, 60));
            });
            var surface = new DrawingSurface(); surface.SetDocument(source); var input = surface.PrototypeInput(new Rect(72, 52, 180, 52)); var background = PrototypeService.EstimateBackground(input.Image, input.Area);
            Require(background.Color == Color.FromRgb(229, 235, 242) && background.Uniformity > .95, "Background sampling did not match the field");
            surface.ApplyPrototypeChange(PrototypeService.Change(input, background.Color, null)); Require(ReferenceEquals(source, surface.Image) && surface.Objects.Count == 1 && surface.ExportSession().Undo.Count == 1, "Erase modified the original or split undo");
            var pixel = new byte[4]; surface.RenderBitmap().CopyPixels(new Int32Rect(100, 75, 1, 1), pixel, 4, 0); Require(pixel[2] == 229 && pixel[1] == 235 && pixel[0] == 242, "Old label is still visible through the patch");
            surface.Undo(); Equal(source, surface.RenderBitmap()); surface.Redo(); Require(surface.Objects.Count == 1, "Erase redo failed");
        });
        check("Prototype replacement preserves editable text and patch through project save and one undo", () =>
        {
            var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(640, 400)); var input = surface.PrototypeInput(new Rect(70, 80, 220, 60));
            var text = PrototypeService.TextAnnotation("New label", "Old label", new Rect(8, 8, 160, 30), "Segoe UI", 28, true, false, Colors.DarkBlue);
            surface.ApplyPrototypeChange(PrototypeService.Change(input, Colors.White, text)); Require(surface.Objects.Count == 2 && surface.Selected?.Text == "New label" && surface.ExportSession().Undo.Count == 1, "Replace did not create one editable transaction");
            string path = Path.Combine(root, "prototype-edit.shot"); ProjectFile.Save(path, surface.Snapshot()); var file = ProjectFile.Load(path); var read = new DrawingSurface(); read.SetDocument(file.Image, file.Objects, file.CanvasColor); Equal(surface.RenderBitmap(), read.RenderBitmap());
            Require(read.Objects.Any(a => a.Tool == EditorTool.Image && a.ImagePng != null) && read.Objects.Single(a => a.Tool == EditorTool.Text).FontFamily == "Segoe UI", "Project flattened a prototype replacement");
            surface.Undo(); Require(surface.Objects.Count == 0, "One undo did not remove both patch and replacement text");
        });
        check("Selection OCR returns Russian and English words and pixel bounds from the bundled engine", () =>
        {
            var image = ImageOperations.Render(600, 100, dc => { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 600, 100)); dc.DrawText(new FormattedText("HELLO Привет", L.Culture, FlowDirection.LeftToRight, new Typeface("Arial"), 32, Brushes.Black, 1), new Point(25, 22)); });
            var result = OcrService.RecognizeSelectionAsync(image, CancellationToken.None).GetAwaiter().GetResult(); Require(result.Text.Contains("HELLO", StringComparison.OrdinalIgnoreCase) && result.Text.Contains("Привет", StringComparison.OrdinalIgnoreCase) && result.Confidence > 50 && result.Bounds.X >= 20 && result.Bounds.Bottom < 100, "Selection OCR lost languages or coordinate scaling");
            File.WriteAllText(Path.Combine(root, "prototype-ocr-result.txt"), result.Text + "\n" + result.Bounds);
        });
        check("Font matching proposes installed fonts with a plausible size and supports cancellation", () =>
        {
            var sample = ImageOperations.Render(260, 60, dc => { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 260, 60)); dc.DrawText(new FormattedText("New label", L.Culture, FlowDirection.LeftToRight, new Typeface("Arial"), 28, Brushes.Black, 1), new Point(8, 5)); });
            var glyph = PrototypeService.Measure("New label", "Arial", 28, false, false).BuildGeometry(new Point(8, 5)).Bounds; var result = FontMatchService.Match(sample, new("New label", glyph, 99), Colors.White, Colors.Black, new[] { "Arial", "Segoe UI", "Consolas" }, CancellationToken.None);
            Require(result.Count == 3 && result.All(c => c.Size > 20 && c.Size < 38) && result.Select(c => c.Family).Distinct().Count() == 3 && result[0].Family == "Arial", "Font matching did not propose the source font and size");
            using var cancelled = new CancellationTokenSource(); cancelled.Cancel(); bool stopped = false; try { FontMatchService.Match(sample, new("New label", glyph, 99), Colors.White, Colors.Black, new[] { "Arial" }, cancelled.Token); } catch (OperationCanceledException) { stopped = true; } Require(stopped, "Font matching ignored cancellation");
        });
        check("Font matching includes installed faces outside the common list and preserves the numeral shapes", () =>
        {
            const string label = "REQ-094";
            const string family = "Constantia";
            var origin = new Point(8.35, 7.6);
            var text = PrototypeService.Measure(label, family, 40, false, false);
            var sample = ImageOperations.Render(260, 80, dc =>
            {
                dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 260, 80));
                dc.DrawText(text, origin);
            });
            var match = FontMatchService.Match(sample, new(label, text.BuildGeometry(origin).Bounds, 99), Colors.Black, Colors.White,
                new[] { "Times New Roman", "Georgia", "Cambria", family }, CancellationToken.None).FirstOrDefault();
            Require(match is { Family: family, Bold: false, Italic: false } && Math.Abs(match.Size - 40) <= 1,
                "A common face was ranked above the installed source font");
        });
        check("Font matching checks the alphabet of a short identifier against the raster before picking the face", () =>
        {
            var previous = App.Settings.OcrLanguages;
            try
            {
                App.Settings.OcrLanguages = new() { "rus", "eng" };
                const string label = "REQ-094";
                var origin = new Point(10, 4);
                var text = PrototypeService.Measure(label, "Times New Roman", 37, false, false);
                var sample = ImageOperations.Render(180, 51, dc =>
                {
                    dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 180, 51));
                    dc.DrawText(text, origin);
                });
                var selection = new OcrSelection("ВЕО-094", text.BuildGeometry(origin).Bounds, 91);
                var result = FontMatchService.MatchSelectionAsync(sample, selection, Colors.Black, Colors.White,
                    new[] { "Times New Roman", "Georgia", "Cambria" }, CancellationToken.None).GetAwaiter().GetResult();
                Require(result.Text == label && result.Matches.FirstOrDefault()?.Family == "Times New Roman",
                    $"The ambiguous identifier selected {result.Text} in {result.Matches.FirstOrDefault()?.Family}");

                App.Settings.OcrLanguages = new() { "rus" };
                Require(OcrService.RecognizeLatinIdentifierAlternativeAsync(sample, selection, CancellationToken.None).GetAwaiter().GetResult() == null,
                    "Font matching activated an OCR language disabled in settings");
            }
            finally { App.Settings.OcrLanguages = previous; }
        });
        check("Text replacement compares both cases per OCR word and keeps confirmed mixed-case names", () =>
        {
            var actual = new[] { "Hello", "WORLD", "Новый", "ТЕКСТ", "eBook", "iPhone" };
            var origins = new[] { new Point(20, 18), new Point(140, 18), new Point(20, 66), new Point(140, 66), new Point(270, 66), new Point(392, 66) };
            const double size = 32;
            var labels = actual.Select(word => PrototypeService.Measure(word, "Arial", size, false, false)).ToArray();
            var image = ImageOperations.Render(530, 130, dc =>
            {
                dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 530, 130));
                for (int i = 0; i < labels.Length; i++) dc.DrawText(labels[i], origins[i]);
            });
            var words = labels.Select((label, index) => label.BuildGeometry(origins[index]).Bounds).ToArray();
            var bounds = words.Aggregate(Rect.Empty, Rect.Union);
            const string expected = "Hello WORLD\nНовый ТЕКСТ eBook iPhone";
            const string recognized = "hello world\nНОВЫЙ текст ebook iPhone";
            var result = FontMatchService.MatchSelectionAsync(image, new OcrSelection(recognized, bounds, 88) { WordBounds = words },
                Colors.Black, Colors.White, new[] { "Arial", "Segoe UI", "Consolas" }, CancellationToken.None).GetAwaiter().GetResult();
            Require(result.Text == expected, $"Case comparison returned {result.Text}");
        });
        check("Text replacement estimates size from the glyphs on separate lines with different spacing", () =>
        {
            const double size = 28;
            const string phrase = "Test\nsize";
            var first = PrototypeService.Measure("Test", "Arial", size, false, false);
            var second = PrototypeService.Measure("size", "Arial", size, false, false);
            var top = new Point(20, 12);
            var bottom = new Point(20, 105);
            var image = ImageOperations.Render(220, 150, dc =>
            {
                dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, 220, 150));
                dc.DrawText(first, top);
                dc.DrawText(second, bottom);
            });
            var words = new[] { first.BuildGeometry(top).Bounds, second.BuildGeometry(bottom).Bounds };
            var result = FontMatchService.MatchSelectionAsync(image, new OcrSelection(phrase, Rect.Union(words[0], words[1]), 99) { WordBounds = words },
                Colors.Black, Colors.White, new[] { "Arial" }, CancellationToken.None).GetAwaiter().GetResult();
            var best = result.Matches.FirstOrDefault();
            Require(result.Text == phrase && best != null && Math.Abs(best.Size - size) < 2,
                $"Line spacing inflated the suggested size to {best?.Size} px");
        });
        check("Prototype dialog retains Apply and Cancel at short heights and large text sizes", () =>
        {
            var image = SelfTest.MakeSample(400, 180); var input = new PrototypeInput(image, new Int32Rect(60, 60, 200, 40), new Point());
            foreach (bool replace in new[] { false, true })
            {
                var dialog = new PrototypeDialog(input, replace);
                try
                {
                    foreach (double font in new[] { 13.0, 18.0 })
                    {
                        dialog.FontSize = font; var content = (FrameworkElement)dialog.Content; content.Measure(new Size(620, 410)); content.Arrange(new Rect(0, 0, 620, 410)); content.UpdateLayout();
                        var apply = Descendants(content).OfType<Button>().Single(b => b.Name == "PrototypeApplyButton"); var bounds = apply.TransformToAncestor(content).TransformBounds(new Rect(apply.RenderSize)); Require(bounds.Bottom <= 410 && bounds.Right <= 620 && apply.ActualHeight >= 28, "Prototype footer is clipped");
                    }
                }
                finally { dialog.Close(); }
            }
        });
    }
    private static void DialogAnalysisCheck(string root, Action<string, Action> check)
    {
        check("Prototype dialog completes local OCR and font matching on the UI thread", () =>
        {
            var image = ImageOperations.Render(400, 140, dc => { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 400, 140)); dc.DrawText(new FormattedText("Old label", L.Culture, FlowDirection.LeftToRight, new Typeface("Arial"), 28, Brushes.Black, 1), new Point(60, 50)); });
            var dialog = new PrototypeDialog(new(image, new Int32Rect(45, 40, 210, 55), new Point()), true);
            try
            {
                var content = (FrameworkElement)dialog.Content; content.Measure(new Size(790, 740)); content.Arrange(new Rect(0, 0, 790, 740)); content.UpdateLayout();
                var dispatcher = Dispatcher.CurrentDispatcher; var previous = SynchronizationContext.Current;
                Task task; SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
                try { task = dialog.AnalyzeAsync(); } finally { SynchronizationContext.SetSynchronizationContext(previous); }
                var frame = new DispatcherFrame(); var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) }; timer.Tick += (_, _) => frame.Continue = false;
                _ = task.ContinueWith(_ => dispatcher.InvokeAsync(() => frame.Continue = false), TaskScheduler.Default); timer.Start(); if (!task.IsCompleted) Dispatcher.PushFrame(frame); timer.Stop();
                Require(task.IsCompletedSuccessfully, "Dialog analysis did not complete on the UI thread"); content.UpdateLayout();
                var text = Descendants(content).OfType<TextBox>().Single(x => x.Name == "PrototypeTextInput"); var matches = Descendants(content).OfType<ComboBox>().Single(x => x.Name == "PrototypeMatches"); var apply = Descendants(content).OfType<Button>().Single(x => x.Name == "PrototypeApplyButton");
                Require(text.Text.Contains("Old", StringComparison.OrdinalIgnoreCase) && matches.Items.Count == 3 && apply.IsEnabled, "Dialog did not populate OCR text, fonts and Apply");
                var bitmap = new RenderTargetBitmap(790, 740, 96, 96, PixelFormats.Pbgra32); bitmap.Render(content); Storage.SaveImage(bitmap, Path.Combine(root, "prototype-dialog.png"));
            }
            finally { dialog.Close(); }
        });
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
}
