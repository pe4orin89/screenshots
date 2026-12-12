using System.Runtime.InteropServices;
using SkiaSharp;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

internal static class Smoke
{
    private static void CheckShadows(string folder, Action<bool, string> require)
    {
        var mark = new Mark { Tool = Tool.Rectangle, X = 26, Y = 24, EndX = 94, EndY = 80, Thickness = 4, Color = "#FF202020" };
        var document = new Document { Width = 260, Height = 180, CanvasColor = null, Objects = { mark }, SelectedId = mark.Id };
        var bounds = mark.CanvasBounds();
        byte[] plain = RenderEngine.Png(document);
        var settings = new ShadowSettings { Enabled = true, Color = "#80FA3008", OffsetX = 44, OffsetY = 24, Blur = 0 };
        mark.Shadow = settings;
        using var hard = SKBitmap.Decode(RenderEngine.Png(document));
        var edge = hard.GetPixel(70, 60);
        require(edge.Alpha is >= 125 and <= 128 && edge.Red > 240 && edge.Green < 60 &&
            hard.GetPixel(84, 65).Alpha == 0 && mark.CanvasBounds() == bounds,
            $"shadow uses the hollow silhouette and colour without moving handles ({edge})");
        mark.Shadow = settings with { Spread = 6 };
        using var expanded = SKBitmap.Decode(RenderEngine.Png(document));
        mark.Shadow = settings with { Spread = 6, Blur = 8 };
        using var soft = SKBitmap.Decode(RenderEngine.Png(document));
        require(hard.GetPixel(65, 62).Alpha == 0 && expanded.GetPixel(65, 62).Alpha > 100 &&
            soft.GetPixel(60, 62).Alpha is > 0 and < 100, "shadow spread and blur adjust the mask independently");
        mark.Shadow = settings with { Color = "#00EEFFAA" };
        require(plain.SequenceEqual(RenderEngine.Png(document)), "zero opacity restores the original pixels");

        mark.Tool = Tool.Text;
        mark.Text = "Test";
        mark.TextOutline = true;
        mark.Angle = 22;
        mark.Shadow = settings with { Spread = 3, Blur = 4 };
        var path = Path.Combine(folder, "shadow.shot");
        ShotFile.Save(path, document, RenderEngine.Background(document));
        var reopened = ShotFile.Load(path, RenderEngine.ImageSize);
        var copies = document.CopySelection();
        using var preview = SKBitmap.Decode(RenderEngine.SelectionPreview(document, copies));
        require(reopened.Objects.Single().Shadow == mark.Shadow && copies.Single().Shadow == mark.Shadow &&
            RenderEngine.Png(document).SequenceEqual(RenderEngine.Png(reopened)) &&
            preview.Pixels.Any(pixel => pixel.Red > 230 && pixel.Green < 70 && pixel.Alpha > 60),
            "rotated outlined text keeps its shadow through editable copy, project reload and PNG export");

        var preferences = new Preferences();
        var style = preferences.CaptureStyle("Shadow", mark);
        preferences.SaveStyle(null, style);
        string settingsPath = Path.Combine(folder, "shadow-settings.json");
        preferences.Save(settingsPath);
        var saved = Preferences.Load(settingsPath).Styles.Single();
        preferences.UseStyle(saved);
        require(preferences.For(Tool.Text).Shadow == mark.Shadow && preferences.For(Tool.Rectangle).Shadow == null &&
            System.Text.Json.JsonSerializer.Deserialize<Mark>("{\"Tool\":7}")!.Shadow == null,
            "saved shadow settings are tool-specific and legacy objects have no shadow");
        foreach (var tool in Appearance.Tools.Where(ShadowSettings.Supports))
        {
            var sample = new Preferences().For(tool);
            sample.Shadow = settings with { Color = "#CCEF3A20", OffsetX = 42, OffsetY = 48, Spread = 24, Blur = 14 };
            using var pixels = SKBitmap.Decode(RenderEngine.StyleSample(sample, "Sample"));
            var backdrop = pixels.GetPixel(0, 0);
            require(pixels.Pixels.Any(pixel => pixel.Red > 220 && pixel.Red - pixel.Green > 35 && pixel.Green > pixel.Blue) &&
                Enumerable.Range(0, pixels.Width).All(x => pixels.GetPixel(x, pixels.Height - 1) == backdrop),
                $"the {tool} style preview shows the full shadow");
        }
    }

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
            Require(!Native.RegionAvailable(new ScreenRegion(0, 0, 1, 1)) &&
                !Native.RegionAvailable(new ScreenRegion(int.MaxValue, int.MaxValue, 20, 20)), "repeat capture rejects an invalid or disconnected area");
            var d = new Document { Width = 480, Height = 300, CanvasColor = null };
            using (var empty = SKBitmap.Decode(RenderEngine.Png(d))) Require(empty.GetPixel(0, 0).Alpha == 0, "transparent canvas export");
            CheckShadows(folder, Require);
            var largeText = new Mark { Tool = Tool.Text, Text = "Screenshots\nPreview", FontSize = 460, X = 127, Y = 245 };
            using (var preview = SKBitmap.Decode(RenderEngine.ReplacementSample(largeText, null)))
            {
                var pixels = preview.Pixels;
                var ink = Enumerable.Range(0, pixels.Length).Where(i => pixels[i].Alpha > 20).ToArray();
                int leftMargin = ink.Min(i => i % preview.Width), rightMargin = preview.Width - 1 - ink.Max(i => i % preview.Width);
                int top = ink.First() / preview.Width, bottom = preview.Height - 1 - ink.Last() / preview.Width;
                Require(Math.Min(leftMargin, rightMargin) >= 8 && Math.Min(top, bottom) >= 4 && Math.Abs(leftMargin - rightMargin) < 12 &&
                    Math.Abs(top - bottom) < 16 && largeText is { X: 127, Y: 245, FontSize: 460, Transform: null },
                    $"large multiline replacement preview fits without modifying its mark ({leftMargin}/{rightMargin}, {top}/{bottom})");
            }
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
            var first = new Mark { Tool = Tool.ProcessBlock, X = 40, Y = 100, EndX = 170, EndY = 200, Text = "Начать\nсъёмку", AutoFitText = true };
            var second = new Mark { Tool = Tool.ProcessBlock, X = 250, Y = 100, EndX = 400, EndY = 200, Text = "End" };
            d.Objects.InsertRange(0, new[] { new Mark { Tool = Tool.ProcessConnector, SourceBlockId = first.Id, TargetBlockId = second.Id }, first, second });
            var straight = new Document { Width = 320, Height = 180, CanvasColor = null };
            var blockA = new Mark { Tool = Tool.ProcessBlock, X = 10, Y = 45, EndX = 50, EndY = 105 };
            var blockB = new Mark { Tool = Tool.ProcessBlock, X = 260, Y = 45, EndX = 310, EndY = 105 };
            var connection = new Mark
            {
                Tool = Tool.ProcessConnector, SourceBlockId = blockA.Id, TargetBlockId = blockB.Id,
                Color = "#FF000000", Thickness = 25, ArrowCurve = 2, ArrowRoundness = 9
            };
            straight.Objects.AddRange(new[] { blockA, blockB, connection });
            foreach (int thickness in new[] { 2, 25, 80 })
            {
                connection.Thickness = thickness;
                using var rendered = SKBitmap.Decode(RenderEngine.Png(straight));
                int MeasureStroke(int x) => Enumerable.Range(0, rendered.Height).Count(y => rendered.GetPixel(x, y).Alpha > 125);
                Require(Math.Abs(MeasureStroke(95) - thickness) <= 1 && Math.Abs(MeasureStroke(125) - thickness) <= 1,
                    $"process connection has a uniform {thickness}px stroke independent of arrow styling");
            }
            var number = new Mark
            {
                Tool = Tool.Step, X = 74, Y = 64, Number = 17, FontSize = 44,
                Color = "#FFFFFFFF", Fill = "#FFB64157", StepColorsSeparated = true,
                TextOutlineColor = "#FF302191", TextOutlineWidth = 7
            };
            var numberSample = new Document { Width = 150, Height = 130, CanvasColor = null, Objects = { number } };
            byte[] withoutOutline = RenderEngine.Png(numberSample);
            number.TextOutline = true;
            using (var outlined = SKBitmap.Decode(RenderEngine.Png(numberSample)))
            using (var plain = SKBitmap.Decode(withoutOutline))
            {
                var outline = RenderEngine.Color(number.TextOutlineColor);
                bool digitOutlined = Enumerable.Range(60, 29).Any(x => Enumerable.Range(53, 23).Any(y => outlined.GetPixel(x, y) == outline));
                Require(digitOutlined && !plain.Pixels.Contains(outline) && outlined.GetPixel(101, 64) == outline &&
                    outlined.GetPixel(74, 83) == plain.GetPixel(74, 83) && outlined.GetPixel(108, 64).Alpha == 0,
                    "step outline covers the digit and the circle rim without increasing the circle's bounds");
            }
            byte[] all = RenderEngine.Png(d); Require(RenderEngine.ImageSize(all) == (480, 300), "all annotation tools render");
            Require(RenderEngine.ImageSize(RenderEngine.Crop(d, new(10, 20, 100, 80))) == (100, 80), "crop dimensions");
            using (var jpeg = SKBitmap.Decode(RenderEngine.Jpeg(new Document { Width = 30, Height = 30, CanvasColor = null }))) Require(jpeg.GetPixel(0, 0).Red > 245, "JPEG transparency flattens to white");
            string path = Path.Combine(folder, "document.shot"); ShotFile.Save(path, d, RenderEngine.Background(d)); var restored = ShotFile.Load(path, RenderEngine.ImageSize);
            Require(restored.Objects.Single(mark => mark.Id == first.Id).AutoFitText && RenderEngine.Png(restored).SequenceEqual(all),
                "rendered .shot round-trip preserves process text auto-fit");
            var background = new Document { Width = 30, Height = 30, CanvasColor = "#FF00FF00" };
            using (var raw = SKBitmap.Decode(RenderEngine.Background(background))) Require(raw.GetPixel(0, 0).Alpha == 0, "project background remains editable");
            var sampleImage = new Document { Width = 460, Height = 150, CanvasColor = "#FFF0E5D0" };
            sampleImage.Objects.Add(new Mark { Tool = Tool.Text, Text = "ORIGINAL", X = 50, Y = 25, FontSize = 48, Color = "#FF161616" });
            var screenshot = new Document { Width = 460, Height = 150, ImagePng = RenderEngine.Png(sampleImage) };
            var sample = RenderEngine.SampleText(screenshot, new Box(40, 20, 350, 80));
            Require(RenderEngine.Color(sample.Background) == RenderEngine.Color("#FFF0E5D0") &&
                RenderEngine.Color(sample.Ink).Red < 45 && PlatformServices.Ocr(sample.Png, "eng").GetAwaiter().GetResult().Contains("ORIGINAL"),
                "text replacement samples the screenshot and recognises its region offline");
            var recognized = PlatformServices.OcrSelection(sample.Png, "eng").GetAwaiter().GetResult();
            Require(recognized.Text.Contains("ORIGINAL") && recognized.Bounds is { Width: > 80, Height: > 15 },
                $"offline OCR returns the original lettering and its bounds ({recognized})");
            var matches = RenderEngine.MatchFonts(sample, recognized, ["Menlo", "Helvetica", "Times New Roman"]);
            Require(matches.Length == 3 && matches[0].Family == "Helvetica" && matches[0].Size is > 40 and < 60,
                $"glyph matching identifies a similar installed font ({string.Join(", ", matches.Select(match => $"{match} {match.Score:0.000}"))})");

