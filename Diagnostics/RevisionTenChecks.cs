using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class RevisionTenChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Layout(FrameworkElement element, double width = 1100, double height = 720) { element.Measure(new Size(width, height)); element.Arrange(new Rect(0, 0, width, height)); element.UpdateLayout(); }
    private static byte[] Pixels(BitmapSource source)
    { var bitmap = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0); byte[] data = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(data, bitmap.PixelWidth * 4, 0); return data; }
    private static void Equal(BitmapSource a, BitmapSource b, string message) => Require(a.PixelWidth == b.PixelWidth && a.PixelHeight == b.PixelHeight && Pixels(a).SequenceEqual(Pixels(b)), message);
    private static DrawingSurface Sketch()
    {
        var surface = new DrawingSurface(); surface.SetDocument(ImageOperations.Render(420, 300, dc => dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 420, 300))), canvasColor: "#FFFFFFFF");
        var image = ImageOperations.Render(240, 180, dc =>
        {
            for (int y = 0; y < 180; y += 4) for (int x = 0; x < 240; x += 4)
            { var color = Color.FromRgb((byte)(x % 256), (byte)(y % 256), (byte)((x / 4 + y / 4) % 2 == 0 ? 35 : 235)); dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(x, y, 4, 4)); }
        });
        surface.Add(new Annotation { Tool = EditorTool.Image, X = 40, Y = 40, EndX = 280, EndY = 220, ImagePng = AnnotationAssets.Encode(image) });
        surface.Add(new Annotation { Tool = EditorTool.Text, X = 100, Y = 90, Text = "Canvas", FontSize = 25, Color = "#FF101010" }); return surface;
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Enter reserves trailing empty text lines without moving the first line before the next glyph", () =>
        {
            var window = new MainWindow(true, true); var surface = (DrawingSurface)window.FindName("Surface");
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(1000, 600), EditorTool.Text);
                foreach (string font in new[] { "Segoe UI", "Lucida Sans" })
                {
                    surface.Add(new Annotation { Tool = EditorTool.Text, X = 90, Y = 100, Text = "First line", FontFamily = font, FontSize = 30 }); Layout((FrameworkElement)window.Content); Require(surface.BeginInlineText(), "Inline editor has no adorner layer"); Layout((FrameworkElement)window.Content);
                    var editor = (TextBox)VisualTreeHelper.GetChild(AdornerLayer.GetAdornerLayer(surface).GetAdorners(surface)!.Single(), 0);
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); Layout((FrameworkElement)window.Content);
                    double firstY = editor.GetRectFromCharacterIndex(0).Y; double oneLine = editor.GetRectFromCharacterIndex(0).Height;
                    for (int i = 0; i < 3; i++)
                    {
                        editor.AppendText("\r\n"); editor.CaretIndex = editor.Text.Length;
                        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); Layout((FrameworkElement)window.Content);
                        Require(editor.ActualHeight >= oneLine * (i + 2) && Math.Abs(editor.GetRectFromCharacterIndex(0).Y - firstY) < .5, "Empty trailing line scrolled the first line upward: " + font);
                        Require(editor.VerticalOffset < .1, "Text scrolled its caret instead of growing");
                    }
                    editor.AppendText("Next"); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); Layout((FrameworkElement)window.Content);
                    Require(Math.Abs(editor.GetRectFromCharacterIndex(0).Y - firstY) < .5, "Typing after Enter moved the first line"); surface.FinishInlineText(true);
                }
            }
            finally { surface.FinishInlineText(false); window.DisposeRenderPreview(); }
        });
        check("Pixelate and blur on sketches include pasted images and authored text while preserving editable layers", () =>
        {
            foreach (var tool in new[] { EditorTool.Pixelate, EditorTool.Blur })
            {
                var s = Sketch(); var before = s.RenderBitmap(); var area = new Int32Rect(80, 70, 120, 96);
                var expected = ImageOperations.Obscure(before, area, tool == EditorTool.Blur);
                s.Add(new Annotation { Tool = tool, X = area.X, Y = area.Y, EndX = area.X + area.Width, EndY = area.Y + area.Height });
                Equal(expected, new CroppedBitmap(s.RenderBitmap(), area), tool + " used only the blank canvas background");
                Require(s.Objects.Count == 3 && s.Objects[0].Tool == EditorTool.Image && s.Objects[1].Text == "Canvas", "Filtering flattened editable content");
                s.Undo(); Equal(before, s.RenderBitmap(), "Filter undo changed the canvas"); s.Redo(); Equal(expected, new CroppedBitmap(s.RenderBitmap(), area), "Filter redo did not restore the result");
                Storage.SaveImage(s.RenderBitmap(), Path.Combine(root, "canvas-" + tool + ".png"));
            }
        });
        check("Magnification on a sketch samples the composite below the lens and survives project reopening", () =>
        {
            var s = Sketch(); var before = s.RenderBitmap(); var area = new Int32Rect(80, 70, 120, 96); var source = new CroppedBitmap(before, new Int32Rect(110, 94, 60, 48));
            var background = new CroppedBitmap(before, area);
            var expected = ImageOperations.Render(120, 96, dc => { dc.DrawImage(background, new Rect(0, 0, 120, 96)); dc.DrawImage(source, new Rect(0, 0, 120, 96)); });
            s.Add(new Annotation { Tool = EditorTool.Magnify, X = 80, Y = 70, EndX = 200, EndY = 166, Magnification = 2, Thickness = 1, Color = "#00000000" });
            Equal(expected, new CroppedBitmap(s.RenderBitmap(), area), "Lens ignored the pasted image or text");
            string path = Path.Combine(root, "canvas-lens.shot"); ProjectFile.Save(path, s.Snapshot()); var document = ProjectFile.Load(path); var reopened = new DrawingSurface(); reopened.SetDocument(document.Image, document.Objects, document.CanvasColor);
            Equal(s.RenderBitmap(), reopened.RenderBitmap(), "Reopened lens changed its source"); Storage.SaveImage(s.RenderBitmap(), Path.Combine(root, "canvas-lens.png"));
        });
        check("Moving a transformed filter resamples its new location and redrawing refreshes the underlying layers", () =>
        {
            var s = Sketch(); var before = s.RenderBitmap(); var area = new Int32Rect(105, 85, 120, 96);
            var effect = new Annotation { Tool = EditorTool.Pixelate, X = 80, Y = 70, EndX = 200, EndY = 166, Transform = AffineTransform.From(new Matrix(1, 0, 0, 1, 25, 15)) }; s.Add(effect);
            Equal(ImageOperations.Obscure(before, area, false), new CroppedBitmap(s.RenderBitmap(), area), "Transformed filter sampled its old coordinates");
            s.Select(s.Objects.First(a => a.Tool == EditorTool.Image)); s.MoveSelected(12, 8);
            var snapshot = s.Snapshot(); var reference = new DrawingSurface(); reference.SetDocument(snapshot.Image, snapshot.Objects.Where(a => a.Tool != EditorTool.Pixelate), snapshot.CanvasColor);
            Equal(ImageOperations.Obscure(reference.RenderBitmap(), area, false), new CroppedBitmap(s.RenderBitmap(), area), "Filter reused stale pixels after the image moved");
            var repeated = s.RenderBitmap(); int renders = s.EffectRasterizations; Equal(repeated, s.RenderBitmap(), "Composite effect rendering is not deterministic");
            Require(s.EffectRasterizations == renders, "An unchanged redraw recomputed the effect source");
            var imageObject = s.Objects.First(a => a.Tool == EditorTool.Image); s.Tool = EditorTool.Select; s.Select(imageObject);
            s.BeginSelectionInteraction(new Point(240, 190), System.Windows.Input.ModifierKeys.None, capture: false); s.UpdateSelectionInteraction(new Point(252, 198), System.Windows.Input.ModifierKeys.None);
            var duringDrag = s.RenderBitmap(); s.CancelGesture(); Equal(repeated, s.RenderBitmap(), "Cancelling a drag left stale effect pixels");
            Require(!Pixels(duringDrag).SequenceEqual(Pixels(repeated)), "A live drag did not refresh the effect source");
        });
        check("Selected diagram links reconnect either endpoint without changing identity; invalid drops and Esc keep the original", () =>
        {
            var s = new DrawingSurface(); s.SetDocument(SelfTest.MakeSample(900, 600));
            Annotation Node(double x, double y) => new() { Tool = EditorTool.ProcessBlock, X = x, Y = y, EndX = x + 160, EndY = y + 80 };
            var a = Node(40, 50); var b = Node(550, 50); var c = Node(300, 350); s.Add(a); s.Add(b); s.Add(c); var edge = s.ConnectBlocks(a.Id, b.Id); s.Tool = EditorTool.Select; int history = s.ExportSession().Undo.Count;
            Require(s.BeginDiagramInteraction(s.PortPosition(b, BlockPort.Left), false), "Cannot pick a link endpoint"); s.UpdateDiagramInteraction(s.PortPosition(c, BlockPort.Top)); s.CompleteDiagramInteraction();
            Require(edge.Id == s.Selected!.Id && edge.TargetBlockId == c.Id && edge.TargetPort == BlockPort.Top && s.Objects.Count == 4 && s.ExportSession().Undo.Count == history + 1, "Reconnecting target duplicated the link or lost its identity");
            s.Undo(); edge = s.Objects.Single(x => x.Tool == EditorTool.ProcessConnector); Require(edge.TargetBlockId == b.Id, "Reconnect undo lost the original endpoint");
            s.Select(edge); s.BeginDiagramInteraction(s.PortPosition(a, BlockPort.Right), false); s.UpdateDiagramInteraction(s.PortPosition(c, BlockPort.Bottom)); s.CompleteDiagramInteraction(); Require(edge.SourceBlockId == c.Id && edge.SourcePort == BlockPort.Bottom, "Cannot reconnect the source endpoint");
            history = s.ExportSession().Undo.Count; s.BeginDiagramInteraction(s.PortPosition(c, BlockPort.Bottom), false); s.UpdateDiagramInteraction(new Point(800, 500)); Require(s.CompleteDiagramInteraction() == null && edge.SourceBlockId == c.Id && s.ExportSession().Undo.Count == history && !s.IsGestureActive, "Empty drop detached or deleted an existing link");
            s.BeginDiagramInteraction(s.PortPosition(c, BlockPort.Bottom), false); s.UpdateDiagramInteraction(s.PortPosition(a, BlockPort.Top)); s.CancelGesture(); Require(edge.SourceBlockId == c.Id && !s.IsGestureActive && s.ExportSession().Undo.Count == history, "Esc committed an endpoint move");
        });
        check("Always on top toggles the editor itself, creates no separate preview and saves the preference", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings(); var window = new MainWindow(true, true);
            try
            {
                IntPtr handle = new WindowInteropHelper(window).EnsureHandle(); int windows = Application.Current.Windows.Count;
                var item = (MenuItem)window.FindName("EditorOnTopMenuItem"); item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Require(window.Topmost && Native.IsAlwaysOnTop(handle) && item.IsChecked && Application.Current.Windows.Count == windows, "Pin command did not pin the editor or opened another window");
                var store = new Storage(Path.Combine(root, "on-top-setting")); store.SaveSettings(App.Settings); Require(store.LoadSettings().AlwaysOnTop, "Always-on-top setting did not persist");
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); Require(!window.Topmost && !Native.IsAlwaysOnTop(handle) && !item.IsChecked, "Editor cannot leave topmost mode");
            }
            finally { window.DisposeRenderPreview(); App.Settings = previous; }
        });
        check("Palette's full content fits the taller window and tab close buttons use the centred red-hover template", () =>
        {
            var picker = new ColorPickerDialog(Colors.CornflowerBlue); var window = new MainWindow(true, true);
            try
            {
                var body = (FrameworkElement)picker.Content; Layout(body, 410, 615);
                var scroll = Descendants(body).OfType<ScrollViewer>().First(); Require(picker.Height >= 630 && scroll.ExtentHeight <= scroll.ViewportHeight + .5, "Palette still needs scrolling at its normal height");
                window.PrepareRenderPreview(SelfTest.MakeSample(600, 400), EditorTool.Select); Layout((FrameworkElement)window.Content);
                var tabs = (Panel)window.FindName("TabsPanel"); var chip = (Border)tabs.Children[0]; var close = Descendants(chip).OfType<Button>().Single(x => Equals(x.Content, "×"));
                var chrome = (Border)close.Template.FindName("CloseChrome", close); var glyph = (FrameworkElement)close.Template.FindName("CloseGlyph", close); var center = glyph.TranslatePoint(new Point(glyph.ActualWidth / 2, glyph.ActualHeight / 2), chrome);
                Require(Math.Abs(center.X - chrome.ActualWidth / 2) <= .5 && Math.Abs(center.Y - chrome.ActualHeight / 2) <= .5 && ReferenceEquals(close.Style, window.FindResource("PopupCloseButton")), "Tab close button lost the red-hover style or centring");
                var image = new RenderTargetBitmap(410, 615, 96, 96, PixelFormats.Pbgra32); image.Render(body); Storage.SaveImage(image, Path.Combine(root, "palette-taller.png"));
            }
            finally { picker.Close(); window.DisposeRenderPreview(); }
        });
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
}
