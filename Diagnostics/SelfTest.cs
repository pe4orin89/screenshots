using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class SelfTest
{
    private sealed class UnavailableCheck : Exception { public UnavailableCheck(string reason) : base(reason) { } }
    public static int Run(string root)
    {
        L.Apply("ru");
        ThemeService.Apply("blue");
        Directory.CreateDirectory(root);
        var checks = new List<object>(); int failures = 0, skipped = 0;
        void Check(string name, Action action)
        {
            try { action(); checks.Add(new { name, passed = true, error = "" }); }
            catch (UnavailableCheck ex) { skipped++; checks.Add(new { name, passed = (bool?)null, skipped = true, error = ex.Message }); }
            catch (Exception ex) { failures++; checks.Add(new { name, passed = false, error = ex.ToString() }); }
        }
        void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
        var sample = MakeSample(640, 420);
        var surface = new DrawingSurface(); surface.SetDocument(sample);
        Check("PNG and JPEG export, format signatures and dimensions", () =>
        {
            foreach (string extension in new[] { "png", "jpg" })
            {
                string file = Path.Combine(root, "export." + extension); Storage.SaveImage(sample, file);
                byte[] bytes = File.ReadAllBytes(file);
                Assert(extension == "png" ? bytes[0] == 137 && bytes[1] == 80 : bytes[0] == 255 && bytes[1] == 216, "Wrong file signature");
                var read = Storage.LoadImage(file); Assert(read.PixelWidth == 640 && read.PixelHeight == 420, "Dimensions changed");
            }
        });
        Check("Editable objects, duplicate, undo and redo", () =>
        {
            surface.Add(new Annotation { Tool = EditorTool.Text, X = 40, Y = 32, Text = "Редактируемый текст\nВторая строка", FontSize = 28, FontFamily = "Segoe UI", TextOutline = true });
            surface.Add(new Annotation { Tool = EditorTool.Arrow, X = 60, Y = 180, EndX = 300, EndY = 260, Thickness = 6 });
            surface.DuplicateSelected(); Assert(surface.Objects.Count == 3, "Duplicate failed");
            surface.Undo(); Assert(surface.Objects.Count == 2, "Undo failed");
            surface.Redo(); Assert(surface.Objects.Count == 3, "Redo failed");
            Storage.SaveImage(surface.RenderBitmap(), Path.Combine(root, "annotations.png"));
        });
        Check("Crop and resize preserve editable text; rotation and undo", () =>
        {
            surface.Crop(new Rect(20, 10, 500, 350)); Assert(surface.Image!.PixelWidth == 500, "Crop failed");
            Assert(surface.Objects[0].X == 20 && surface.Objects[0].Y == 22, "Crop object offset failed");
            surface.ResizeImage(1000, 700); Assert(surface.Objects[0].FontSize == 56, "Font scaling failed");
            surface.Rotate(); Assert(surface.Image.PixelWidth == 700 && surface.Image.PixelHeight == 1000, "Rotation dimensions failed");
            Assert(surface.Objects[0].Tool == EditorTool.Text && surface.Objects[0].Angle == 90, "Text lost editability");
            surface.Undo(); Assert(surface.Image.PixelWidth == 1000 && surface.Objects[0].Angle == 0, "Rotation undo failed");
        });
        Check("Project round trip preserves objects and PNG", () =>
        {
            string path = Path.Combine(root, "roundtrip.shot"); ProjectFile.Save(path, surface.Snapshot()); var restored = ProjectFile.Load(path);
            Assert(restored.Image.PixelWidth == surface.Image!.PixelWidth && restored.Objects.Count == surface.Objects.Count, "Project mismatch");
            Assert(restored.Objects[0].Text == surface.Objects[0].Text && restored.Objects[0].FontSize == 56, "Text properties lost");
        });
        Check("Project saves leave existing temporary files alone and keep the last committed version when a save fails", () =>
        {
            string directory = Path.Combine(root, "project-save-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "work.shot"), existingTemp = path + ".tmp";
            File.WriteAllText(existingTemp, "Existing file");
            ProjectFile.Save(path, new DocumentSnapshot { Image = sample });

            using (File.OpenRead(path))
            {
                bool blocked = false;
                try { ProjectFile.Save(path, surface.Snapshot()); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { blocked = true; }
                Assert(blocked, "A locked project was replaced");
            }
            Assert(File.ReadAllText(existingTemp) == "Existing file" && Directory.GetFiles(directory).Length == 2,
                "Project save deleted an existing file or left a staged archive after failure");
            var committed = ProjectFile.Load(path);
            Assert(committed.Objects.Count == 0 && committed.Image.PixelWidth == sample.PixelWidth, "A failed save damaged the prior project");
        });
        Check("Draft recovery, settings and cache isolation", () =>
        {
            var store = new Storage(Path.Combine(root, "storage"));
            store.SaveDraft(surface.Image!, surface.Objects); store.AddHistory(sample, 3); store.SaveSettings(new AppSettings { JpegQuality = 89 });
            int historyCount = store.History().Count;
            File.WriteAllText(Path.Combine(store.CacheDirectory, "temporary.txt"), "temporary"); store.ClearCache();
            Assert(store.CacheBytes == 0 && store.History().Count == historyCount && store.LoadDraft()!.Objects.Count == 3, "Cache cleanup deleted persistent data");
            Assert(store.LoadSettings().JpegQuality == 89, "Settings lost");
            store.SaveDraft(sample, Array.Empty<Annotation>()); Assert(Directory.GetFiles(store.DraftDirectory, "image-*.png").Length == 1, "Old draft images leaked");
        });
        Check("All rendering tools, including exported redaction", () =>
        {
            var all = new DrawingSurface(); all.SetDocument(sample);
            int index = 0;
            foreach (EditorTool tool in Enum.GetValues<EditorTool>().Except(new[] { EditorTool.Select, EditorTool.Crop, EditorTool.Eyedropper, EditorTool.RemoveStrip, EditorTool.RegionSelect, EditorTool.Image, EditorTool.ProcessConnector, EditorTool.CanvasResize }))
            {
                double x = 15 + index % 4 * 155, y = 15 + index / 4 * 120;
                all.Add(new Annotation { Tool = tool, X = x, Y = y, EndX = x + 110, EndY = y + 70, Text = "Текст", FontSize = 21, Points = new() { new Point(x, y + 40), new Point(x + 40, y + 10), new Point(x + 100, y + 60) } }); index++;
            }
            Storage.SaveImage(all.RenderBitmap(), Path.Combine(root, "all-tools.png"));
            var opaque = ImageOperations.Obscure(sample, new Int32Rect(0, 0, 180, 80), false); byte[] pixel = new byte[4]; opaque.CopyPixels(new Int32Rect(40, 20, 1, 1), pixel, 4, 0); Assert(pixel[3] == 255, "Redaction is transparent");
        });

        Check("Captions, strip removal and hotkey validation", () =>
        {
            var combined = ImageOperations.Combine(new[] { sample, sample }, new[] { "Первый", "Второй" }, false, 12); Assert(combined.PixelHeight == 920, "Caption layout failed");
            var stripped = ImageOperations.RemoveStrip(sample, new Rect(0, 100, 640, 50)); Assert(stripped.PixelHeight == 370, "Strip removal failed");
            Assert(HotkeyService.TryParse("Ctrl+Alt+S", out uint modifiers, out uint key) && modifiers == 3 && key == 83, "Hotkey parsing failed");
            Assert(!HotkeyService.TryParse("F12", out _, out _) && !HotkeyService.TryParse("bad+S", out _, out _), "Reserved or invalid hotkeys accepted");
        });
        Check("Executable and tray icon", () => AppIcon.Save(Path.Combine(root, "App.ico")));
        Check("Native hotkey conflict detection and release", () =>
        {
            using var firstSource = new HwndSource(new HwndSourceParameters("Screenshots check A") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
            using var secondSource = new HwndSource(new HwndSourceParameters("Screenshots check B") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
            using var first = new HotkeyService(firstSource.Handle); using var second = new HotkeyService(secondSource.Handle);
            string? available = null;
            for (int key = 13; key <= 24; key++)
            {
                string candidate = "Ctrl+Alt+Shift+F" + key;
                first.Register(new Dictionary<string, string> { ["region"] = candidate });
                if (first.Statuses[0].Registered) { available = candidate; break; }
            }
            if (available == null) throw new UnavailableCheck("Interactive hotkey registration unavailable in this execution host: " + first.Statuses[0].Message);
            var binding = new Dictionary<string, string> { ["region"] = available! };
            second.Register(binding); Assert(!second.Statuses[0].Registered, "Conflict was reported as success");
            first.Register(new()); second.Register(binding); Assert(second.Statuses[0].Registered, "Released hotkey could not be acquired");
        });
        PaletteAndStartupChecks.Run(root, Check);
        OcrPackageChecks.Run(root, Check);
        OcrLanguageChecks.Run(root, Check);
        {
            Check("Bundled Russian and English OCR, cache cleanup", () =>
            {
                var demo = ImageOperations.Render(900, 300, dc =>
                {
                    dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 900, 300));
                    dc.DrawText(new FormattedText("HELLO SCREENSHOT", System.Globalization.CultureInfo.GetCultureInfo("en-US"), FlowDirection.LeftToRight, new Typeface("Segoe UI"), 38, Brushes.Black, 1), new Point(40, 45));
                    dc.DrawText(new FormattedText("Привет, скриншоты!", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"), FlowDirection.LeftToRight, new Typeface("Segoe UI"), 38, Brushes.Black, 1), new Point(40, 120));
                });
                Storage.SaveImage(demo, Path.Combine(root, "ocr-sample.png"));
                string cache = Path.Combine(root, "ocr-cache"); Directory.CreateDirectory(cache);
                string result = OcrService.RecognizeAsync(demo, cache).GetAwaiter().GetResult();
                File.WriteAllText(Path.Combine(root, "ocr-result.txt"), result);
                Assert(result.Contains("HELLO", StringComparison.OrdinalIgnoreCase) && result.Contains("скриншоты", StringComparison.OrdinalIgnoreCase), "Unexpected OCR result: " + result);
                Assert(!Directory.EnumerateFiles(cache).Any(), "OCR temporary files were left behind");
            });
        }
        WorkspaceChecks.Run(root, Check);
        AppearanceChecks.Run(root, Check);
        InteractionChecks.Run(root, Check);
        CompactLayoutChecks.Run(root, Check);
        RevisionSixChecks.Run(root, Check);
        DropdownChecks.Run(root, Check);
        EditingChecks.Run(root, Check);
        TabCreationChecks.Run(root, Check);
        DataLocationChecks.Run(root, Check);
        SketchChecks.Run(root, Check);
        TextReentryChecks.Run(root, Check);
        ColorPickerChecks.Run(root, Check);
        RevisionNineChecks.Run(root, Check);
        RevisionTenChecks.Run(root, Check);
        PrototypeAndWindowChecks.Run(root, Check);
        ColorSamplingAndSoftTextChecks.Run(root, Check);
        HelpAndEffectStrengthChecks.Run(root, Check);
        TransparencyAndOutlineChecks.Run(root, Check);
        ShadowChecks.Run(root, Check);
        TransparentReplacementChecks.Run(root, Check);
        TransparentFilterChecks.Run(root, Check);
        TextStyleChecks.Run(root, Check);
        StyleLifecycleChecks.Run(root, Check);
        PointerGestureChecks.Run(root, Check);
        ToolDefaultChecks.Run(root, Check);
        DrawingSettingsChecks.Run(root, Check);
        StepColourChecks.Run(root, Check);
        StartupLanguageChecks.Run(root, Check);
        ClipboardContextChecks.Run(root, Check);
        File.WriteAllText(Path.Combine(root, "checks.json"), JsonSerializer.Serialize(new
        {
            passed = checks.Count - failures - skipped, skipped, failed = failures, dataDirectory = Path.GetFullPath(root),
            runtime = new
            {
                version = Environment.Version.ToString(),
                directory = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(),
                architecture = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString()
            },
            ocr = new { engine = OcrService.EnginePath, languageDirectory = OcrService.LanguageDirectory, languages = OcrService.SupportedLanguages, bundled = OcrService.FindTesseract() == OcrService.EnginePath },
            checks
        }, new JsonSerializerOptions { WriteIndented = true }));
        return failures == 0 ? 0 : 1;
    }
    internal static BitmapSource RenderImage(ImageSource source)
    {
        if (source is BitmapSource bitmap) return bitmap;
        int width = (int)Math.Ceiling(source.Width), height = (int)Math.Ceiling(source.Height);
        return ImageOperations.Render(width, height, dc => dc.DrawImage(source, new Rect(0, 0, width, height)));
    }
    public static BitmapSource MakeSample(int width, int height)
    {
        byte[] pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            int i = (y * width + x) * 4; pixels[i] = (byte)((x * 13 + y * 7) % 256); pixels[i + 1] = (byte)((x * 3 + y * 19) % 256); pixels[i + 2] = (byte)((x * 17 + y * 11) % 256); pixels[i + 3] = 255;
        }
        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4); image.Freeze(); return image;
    }
}