            string left = Path.Combine(folder, "left.png"), right = Path.Combine(folder, "right.png");
            File.WriteAllBytes(left, RenderEngine.Png(new Document { Width = 40, Height = 20, CanvasColor = "#FFB64157" }));
            File.WriteAllBytes(right, RenderEngine.Png(new Document { Width = 30, Height = 50, CanvasColor = "#FF537BBA" }));
            var inputs = new[] { new RenderEngine.StitchInput(left, "One"), new RenderEngine.StitchInput(right, "Two") };
            var horizontal = RenderEngine.Stitch(inputs, true, 5);
            var vertical = RenderEngine.Stitch(inputs.Reverse().ToArray(), false, 5);
            using (var h = SKBitmap.Decode(horizontal.Png))
            using (var v = SKBitmap.Decode(vertical.Png))
                Require(horizontal is { Width: 75, Height: 84 } && vertical is { Width: 40, Height: 143 } &&
                    h.GetPixel(42, 0) == SKColors.White && h.GetPixel(48, 8) == RenderEngine.Color("#FF537BBA") &&
                    v.GetPixel(8, 4) == RenderEngine.Color("#FF537BBA") && v.GetPixel(4, 96) == RenderEngine.Color("#FFB64157"),
                    "horizontal and vertical stitching preserve order, spacing and caption rows");

