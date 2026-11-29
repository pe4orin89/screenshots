using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class EditingChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static bool Near(double a, double b) => Math.Abs(a - b) < 0.03;
    private static bool Near(Point a, Point b) => (a - b).Length < 0.03;
    public static void Run(string root, Action<string, Action> check)
    {
        check("Ctrl-click, marquee and select-all choose objects without editing the screenshot", () =>
        {
            var editor = Scene(); int changes = 0; editor.DocumentChanged += () => changes++;
            editor.BeginSelectionInteraction(new Point(90, 80), ModifierKeys.None, capture: false); editor.CompleteSelectionInteraction();
            editor.BeginSelectionInteraction(new Point(340, 90), ModifierKeys.Control, capture: false);
            Require(editor.SelectionCount == 2, "Ctrl-click did not add the second object");
            editor.BeginSelectionInteraction(new Point(90, 80), ModifierKeys.Control, capture: false); Require(editor.SelectionCount == 1, "Ctrl-click did not toggle the object off");
            editor.BeginSelectionInteraction(new Point(10, 10), ModifierKeys.None, capture: false); editor.UpdateSelectionInteraction(new Point(490, 145), ModifierKeys.None); editor.CompleteSelectionInteraction();
            Require(editor.SelectionCount == 2 && editor.SelectedObjects.All(a => a.Tool != EditorTool.Text), "Marquee chose objects outside its rectangle");
            editor.BeginSelectionInteraction(new Point(20, 170), ModifierKeys.Control, capture: false); editor.UpdateSelectionInteraction(new Point(260, 270), ModifierKeys.Control); editor.CompleteSelectionInteraction();
            Require(editor.SelectionCount == 3, "Additive marquee discarded the existing selection");
            editor.SelectAll(); Require(editor.SelectionCount == editor.Objects.Count && changes == 0 && !editor.CanUndo, "Selecting objects changed document history");
        });
        check("Moving a group is one undo operation; Esc restores geometry and selection without a document change", () =>
        {
            var editor = Scene(); editor.SelectMany(editor.Objects.Take(2));
            var before = editor.RenderBitmap(); var bounds = editor.SelectedObjects.Select(editor.Bounds).ToArray();
            editor.BeginSelectionInteraction(new Point(90, 80), ModifierKeys.None, capture: false);
            editor.UpdateSelectionInteraction(new Point(113, 111), ModifierKeys.None); editor.UpdateSelectionInteraction(new Point(150, 70), ModifierKeys.None);
            var moved = editor.SelectedObjects.Select(editor.Bounds).ToArray();
            for (int i = 0; i < moved.Length; i++) Require(Near(moved[i].TopLeft, bounds[i].TopLeft + new Vector(60, -10)), "Group movement accumulated pointer deltas");
            editor.CompleteSelectionInteraction(); Require(editor.ExportSession().Undo.Count == 1, "Group drag generated multiple undo entries");
            editor.Undo(); EqualPixels(before, editor.RenderBitmap()); Require(editor.SelectionCount == 2, "Undo lost the group selection");
            editor.Redo(); var committed = editor.RenderBitmap(); int count = editor.ExportSession().Undo.Count, changes = 0; editor.DocumentChanged += () => changes++;
            editor.BeginSelectionInteraction(new Point(150, 70), ModifierKeys.None, capture: false); editor.UpdateSelectionInteraction(new Point(190, 100), ModifierKeys.None); editor.CancelGesture();
            EqualPixels(committed, editor.RenderBitmap()); Require(editor.SelectionCount == 2 && editor.ExportSession().Undo.Count == count && changes == 0, "Cancel left a modified object or history entry");
        });
        check("All eight resize grips keep the opposite anchor fixed; rotated resizing and Shift preserve the frame", () =>
        {
            for (int grip = 0; grip < 8; grip++)
            {
                var editor = ImageScene(); var start = editor.SelectionHandle(grip); var anchor = editor.SelectionHandle((grip + 4) % 8);
                Vector move = grip switch { 0 => new(-30, -20), 1 => new(0, -20), 2 => new(30, -20), 3 => new(30, 0), 4 => new(30, 20), 5 => new(0, 20), 6 => new(-30, 20), _ => new(-30, 0) };
                Require(editor.BeginSelectionInteraction(start, ModifierKeys.None, capture: false), "Resize handle did not respond");
                editor.UpdateSelectionInteraction(start + move, ModifierKeys.None); var size = editor.SelectionSize;
                Require(Near(size.Width, grip is 1 or 5 ? 120 : 150) && Near(size.Height, grip is 3 or 7 ? 80 : 100), "Wrong size from resize handle " + grip + ": " + size);
                Require(Near(anchor, editor.SelectionHandle((grip + 4) % 8)), "Resize moved the opposite anchor");
                editor.UpdateSelectionInteraction(start + move, ModifierKeys.None); Require(Near(editor.SelectionSize.Width, size.Width), "Repeated resize drifted");
                editor.CompleteSelectionInteraction(); editor.Undo(); Require(Near(editor.SelectionSize.Width, 120) && Near(editor.SelectionSize.Height, 80), "Resize undo did not restore dimensions");
            }
            var rotated = ImageScene(); rotated.TransformSelection(120, 80, 37);
            var right = rotated.SelectionHandle(3); var left = rotated.SelectionHandle(7); var matrix = rotated.CaptureSelectionFrame()!.Transform.ToMatrix(); var direction = new Vector(matrix.M11, matrix.M12); direction.Normalize();
            rotated.BeginSelectionInteraction(right, ModifierKeys.None, capture: false); rotated.UpdateSelectionInteraction(right + direction * 30, ModifierKeys.None); rotated.CompleteSelectionInteraction();
            Require(Near(rotated.SelectionSize.Width, 150) && Near(rotated.SelectionSize.Height, 80) && Near(rotated.SelectionAngle, 37) && Near(left, rotated.SelectionHandle(7)), "Resize after rotation used screen axes");
            var proportional = ImageScene(); var corner = proportional.SelectionHandle(4); proportional.BeginSelectionInteraction(corner, ModifierKeys.None, capture: false); proportional.UpdateSelectionInteraction(corner + new Vector(60, 10), ModifierKeys.Shift); proportional.CompleteSelectionInteraction();
            Require(Near(proportional.SelectionSize.Width / proportional.SelectionSize.Height, 1.5), "Shift changed the aspect ratio");
            var minimum = ImageScene(); var minimumCorner = minimum.SelectionHandle(4); minimum.BeginSelectionInteraction(minimumCorner, ModifierKeys.None, capture: false); minimum.UpdateSelectionInteraction(minimumCorner - new Vector(500, 500), ModifierKeys.Shift); minimum.CompleteSelectionInteraction();
            Require(Near(minimum.SelectionSize.Width / minimum.SelectionSize.Height, 1.5) && minimum.SelectionSize.Width >= 2 && minimum.SelectionSize.Height >= 2, "Minimum size broke the locked proportions");
        });
        check("Rotation handle supports arbitrary angles, snaps by 15 degrees and keeps an independent editable image", () =>
        {
            foreach (var (angle, modifier, expected) in new[] { (73.0, ModifierKeys.None, 73.0), (22.0, ModifierKeys.Shift, 15.0) })
            {
                var editor = ImageScene(); var imageBytes = editor.Selected!.ImagePng; var frame = editor.CaptureSelectionFrame()!; var centre = frame.Transform.ToMatrix().Transform(new Point(frame.X + frame.Width / 2, frame.Y + frame.Height / 2));
                var start = editor.SelectionHandle(8); var target = new RotateTransform(angle, centre.X, centre.Y).Transform(start);
                editor.BeginSelectionInteraction(start, ModifierKeys.None, capture: false); editor.UpdateSelectionInteraction(target, modifier); editor.CompleteSelectionInteraction();
                Require(Near(editor.SelectionAngle, expected) && Near(editor.SelectionSize.Width, 120) && Near(editor.SelectionSize.Height, 80), "Wrong rotation angle or dimensions");
                Require(ReferenceEquals(editor.Selected!.ImagePng, imageBytes) && editor.Selected.Tool == EditorTool.Image, "Transform flattened or replaced the image data");
                editor.Undo(); Require(Near(editor.SelectionAngle, 0), "Rotation undo failed"); editor.Redo(); Require(Near(editor.SelectionAngle, expected), "Rotation redo failed");
            }
        });
        check("Transformed groups copy as editable objects and survive tab restart and project save", () =>
        {
            string directory = Path.Combine(root, "group-editing-" + Guid.NewGuid().ToString("N")[..8]); var store = new Storage(directory);
            var editor = Scene(); editor.Add(new Annotation { Tool = EditorTool.Image, X = 340, Y = 200, EndX = 460, EndY = 280, ImagePng = AnnotationAssets.Encode(SelfTest.MakeSample(120, 80)) }); editor.SelectAll(); var originalSize = editor.SelectionSize; editor.TransformSelection(originalSize.Width * 1.15, originalSize.Height * 0.8, 37);
            var rendered = editor.RenderBitmap(); var expectedSize = editor.SelectionSize;
            var workspace = new ScreenshotWorkspace(); workspace.Add(editor.ExportSession(), "Группа"); store.Workspace.Save(workspace.Tabs, workspace.Active!.Id);
            var restored = new DrawingSurface(); restored.RestoreSession(store.Workspace.Load().Tabs.Single().State);
            Require(restored.SelectionCount == 4 && Near(restored.SelectionAngle, 37) && Near(restored.SelectionSize.Width, expectedSize.Width), "Restart lost selection or its orientation"); EqualPixels(rendered, restored.RenderBitmap());
            string project = Path.Combine(directory, "group.shot"); ProjectFile.Save(project, editor.Snapshot()); var loaded = ProjectFile.Load(project); restored.SetDocument(loaded.Image, loaded.Objects); EqualPixels(rendered, restored.RenderBitmap());
            var copied = editor.CopySelection(); var set = EditorClipboard.DeserializeObjects(EditorClipboard.SerializeObjects(copied.EditableObjects, copied.Frame));
            Require(set.Objects.Count == 4 && set.Objects.Single(a => a.Tool == EditorTool.Text).Text == "Группа" && set.Objects.Single(a => a.Tool == EditorTool.Image).ImagePng != null && set.Objects.All(a => a.Transform?.IsValid == true), "Group copy flattened its members");
            var oldIds = editor.Objects.Select(a => a.Id).ToHashSet(); var count = editor.ExportSession().Undo.Count; editor.PasteObjects(set.Objects, set.Frame);
            Require(editor.Objects.Count == 8 && editor.SelectionCount == 4 && editor.SelectedObjects.All(a => !oldIds.Contains(a.Id)) && Near(editor.SelectionAngle, 37), "Paste did not create a separate transformed group");
            Require(editor.ExportSession().Undo.Count == count + 1, "Group paste is not atomic"); editor.Undo(); Require(editor.Objects.Count == 4 && editor.SelectionCount == 4, "Undo did not remove the full pasted group");
            editor.DeleteSelected(); Require(editor.Objects.Count == 0, "Delete left selected group members behind"); editor.Undo(); Require(editor.Objects.Count == 4 && editor.SelectionCount == 4, "Undo did not restore a deleted group");
        });
        check("Panning changes only viewport offsets and leaves cursor-anchored zoom intact", () =>
        {
            var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(1500, 1000));
            var frame = new Border { Child = surface, BorderThickness = new Thickness(1) }; var stage = new Canvas { Width = 1, Height = 1 }; stage.Children.Add(frame);
            var viewer = new ScrollViewer { Content = stage, CanContentScroll = false }; var host = new Grid(); host.Children.Add(viewer); var window = new Window { Content = host };
            try
            {
                host.Measure(new Size(720, 500)); host.Arrange(new Rect(0, 0, 720, 500)); host.UpdateLayout(); var controller = new ZoomViewportController(viewer, stage, frame, surface); controller.ZoomTo(2);
                var image = surface.Image; var anchor = new Point(750, 500); var before = surface.TranslatePoint(anchor, controller.Viewport); var offsets = controller.Offset;
                controller.PanTo(offsets.X - 80, offsets.Y + 55); var after = surface.TranslatePoint(anchor, controller.Viewport);
                Require(Near(after, before + new Vector(80, -55)) && ReferenceEquals(image, surface.Image) && !surface.CanUndo, "Pan edited the image or reversed drag direction: " + before + " → " + after + "; offsets=" + offsets + " → " + controller.Offset);
                controller.ZoomTo(3, anchor, after); Require(Near(surface.TranslatePoint(anchor, controller.Viewport), after), "Zoom after panning lost its cursor anchor");
            }
            finally { window.Close(); }
        });
        check("Group inspector and transform controls fit narrow layouts and render at several display scales", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings(); var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(ImageOperations.Render(900, 600, dc => dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(244, 247, 251)), null, new Rect(0, 0, 900, 600))), EditorTool.Select); var surface = (DrawingSurface)window.FindName("Surface");
                surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = 140, Y = 130, EndX = 300, EndY = 240, Fill = "#4433BBCC" }); surface.Add(new Annotation { Tool = EditorTool.Text, X = 340, Y = 170, Text = "Группа", FontSize = 30 }); surface.SelectAll();
                var content = (FrameworkElement)window.Content; content.Measure(new Size(1100, 760)); content.Arrange(new Rect(0, 0, 1100, 760)); content.UpdateLayout();
                Require(((ListBox)window.FindName("ObjectsList")).SelectedItems.Count == 2 && ((TextBlock)window.FindName("ObjectSummary")).Text.Contains("2"), "Inspector shows only one selected object");
                Require(((FrameworkElement)window.FindName("TextOptionsCard")).Visibility == Visibility.Collapsed, "Editing group text would overwrite different captions");
                ((TextBox)window.FindName("ObjectWidthInput")).Text = "330"; ((TextBox)window.FindName("ObjectHeightInput")).Text = "180"; ((TextBox)window.FindName("ObjectAngleInput")).Text = "27";
                var history = surface.ExportSession().Undo.Count; var options = (FrameworkElement)window.FindName("ObjectTransformOptions");
                Descendants(options).OfType<Button>().Single(b => Equals(b.Content, "Применить")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(Near(surface.SelectionSize.Width, 330) && Near(surface.SelectionSize.Height, 180) && Near(surface.SelectionAngle, 27) && surface.ExportSession().Undo.Count == history + 1, "Inspector transform did not apply atomically");
                content.UpdateLayout();
                foreach (double scale in new[] { 1.0, 1.25, 1.5, 2.0 })
                {
                    var bitmap = new RenderTargetBitmap((int)(1100 * scale), (int)(760 * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32); bitmap.Render(content); bitmap.Freeze();
                    Storage.SaveImage(bitmap, Path.Combine(root, "group-editor-" + ((int)(scale * 100)) + ".png"));
                }
            }
            finally { window.DisposeRenderPreview(); App.Settings = previous; }
        });
    }
    private static DrawingSurface Scene()
    {
        var editor = new DrawingSurface(); editor.SetDocument(SelfTest.MakeSample(900, 700), new[]
        {
            new Annotation { Tool = EditorTool.Rectangle, X = 40, Y = 50, EndX = 180, EndY = 120, Fill = "#FF123456" },
            new Annotation { Tool = EditorTool.Arrow, X = 280, Y = 90, EndX = 460, EndY = 90, Thickness = 5 },
            new Annotation { Tool = EditorTool.Text, X = 60, Y = 195, Text = "Группа", FontSize = 28 }
        }); return editor;
    }
    private static DrawingSurface ImageScene()
    {
        var editor = new DrawingSurface(); editor.SetDocument(SelfTest.MakeSample(600, 450), new[] { new Annotation { Tool = EditorTool.Image, X = 120, Y = 100, EndX = 240, EndY = 180, ImagePng = AnnotationAssets.Encode(SelfTest.MakeSample(120, 80)) } }); editor.Select(editor.Objects[0]); return editor;
    }
    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void EqualPixels(BitmapSource first, BitmapSource second)
    { int stride = first.PixelWidth * 4; Require(first.PixelWidth == second.PixelWidth && first.PixelHeight == second.PixelHeight, "Bitmap dimensions differ"); byte[] a = new byte[stride * first.PixelHeight], b = new byte[a.Length]; new FormatConvertedBitmap(first, PixelFormats.Pbgra32, null, 0).CopyPixels(a, stride, 0); new FormatConvertedBitmap(second, PixelFormats.Pbgra32, null, 0).CopyPixels(b, stride, 0); Require(a.SequenceEqual(b), "Rendering changed after undo or persistence"); }
}
