using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class TransparentFilterChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static byte[] Pixels(BitmapSource image) { var converted = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0); var bytes = new byte[image.PixelWidth * image.PixelHeight * 4]; converted.CopyPixels(bytes, image.PixelWidth * 4, 0); return bytes; }
    private static byte Alpha(BitmapSource image, int x, int y) => Pixels(image)[(y * image.PixelWidth + x) * 4 + 3];
    private static void Equal(BitmapSource expected, BitmapSource actual, string message, int tolerance = 0)
    {
        Require(expected.PixelWidth == actual.PixelWidth && expected.PixelHeight == actual.PixelHeight, message + ": size");
        int delta = Pixels(expected).Zip(Pixels(actual), (a, b) => Math.Abs(a - b)).Max(); Require(delta <= tolerance, message + ": pixel delta " + delta);
    }
    private static DrawingSurface Scene()
    {
        var image = ImageOperations.Render(360, 240, dc => dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(96, 167, 139, 250)), null, new Point(110, 75), 42, 22));
        var surface = new DrawingSurface(); surface.SetDocument(image);
        surface.Add(new Annotation { Tool = EditorTool.Pen, Color = "#A0A78BFA", Thickness = 7, Points = new() { new Point(50, 85), new Point(130, 95), new Point(215, 40) } });
        surface.Add(new Annotation { Tool = EditorTool.Text, X = 80, Y = 130, Text = "Alpha", FontFamily = "Arial", FontSize = 28, Color = "#C8A78BFA" }); return surface;
    }
    private static Annotation Filter(EditorTool tool, Int32Rect area) => new() { Tool = tool, X = area.X, Y = area.Y, EndX = area.X + area.Width, EndY = area.Y + area.Height, PixelSize = 16, BlurRadius = 14, ReplacesUnderlay = false };
    private static BitmapSource RenderZoom(DrawingSurface surface, double zoom)
    {
        surface.SuppressSamplingOverlays(true);
        surface.Zoom = zoom;
        surface.LayoutTransform = new ScaleTransform(zoom, zoom);
        var host = new Border { Child = surface };
        var size = new Size(Math.Ceiling(surface.Width * zoom), Math.Ceiling(surface.Height * zoom));
        host.Measure(size);
        host.Arrange(new Rect(size));
        host.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);
        host.Child = null;
        return bitmap;
    }

    public static void Run(string root, Action<string, Action> check)
    {
        foreach (var tool in new[] { EditorTool.Image, EditorTool.Pixelate, EditorTool.Blur })
        foreach (byte alpha in new byte[] { 128, 255 })
            check($"{tool} leaves a uniform background seamless at alpha {alpha} when zoomed and transformed", () =>
            {
                var colour = Color.FromArgb(alpha, 167, 139, 250);
                var image = ImageOperations.Render(300, 220, dc => dc.DrawRectangle(
                    new SolidColorBrush(colour), null, new Rect(0, 0, 300, 220)));
                var reference = new DrawingSurface();
                reference.SetDocument(image);
                var actual = new DrawingSurface();
                actual.SetDocument(image);
                var area = new Int32Rect(71, 61, 143, 91);
                if (tool == EditorTool.Image)
                {
                    var input = actual.PrototypeInput(new Rect(area.X, area.Y, area.Width, area.Height));
                    actual.ApplyPrototypeChange(PrototypeService.Change(input, colour, null));
                }
                else actual.Add(Filter(tool, area));
                var rotation = Matrix.Identity;
                rotation.RotateAt(17, 142, 106);
                rotation.Translate(.35, .65);
                foreach (var transform in new[] { Matrix.Identity, new Matrix(1, 0, 0, 1, .35, .65), rotation })
                {
                    actual.UpdateSelected(layer => layer.Transform = AffineTransform.From(transform));
                    Equal(reference.RenderBitmap(), actual.RenderBitmap(), $"{tool} export at {transform}", 2);
                    foreach (double zoom in new[] { .73, 1.1, 1.25, 4.0 })
                        Equal(RenderZoom(reference, zoom), RenderZoom(actual, zoom), $"{tool} display at {zoom}x with {transform}", 2);
                }
            });
        check("Replacement masks preserve antialiasing of annotations outside the affected area", () =>
        {
            var source = ImageOperations.Render(300, 220, _ => { });
            var surface = new DrawingSurface();
            surface.SetDocument(source);
            surface.Add(new Annotation { Tool = EditorTool.Ellipse, X = 28, Y = 40, EndX = 83, EndY = 109,
                Thickness = 3, Color = "#FF192D43" });
            var expected = RenderZoom(surface, 1.1);
            surface.ApplyPrototypeChange(PrototypeService.Change(surface.PrototypeInput(new Rect(123, 51, 135, 117)), Colors.Transparent, null));
            Equal(expected, RenderZoom(surface, 1.1), "Replacement changed antialiasing outside the mask");
        });
        check("Existing pixelate and blur objects retain empty, translucent and opaque background alpha without a white fill or double blending", () =>
        {
            foreach (var tool in new[] { EditorTool.Pixelate, EditorTool.Blur }) foreach (byte alpha in new byte[] { 0, 80, 128, 255 })
            {
                var color = Color.FromArgb(alpha, 167, 139, 250); var source = ImageOperations.Render(240, 160, dc => dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, 240, 160)));
                var surface = new DrawingSurface(); surface.SetDocument(source); surface.Add(Filter(tool, new Int32Rect(20, 20, 180, 100)));
                var actual = surface.RenderBitmap(); Require(Alpha(actual, 80, 60) == alpha && Alpha(actual, 210, 130) == alpha, "Filter changed alpha " + alpha + ": " + tool);
                if (alpha == 0) Require(Pixels(actual).All(b => b == 0), "Empty canvas has an opaque filter rectangle");
                Require(ReferenceEquals(source, surface.Image) && !surface.Selected!.ReplacesUnderlay, "Fix requires modifying the saved effect or original image");
            }
        });
        check("Filters on transparent raster and editable content replace the original pixels, preserve clipboard/PNG/project alpha and undo cleanly", () =>
        {
            foreach (var tool in new[] { EditorTool.Pixelate, EditorTool.Blur })
            {
                var surface = Scene(); var before = surface.RenderBitmap(); var source = surface.Image; var area = new Int32Rect(30, 20, 280, 180);
                var expected = ImageOperations.Obscure(before, area, tool == EditorTool.Blur, tool == EditorTool.Blur ? 14 : 16); surface.Add(Filter(tool, area)); var result = surface.RenderBitmap();
                // Retained WPF composition may round one premultiplied channel level.
                Equal(expected, new CroppedBitmap(result, area), "Original sharp content bleeds through " + tool, 1);
                var bytes = Pixels(expected); Require(bytes.Where((_, i) => i % 4 == 3).Any(a => a == 0) && bytes.Where((_, i) => i % 4 == 3).Any(a => a > 0 && a < 255), "Source has no transparent and partially transparent details");
                Require(ReferenceEquals(source, surface.Image) && surface.Objects.Count == 3, "Filter flattened the editable source");
                var copied = surface.CopySelection(); Equal(expected, new CroppedBitmap(copied.Image, new Int32Rect(6, 6, area.Width, area.Height)), "Clipboard changed filter transparency", 1);
                string png = Path.Combine(root, "transparent-" + tool + ".png"); Storage.SaveImage(result, png); Equal(result, Storage.LoadImage(png), "PNG changed filter alpha", 1);
                string project = Path.Combine(root, "transparent-" + tool + ".shot"); ProjectFile.Save(project, surface.Snapshot()); var saved = ProjectFile.Load(project); var restored = new DrawingSurface(); restored.SetDocument(saved.Image, saved.Objects); Equal(result, restored.RenderBitmap(), "Project restored a white filter background", 2);
                surface.Undo(); Equal(before, surface.RenderBitmap(), "Filter undo lost the original"); surface.Redo(); Equal(result, surface.RenderBitmap(), "Filter redo changed alpha");
            }
        });
        check("Overlapping blur and pixelation process the lower filtered result once and keep objects above them visible", () =>
        {
            var surface = Scene(); var first = new Int32Rect(20, 10, 270, 170); surface.Add(Filter(EditorTool.Blur, first)); var beforeSecond = surface.RenderBitmap();
            var second = new Int32Rect(80, 50, 240, 180); var expected = ImageOperations.Obscure(beforeSecond, second, false, 16); surface.Add(Filter(EditorTool.Pixelate, second));
            Equal(expected, new CroppedBitmap(surface.RenderBitmap(), second), "Overlapping effects accumulated original alpha");
            surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = 120, Y = 80, EndX = 140, EndY = 100, Fill = "#FF00FF00", Color = "#FF00FF00", Thickness = 1 });
            var pixel = new byte[4]; surface.RenderBitmap().CopyPixels(new Int32Rect(130, 90, 1, 1), pixel, 4, 0); Require(pixel[1] == 255 && pixel[3] == 255, "Effect erased an upper object");
        });
        check("Moving a transformed transparent filter moves its replacement footprint and refreshes source alpha", () =>
        {
            foreach (var tool in new[] { EditorTool.Pixelate, EditorTool.Blur })
            {
                var surface = Scene(); var before = surface.RenderBitmap(); var filter = Filter(tool, new Int32Rect(80, 70, 120, 96)); filter.Transform = AffineTransform.From(new Matrix(1, 0, 0, 1, 25, 15)); surface.Add(filter);
                var area = new Int32Rect(105, 85, 120, 96); Equal(ImageOperations.Obscure(before, area, tool == EditorTool.Blur, tool == EditorTool.Blur ? 14 : 16), new CroppedBitmap(surface.RenderBitmap(), area), "Transformed filter sampled wrong alpha");
                var original = surface.RenderBitmap(); surface.MoveSelected(15, 8); area = new Int32Rect(120, 93, 120, 96); Equal(ImageOperations.Obscure(before, area, tool == EditorTool.Blur, tool == EditorTool.Blur ? 14 : 16), new CroppedBitmap(surface.RenderBitmap(), area), "Moved filter reused old alpha"); surface.Undo(); Equal(original, surface.RenderBitmap(), "Move undo changed transparency");
            }
        });
        check("The editor shows checkerboard inside transparent filter rectangles while intentional opaque block fills remain opaque", () =>
        {
            var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(ImageOperations.Render(600, 340, _ => { }), EditorTool.Select); var surface = (DrawingSurface)window.FindName("Surface");
                surface.Add(new Annotation { Tool = EditorTool.Pen, Color = "#FFA78BFA", Thickness = 8, Points = new() { new Point(50, 75), new Point(80, 45), new Point(180, 60), new Point(200, 30) } });
                surface.Add(new Annotation { Tool = EditorTool.Arrow, Color = "#FFA78BFA", Thickness = 9, X = 290, Y = 150, EndX = 480, EndY = 220, ArrowCurve = .4 });
                surface.Add(new Annotation { Tool = EditorTool.ProcessBlock, Color = "#FFA78BFA", Fill = "#FFFFFFFF", X = 360, Y = 30, EndX = 550, EndY = 110, Text = "Шаг процесса", FontSize = 18 });
                surface.Add(Filter(EditorTool.Blur, new Int32Rect(40, 20, 210, 100))); surface.Add(Filter(EditorTool.Pixelate, new Int32Rect(270, 130, 240, 120))); surface.Select(null);
                var rendered = surface.RenderBitmap(); Require(Alpha(rendered, 230, 105) == 0 && Alpha(rendered, 495, 235) == 0 && Alpha(rendered, 390, 55) == 255, "Filter introduced background or cleared the block fill");
                var content = (FrameworkElement)window.Content; content.Measure(new Size(1100, 800)); content.Arrange(new Rect(0, 0, 1100, 800)); content.UpdateLayout(); var preview = new RenderTargetBitmap(1100, 800, 96, 96, PixelFormats.Pbgra32); preview.Render(content); Storage.SaveImage(preview, Path.Combine(root, "transparent-filters-editor.png"));
            }
            finally { window.DisposeRenderPreview(); }
        });
    }
}