            screenshot.Remember();
            var replacement = new Mark { Tool = Tool.Text, Text = "NEW", X = 50, Y = 25, FontSize = 48, Color = "#FF161616" };
            screenshot.Objects.Add(RenderEngine.ReplacementPatch(sample.Area, sample.Background));
            screenshot.Objects.Add(replacement);
            var sharp = RenderEngine.Png(screenshot);
            replacement.TextBlurRadius = 2;
            Require(!sharp.SequenceEqual(RenderEngine.Png(screenshot)), "editable replacement visibly softens");
            using (var output = SKBitmap.Decode(RenderEngine.Png(screenshot)))
                Require(output.GetPixel(310, 61) == RenderEngine.Color(sample.Background), "background patch covers original text");
            RenderEngine.ResizeCanvas(screenshot, 500, 175, 20, 10, null);
            using (var output = SKBitmap.Decode(RenderEngine.Png(screenshot)))
                Require(output.Width == 500 && output.Height == 175 && output.GetPixel(0, 0).Alpha == 0 &&
                    output.GetPixel(21, 11) == RenderEngine.Color(sample.Background) && replacement.X == 70 && replacement.Y == 35,
                    "expanding the canvas preserves image pixels and shifts editable layers");
            screenshot.Undo();
            Require(screenshot.Width == 460 && screenshot.Objects.Count == 2 && screenshot.Objects[1].TextBlurRadius == 2, "canvas resize is undoable");
            screenshot.Undo();
            Require(screenshot.Objects.Count == 0 && screenshot.ImagePng!.SequenceEqual(RenderEngine.Png(sampleImage)), "text replacement is undoable");
            byte[] blue = RenderEngine.Png(new Document { Width = 200, Height = 120, CanvasColor = "#FF2B5F9A" });
            byte[] coral = RenderEngine.Png(new Document { Width = 80, Height = 100, CanvasColor = "#FFE57270" });
            using (var desktop = SKBitmap.Decode(RenderEngine.ComposeDisplays([
                (new ScreenRegion(-100, 0, 100, 60), blue),
                (new ScreenRegion(0, -10, 80, 100), coral)])))
                Require(desktop.Width == 360 && desktop.Height == 200 && desktop.GetPixel(2, 2).Alpha == 0 &&
                    desktop.GetPixel(10, 30) == RenderEngine.Color("#FF2B5F9A") &&
                    desktop.GetPixel(250, 10) == RenderEngine.Color("#FFE57270"),
                    "mixed-DPI display composition preserves arrangement and gaps");
            Require(Native.Displays(false).Any(display => display.Width > 0 && display.Height > 0) &&
                Native.Displays(true).Length == 1, "AppKit lists displays and identifies the one under the pointer");

