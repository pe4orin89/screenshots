using System;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class WorkspaceChecks
{
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Tabs retain independent documents, selections and undo/redo", () =>
        {
            var workspace = new ScreenshotWorkspace(); var editor = new DrawingSurface();
            editor.SetDocument(SelfTest.MakeSample(320, 200));
            editor.Add(new Annotation { Tool = EditorTool.Text, Text = "First tab", X = 20, Y = 20 });
            var first = workspace.Add(editor.ExportSession(), "First");
            editor.SetDocument(SelfTest.MakeSample(500, 300));
            editor.Add(new Annotation { Tool = EditorTool.Step, X = 100, Y = 100, Number = 12 });
            var second = workspace.Add(editor.ExportSession(), "Second");
            workspace.Activate(first.Id); editor.RestoreSession(first.State);
            Require(editor.Image!.PixelWidth == 320 && editor.Selected?.Text == "First tab", "First tab state was overwritten");
            editor.Undo(); Require(editor.Objects.Count == 0 && editor.CanRedo, "First tab undo missing"); first.State = editor.ExportSession();
            workspace.Activate(second.Id); editor.RestoreSession(second.State);
            Require(editor.Image!.PixelWidth == 500 && editor.Objects.Single().Number == 12, "Second tab state was overwritten");
            editor.Undo(); editor.Redo(); Require(editor.Objects.Single().Number == 12, "Second tab redo crossed documents");
            second.State = editor.ExportSession(); workspace.Activate(first.Id); editor.RestoreSession(first.State); editor.Redo();
            Require(editor.Objects.Single().Text == "First tab", "Redo restored another tab's object");
        });
        check("Workspace restart preserves active tab, editable curves, view and export paths", () =>
        {
            string directory = Path.Combine(root, "workspace-roundtrip-" + Guid.NewGuid().ToString("N")[..8]);
            var storage = new Storage(directory); var workspace = MakeWorkspace();
            var active = workspace.Active!; active.Fit = false; active.Zoom = 0.75; active.ViewCenter = new Point(245, 173);
            storage.Workspace.Save(workspace.Tabs, active.Id);
            var files = Directory.GetFiles(Path.Combine(directory, "workspace"), "tab-*.png").Order().ToArray();
            storage.Workspace.Save(workspace.Tabs, active.Id);
            Require(files.SequenceEqual(Directory.GetFiles(Path.Combine(directory, "workspace"), "tab-*.png").Order()), "Unchanged base images were encoded again");
            string exported = Path.Combine(directory, "saved.png"); Storage.SaveImage(active.State.Document!.Image, exported);
            active.SavedPath = exported; active.IsDirty = false; storage.Workspace.Save(workspace.Tabs, active.Id);
            File.WriteAllText(Path.Combine(storage.CacheDirectory, "temporary.txt"), "cache"); storage.ClearCache();
            var restored = new Storage(directory).Workspace.Load();
            Require(restored.Tabs.Count == 2 && restored.ActiveId == active.Id, "Tabs or active selection were lost on restart");
            var tab = restored.Tabs.Single(t => t.Id == active.Id);
            Require(tab.SavedPath == exported && !tab.IsDirty && !tab.Fit && tab.Zoom == 0.75 && tab.ViewCenter == new Point(245, 173), "Export closed the tab or lost its view");
            var arrow = tab.State.Document!.Objects.Single();
            Require(arrow.ArrowControl1 == new Point(100, 20) && arrow.ArrowControl2 == new Point(230, 190), "Curve controls did not survive restart");
            var editor = new DrawingSurface(); editor.RestoreSession(tab.State); editor.Select(editor.Objects[0]); editor.MoveSelected(5, 9);
            Require(editor.Objects[0].ArrowControl1 == new Point(105, 29), "Restored arrow is no longer editable");
        });
        check("Closed and cleared tabs stay closed even when a legacy draft exists", () =>
        {
            var storage = new Storage(Path.Combine(root, "workspace-clear-" + Guid.NewGuid().ToString("N")[..8]));
            var workspace = MakeWorkspace(); storage.SaveDraft(workspace.Active!.State.Document!.Image, workspace.Active.State.Document.Objects);
            workspace.Close(workspace.Tabs[0].Id); storage.Workspace.Save(workspace.Tabs, workspace.Active?.Id);
            Require(storage.Workspace.Load().Tabs.Count == 1, "Closed tab returned");
            workspace.Clear(); storage.Workspace.Save(workspace.Tabs, null);
            Require(storage.HasDraft && storage.Workspace.HasState && storage.Workspace.Load().Tabs.Count == 0, "Cleared workspace fell back to an old draft");
        });
        check("Workspace recovers its previous committed manifest after corruption", () =>
        {
            string directory = Path.Combine(root, "workspace-recovery-" + Guid.NewGuid().ToString("N")[..8]);
            var storage = new Storage(directory); var workspace = MakeWorkspace();
            storage.Workspace.Save(workspace.Tabs, workspace.Active!.Id);
            workspace.Active.Title = "Changed after backup"; storage.Workspace.Save(workspace.Tabs, workspace.Active.Id);
            File.WriteAllText(Path.Combine(directory, "workspace", "tabs.json"), "{interrupted");
            var restored = new Storage(directory).Workspace.Load();
            Require(restored.Tabs.Count == 2 && restored.Warnings.Count == 1 && restored.Tabs.All(t => t.Title != "Changed after backup"), "Recovery copy did not restore the previous workspace");
        });
        check("A missing workspace entry does not prevent recovering and resaving the other tabs", () =>
        {
            string directory = Path.Combine(root, "workspace-partial-" + Guid.NewGuid().ToString("N"));
            var storage = new Storage(directory);
            var workspace = MakeWorkspace();
            storage.Workspace.Save(workspace.Tabs, workspace.Active!.Id);
            string path = Path.Combine(directory, "workspace", "tabs.json");
            var damaged = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
            damaged["Tabs"]!.AsArray().Insert(0, null);
            File.WriteAllText(path, damaged.ToJsonString());

            var recoveredStore = new Storage(directory).Workspace;
            var recovered = recoveredStore.Load();
            Require(recovered.Tabs.Count == 2 && recovered.Warnings.Count == 1 && recovered.ActiveId == workspace.Active.Id,
                "An empty entry blocked valid tabs from reopening");
            recoveredStore.Save(recovered.Tabs, recovered.ActiveId);
            Require(new Storage(directory).Workspace.Load().Tabs.Count == 2, "Resaving the recovered tabs lost a document");
        });
        check("Opening a history snapshot creates a working copy and Ctrl+S uses a separate destination", () =>
        {
            string path = Path.Combine(App.Store.HistoryDirectory, $"snapshot-{Guid.NewGuid():N}.png");
            Storage.SaveImage(SelfTest.MakeSample(180, 110), path);
            var window = new MainWindow(true, true);
            try
            {
                window.OpenHistoryCopy(path);
                var tab = window.HostedTabs.Single();
                Require(tab.SavedPath == null && window.DirectSavePath() == null, "The working copy would overwrite its history entry");
                tab.SavedPath = path;
                Require(window.DirectSavePath() == null, "A tab restored from an old workspace can overwrite its history entry");
                string destination = Path.Combine(root, "history-copy.png");
                Storage.SaveImage(tab.State.Document!.Image, destination);
                tab.SavedPath = destination;
                Require(window.DirectSavePath() == destination && File.Exists(path), "A regular export path was not retained");
            }
            finally { window.DisposeRenderPreview(); }
        });
        check("Step numbers remain visually centred at several sizes and digit counts", () => CheckNumbers(root));
        check("Curved arrows have editable bends and a tapered tail", () => CheckArrows(root));
        check("Portable data stays at the same location across application versions", () =>
        {
            string directory = Path.Combine(root, "portable-" + Guid.NewGuid().ToString("N")[..8]);
            string first = Path.Combine(directory, "dist", "0.2.0"), second = Path.Combine(directory, "dist", "0.3.0");
            Directory.CreateDirectory(first); Directory.CreateDirectory(second);
            File.WriteAllText(Path.Combine(directory, "Screenshots.portable.json"), "{\"dataDirectory\":\"data\"}");
            Require(DataLocation.Resolve(first, Array.Empty<string>()) == DataLocation.Resolve(second, Array.Empty<string>()), "An update changed the data directory");
            string custom = Path.Combine(directory, "custom");
            Require(DataLocation.Resolve(first, new[] { "--data-dir", custom }) == custom, "Explicit data directory was ignored");
        });
        check("Legacy draft migration preserves editable work and leaves its source intact", () =>
        {
            string project = Path.Combine(root, "migration-" + Guid.NewGuid().ToString("N")[..8]);
            var legacy = new Storage(Path.Combine(project, "dist", "0.1.1", "data"));
            var workspace = MakeWorkspace();
            legacy.SaveSettings(new AppSettings { JpegQuality = 87 });
            legacy.SaveDraft(workspace.Active!.State.Document!.Image, workspace.Active.State.Document.Objects);
            string original = File.ReadAllText(Path.Combine(legacy.DraftDirectory, "current.json"));
            File.WriteAllText(Path.Combine(project, "Screenshots.portable.json"), "{\"dataDirectory\":\"data\"}");
            string target = Path.Combine(project, "data"); Require(LegacyProfileMigration.TryMigrate(target), "Legacy profile was not imported");
            var migrated = new Storage(target); var draft = migrated.LoadDraft();
            Require(migrated.LoadSettings().JpegQuality == 87 && draft?.Objects.Single().ArrowControl1 == new Point(100, 20), "Migration lost settings or editable curve controls");
            Require(File.ReadAllText(Path.Combine(legacy.DraftDirectory, "current.json")) == original, "Migration changed the source profile");
            migrated.SaveSettings(new AppSettings { JpegQuality = 65 });
            Require(!LegacyProfileMigration.TryMigrate(target) && migrated.LoadSettings().JpegQuality == 65, "Migration overwrote an existing current profile");
        });
    }
    private static ScreenshotWorkspace MakeWorkspace()
    {
        var workspace = new ScreenshotWorkspace(); var editor = new DrawingSurface();
        editor.SetDocument(SelfTest.MakeSample(320, 220)); editor.Add(new Annotation { Tool = EditorTool.Text, Text = "Editable", X = 20, Y = 20 });
        workspace.Add(editor.ExportSession(), "Text");
        editor.SetDocument(SelfTest.MakeSample(360, 240));
        editor.Add(new Annotation { Tool = EditorTool.Arrow, X = 20, Y = 100, EndX = 320, EndY = 100, ArrowControl1 = new Point(100, 20), ArrowControl2 = new Point(230, 190), Thickness = 8 });
        workspace.Add(editor.ExportSession(), "Curve"); return workspace;
    }
    private static void CheckNumbers(string root)
    {
        var editor = new DrawingSurface();
        editor.SetDocument(ImageOperations.Render(880, 800, dc => dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(15, 24, 35)), null, new Rect(0, 0, 880, 800))));
        double[] sizes = { 14, 28, 64, 120 }; int[] values = { 1, 8, 12, 100 };
        for (int row = 0; row < sizes.Length; row++) for (int col = 0; col < values.Length; col++)
            editor.Add(new Annotation { Tool = EditorTool.Step, X = col * 220 + 110, Y = row * 200 + 100, FontSize = sizes[row], Number = values[col], Color = "#FF2867B0" });
        BitmapSource image = editor.RenderBitmap(); Storage.SaveImage(image, Path.Combine(root, "step-number-sizes.png"));
        var pixels = new byte[image.PixelWidth * image.PixelHeight * 4]; image.CopyPixels(pixels, image.PixelWidth * 4, 0);
        foreach (var annotation in editor.Objects)
        {
            double radius = Math.Max(14, annotation.FontSize * 0.7) - 2.5;
            int minX = int.MaxValue, maxX = -1, minY = int.MaxValue, maxY = -1;
            for (int y = (int)(annotation.Y - radius); y <= annotation.Y + radius; y++) for (int x = (int)(annotation.X - radius); x <= annotation.X + radius; x++)
            {
                if (Math.Pow(x + 0.5 - annotation.X, 2) + Math.Pow(y + 0.5 - annotation.Y, 2) >= radius * radius) continue;
                int offset = (y * image.PixelWidth + x) * 4;
                if (pixels[offset] < 230 || pixels[offset + 1] < 230 || pixels[offset + 2] < 230) continue;
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            }
            Require(maxX >= 0 && Math.Abs((minX + maxX + 1) / 2.0 - annotation.X) <= 1.25 && Math.Abs((minY + maxY + 1) / 2.0 - annotation.Y) <= 1.25,
                $"Number {annotation.Number} at font size {annotation.FontSize} is off centre");
        }
    }
    private static void CheckArrows(string root)
    {
        var editor = new DrawingSurface(); editor.SetDocument(ImageOperations.Render(600, 340, dc => dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 600, 340))));
        var straight = new Annotation { Tool = EditorTool.Arrow, X = 70, Y = 80, EndX = 520, EndY = 80, Thickness = 10, Color = "#FFEA6474" };
        editor.Add(straight);
        var curved = new Annotation { Tool = EditorTool.Arrow, X = 70, Y = 230, EndX = 520, EndY = 230, Thickness = 8, ArrowControl1 = new Point(190, 130), ArrowControl2 = new Point(390, 330) };
        editor.Add(curved); BitmapSource image = editor.RenderBitmap(); Storage.SaveImage(image, Path.Combine(root, "arrow-samples.png"));
        var pixels = new byte[600 * 340 * 4]; image.CopyPixels(pixels, 600 * 4, 0);
        int RedWidth(int x)
        {
            int count = 0; for (int y = 20; y < 130; y++) { int i = (y * 600 + x) * 4; if (pixels[i + 2] > 170 && pixels[i + 1] < 170 && pixels[i] < 170) count++; } return count;
        }
        Require(RedWidth(430) > RedWidth(90) * 2, "Arrow body does not grow toward its head");
        int tail = (80 * 600 + 70) * 4; Require(pixels[tail + 1] < 170, "Arrow tail contains a gap");
        Require(AnnotationGeometry.Arrow(curved).Bounds.Height > 45, "Cubic controls did not bend the arrow");
        editor.MoveSelected(10, 15); Require(editor.Selected!.ArrowControl1 == new Point(200, 145), "Moving arrow lost its controls");
        editor.ResizeImage(1200, 680); Require(editor.Selected.ArrowControl2 == new Point(800, 690), "Resizing arrow lost its controls");
        editor.Rotate(); Require(editor.Selected.ArrowControl1 == new Point(390, 400), "Rotation lost its controls");
        editor.Undo(); Require(editor.Selected?.Id == curved.Id && editor.Objects.Last().ArrowControl1 == new Point(400, 290), "Arrow undo did not restore control points and selection");
    }
}
