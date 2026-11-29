using System.Runtime.InteropServices;
using SkiaSharp;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

internal static class Smoke
{
    internal static int Run()
    {
        int passed = 0;
        void Require(bool condition, string name) { if (!condition) throw new InvalidOperationException(name); passed++; Console.WriteLine("PASS " + name); }
        string folder = Path.Combine(Path.GetTempPath(), "screenshots-mac-check-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            Require(RuntimeInformation.ProcessArchitecture == Architecture.Arm64 && OperatingSystem.IsMacOS(), "native Apple Silicon process");
            Require(Native.PreferredLanguage().Length > 0, "AppKit bridge loads");
            var d = new Document { Width = 480, Height = 300, CanvasColor = null };
            using (var empty = SKBitmap.Decode(RenderEngine.Png(d))) Require(empty.GetPixel(0, 0).Alpha == 0, "transparent canvas export");
            d.Objects.Add(new Mark { Tool = Tool.Rectangle, X = 60, Y = 50, EndX = 150, EndY = 150, Fill = "#FFAA44EE", Color = "#FFAA44EE" });
            foreach (Tool effect in new[] { Tool.Blur, Tool.Pixelate, Tool.Magnify })
            {
                var test = new Document { Width = d.Width, Height = d.Height, CanvasColor = null, Objects = d.Objects.Select(m => m.Clone()).ToList() };
                test.Objects.Add(new Mark { Tool = effect, X = 20, Y = 20, EndX = 210, EndY = 210 });
                using var bitmap = SKBitmap.Decode(RenderEngine.Png(test)); int clear = effect == Tool.Magnify ? 200 : 20; Require(bitmap.GetPixel(clear, clear).Alpha < 30 && bitmap.GetPixel(100, 100).Alpha > 100, effect + " preserves transparency and content");
            }
            foreach (Tool tool in new[] { Tool.Arrow, Tool.Line, Tool.Rectangle, Tool.Ellipse, Tool.Pen, Tool.Highlight, Tool.Text, Tool.Step, Tool.Spotlight, Tool.ProcessBlock })
            {
                var mark = new Preferences().For(tool); mark.X = 10; mark.Y = 10; mark.EndX = 240; mark.EndY = 160; mark.Text = "Hello\nWorld"; mark.Points = new() { new(10, 10), new(50, 80), new(150, 20) }; d.Objects.Add(mark);
            }
            var first = new Mark { Tool = Tool.ProcessBlock, X = 40, Y = 100, EndX = 170, EndY = 200, Text = "Start" };
            var second = new Mark { Tool = Tool.ProcessBlock, X = 250, Y = 100, EndX = 400, EndY = 200, Text = "End" };
            d.Objects.InsertRange(0, new[] { new Mark { Tool = Tool.ProcessConnector, SourceBlockId = first.Id, TargetBlockId = second.Id }, first, second });
            byte[] all = RenderEngine.Png(d); Require(RenderEngine.ImageSize(all) == (480, 300), "all annotation tools render");
            Require(RenderEngine.ImageSize(RenderEngine.Crop(d, new(10, 20, 100, 80))) == (100, 80), "crop dimensions");
            using (var jpeg = SKBitmap.Decode(RenderEngine.Jpeg(new Document { Width = 30, Height = 30, CanvasColor = null }))) Require(jpeg.GetPixel(0, 0).Red > 245, "JPEG transparency flattens to white");
            string path = Path.Combine(folder, "document.shot"); ShotFile.Save(path, d, RenderEngine.Background(d)); var restored = ShotFile.Load(path, RenderEngine.ImageSize);
            Require(RenderEngine.Png(restored).SequenceEqual(all), "rendered .shot round-trip");
            var background = new Document { Width = 30, Height = 30, CanvasColor = "#FF00FF00" };
            using (var raw = SKBitmap.Decode(RenderEngine.Background(background))) Require(raw.GetPixel(0, 0).Alpha == 0, "project background remains editable");
            using var surface = SKSurface.Create(new SKImageInfo(1100, 180)); surface.Canvas.Clear(SKColors.White);
            using (var font = new SKPaint { Typeface = SKTypeface.FromFamilyName("Helvetica", SKFontStyle.Bold), TextSize = 56, Color = SKColors.Black, IsAntialias = true }) surface.Canvas.DrawText("Screenshots offline OCR 12345", 30, 100, font);
            using var image = surface.Snapshot(); using var data = image.Encode(SKEncodedImageFormat.Png, 100); byte[] sample = data.ToArray();
            foreach (string language in new[] { "eng", "rus", "spa", "fra", "deu" })
            {
                string text = PlatformServices.Ocr(sample, language).GetAwaiter().GetResult(); Require(text.Contains("12345"), "bundled OCR " + language);
            }
            Console.WriteLine($"{passed} macOS rendering/native/OCR checks passed. Interactive capture, clipboard and UI still require manual testing."); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { Directory.Delete(folder, true); }
    }
}