            foreach (var (language, sentence, word) in new[]
            {
                ("eng", "The quick brown fox jumps over the lazy dog.", "brown"),
                ("rus", "Привет мир! Проверка русского текста.", "русского"),
                ("spa", "Español: mañana, corazón, información.", "corazón"),
                ("fra", "Français : été, élève, fenêtre, cœur.", "fenêtre"),
                ("deu", "Deutsch: Grüße, Straße, schön, Größe.", "Straße")
            })
            {
                using var surface = SKSurface.Create(new SKImageInfo(1200, 180));
                surface.Canvas.Clear(SKColors.White);
                using var font = new SKPaint
                {
                    Typeface = SKTypeface.FromFamilyName("Helvetica"), TextSize = 43,
                    Color = SKColors.Black, IsAntialias = true
                };
                surface.Canvas.DrawText(sentence, 35, 105, font);
                using var image = surface.Snapshot();
                using var data = image.Encode(SKEncodedImageFormat.Png, 100);
                byte[] png = data.ToArray();
                var text = PlatformServices.Ocr(png, language).GetAwaiter().GetResult();
                var selection = PlatformServices.OcrSelection(png, language).GetAwaiter().GetResult();
                Require(text.Contains(word, StringComparison.OrdinalIgnoreCase) &&
                    selection.Text.Contains(word, StringComparison.OrdinalIgnoreCase) && selection.Bounds is { Width: > 0, Height: > 0 },
                    "bundled OCR reads " + language + " text and returns selection bounds");
            }
            Console.WriteLine($"{passed} macOS rendering/native/OCR checks passed. Interactive capture, clipboard and UI still require manual testing."); return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally { Directory.Delete(folder, true); }
    }
}
