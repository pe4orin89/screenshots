using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class StepColourChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static DrawingSurface Surface()
    {
        var s = new DrawingSurface(); s.SetDocument(ImageOperations.Render(260, 170, _ => { })); s.Tool = EditorTool.Step; return s;
    }
    private static int Count(byte[] pixels, byte blue, byte green, byte red)
    {
        int count = 0;
        for (int i = 0; i < pixels.Length; i += 4) if (pixels[i] == blue && pixels[i + 1] == green && pixels[i + 2] == red && pixels[i + 3] == 255) count++;
        return count;
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Step numbers render separate numeral and circle colours, undo independently and preserve old step appearance", () =>
        {
            var s = Surface(); var old = new Annotation { Tool = EditorTool.Step, X = 100, Y = 80, FontSize = 48, Number = 12, Color = "#FFDD3344", Fill = "#FF123456" }; s.Add(old);
            var pixels = PrototypeService.Pixels(s.RenderBitmap()); s.UpdateSelected(_ => { });
            Require(old.StepColorsSeparated && old.Color == "#FFFFFFFF" && old.Fill == "#FFDD3344" && PrototypeService.Pixels(s.RenderBitmap()).SequenceEqual(pixels), "Upgrading an old step changed its pixels");
            s.UpdateSelected(a => { a.Color = "#FF0000FF"; a.Fill = "#FF00AA00"; });
            var coloured = PrototypeService.Pixels(s.RenderBitmap());
            Require(Count(coloured, 255, 0, 0) > 60 && Count(coloured, 0, 170, 0) > 800, "Number or circle ignores its colour");
            s.Undo(); Require(PrototypeService.Pixels(s.RenderBitmap()).SequenceEqual(pixels), "Undo did not restore both colours");
            s.Undo(); Require(!s.Selected!.StepColorsSeparated && PrototypeService.Pixels(s.RenderBitmap()).SequenceEqual(pixels), "Undo did not restore the unmodified legacy object");
        });
        check("Step colour profiles migrate from old saved sets exactly once and persist through styles, workspace, projects and clipboard", () =>
        {
            var legacy = JsonSerializer.Deserialize<DrawingDefaults>("{\"Tools\":{\"Step\":{\"Color\":\"#FFBB2244\",\"Fill\":\"#FF123456\"}}}")!;
            var upgraded = legacy.Clone(); Require(upgraded.For(EditorTool.Step).Color == "#FFFFFFFF" && upgraded.For(EditorTool.Step).Fill == "#FFBB2244", "Old profile circle became the numeral colour");
            upgraded.Tools[EditorTool.Step].Color = "#FF0011DD"; upgraded.Tools[EditorTool.Step].Fill = "#FF77CC44";
            var saved = new SavedTextStyle { Name = "Number colours", ToolSettings = upgraded };
            var roundtrip = JsonSerializer.Deserialize<SavedTextStyle>(JsonSerializer.Serialize(saved))!;
            var s = Surface(); s.ApplyStyleDefaults(roundtrip); var step = s.NewObject(EditorTool.Step, new Point(100, 80)); step.Number = 12; s.Add(step);
            Require(step.StepColorsSeparated && step.Color == "#FF0011DD" && step.Fill == "#FF77CC44", "Style did not preserve separate number colours");
            var workspace = new ScreenshotWorkspace(); var tab = workspace.Add(s.ExportSession(), "Number colours");
            var store = new Storage(Path.Combine(root, "step-colour-workspace")); store.Workspace.Save(workspace.Tabs, tab.Id);
            var restored = Surface(); restored.RestoreSession(store.Workspace.Load().Tabs.Single().State);
            Require(restored.NewObject(EditorTool.Step, new Point()).Fill == step.Fill && restored.Selected!.StepColorsSeparated && PrototypeService.Pixels(restored.RenderBitmap()).SequenceEqual(PrototypeService.Pixels(s.RenderBitmap())), "Workspace lost numeral/circle colours");
            string path = Path.Combine(root, "step-colours.shot"); ProjectFile.Save(path, s.Snapshot()); var loaded = ProjectFile.Load(path).Objects.Single();
            Require(loaded.StepColorsSeparated && loaded.Clone().Color == step.Color && loaded.Fill == step.Fill, "Project or object clone lost colour semantics");
            var clipboard = s.CopySelection(); var copied = EditorClipboard.DeserializeObjects(EditorClipboard.SerializeObjects(clipboard.EditableObjects, clipboard.Frame)).Objects.Single();
            Require(copied.StepColorsSeparated && copied.Color == step.Color && copied.Fill == step.Fill, "Clipboard lost the step appearance version");
            TextStyleService.Apply(new SavedTextStyle { Color = "#FFDD6688", Fill = "#FF000000" }, copied);
            Require(copied.StepColorsSeparated && copied.Color == "#FFFFFFFF" && copied.Fill == "#FFDD6688", "Legacy preset was applied with reversed colours");
        });
        check("Step toolbar exposes Number colour and Circle colour, edits each separately and remembers them as tool settings", () =>
        {
            var old = App.Settings; App.Settings = new(); var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Step);
                var s = (DrawingSurface)window.FindName("Surface"); var number = (ColorChoice)window.FindName("ColorInput"); var circle = (ColorChoice)window.FindName("FillInput");
                Require(number.Caption == L.T("Цвет номера") && circle.Caption == L.T("Цвет круга") && ((FrameworkElement)window.FindName("FillOptions")).Visibility == Visibility.Visible, "Step colours are hidden or incorrectly labelled");
                number.Choose("#FF1122EE"); circle.Choose("#FF55CC77"); var step = s.NewObject(EditorTool.Step, new Point(150, 140)); s.Add(step);
                Require(step.Color == "#FF1122EE" && step.Fill == "#FF55CC77", "Number and circle controls share a value");
                number.Choose("#FF111111"); circle.Choose("#FFFFCC44");
                Require(s.NewObject(EditorTool.Step, new Point()).Color == "#FF1122EE", "Editing a number overwrote the tool without an explicit remember action");
                var remember = (Button)window.FindName("RememberToolStyleButton"); Require(Equals(remember.Content, L.T("Запомнить для инструмента")), "Remember command still has an unclear caption"); remember.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(s.NewObject(EditorTool.Step, new Point()).Color == "#FF111111" && s.NewObject(EditorTool.Step, new Point()).Fill == "#FFFFCC44", "Remember lost one of the two colours");
                foreach (string theme in new[] { "blue", "graphite", "light" })
                {
                    ThemeService.Apply(theme); var popup = (FrameworkElement)((Popup)window.FindName("ColorPopup")).Child;
                    popup.Measure(new Size(300, 900)); popup.Arrange(new Rect(new Point(), popup.DesiredSize)); popup.UpdateLayout();
                    Require(circle.ActualHeight > 60 && number.ActualHeight > 60 && circle.TransformToAncestor(popup).TransformBounds(new Rect(circle.RenderSize)).Bottom <= popup.ActualHeight, "Circle palette is clipped");
                    var image = new RenderTargetBitmap((int)Math.Ceiling(popup.ActualWidth), (int)Math.Ceiling(popup.ActualHeight), 96, 96, PixelFormats.Pbgra32); image.Render(popup); Storage.SaveImage(image, Path.Combine(root, "number-colours-" + theme + ".png"));
                }
                Storage.SaveImage(s.RenderBitmap(), Path.Combine(root, "number-colours-result.png"));
            }
            finally { window.DisposeRenderPreview(); App.Settings = old; App.Store.SaveSettings(old); ThemeService.Apply("blue"); }
        });
    }
}
