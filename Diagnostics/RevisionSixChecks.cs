using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class RevisionSixChecks
{
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Toolbar backgrounds and icon contents fit the row at minimum and normal sizes", () =>
        {
            var previous = App.Settings; App.Settings = new AppSettings();
            try
            {
                foreach (string theme in ThemeService.Choices.Select(choice => choice.Id))
                {
                    ThemeService.Apply(theme); var window = new MainWindow(true, true);
                    try
                    {
                        window.PrepareRenderPreview(SelfTest.MakeSample(900, 500), EditorTool.Select);
                        var content = (FrameworkElement)window.Content;
                        foreach (var size in new[] { new Size(1000, 560), new Size(1240, 800) })
                        {
                            content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout();
                            var bar = (FrameworkElement)window.FindName("AnnotationBar");
                            foreach (var control in Descendants(bar).OfType<Control>().Where(c => c.Visibility == Visibility.Visible && c.ActualHeight > 0 && (c is ComboBox || c is ButtonBase && c.TemplatedParent == null)))
                            {
                                var bounds = control.TransformToAncestor(bar).TransformBounds(new Rect(control.RenderSize));
                                Require(bounds.Top >= -0.01 && bounds.Bottom <= bar.ActualHeight + 0.01, "Toolbar control clipped: " + control.GetType().Name + " " + bounds);
                                Require(Math.Abs(bounds.Top + bounds.Height / 2 - bar.ActualHeight / 2) < 1.1, "Toolbar control is not vertically centred: " + control.Name + " " + bounds);
                                if (control is ContentControl c && c.Content is FrameworkElement icon)
                                    Require(icon.DesiredSize.Width + c.Padding.Left + c.Padding.Right + 2 <= c.ActualWidth + 0.5 && icon.DesiredSize.Height + c.Padding.Top + c.Padding.Bottom + 2 <= c.ActualHeight + 0.5, "Button icon is cropped");
                            }
                            var zoom = (ComboBox)window.FindName("ZoomCombo");
                            Require(zoom.Margin == new Thickness(0), "Zoom combo has external offsets");
                            var chrome = (FrameworkElement)zoom.Template.FindName("ComboChrome", zoom);
                            Require(chrome.ActualHeight >= 30, "Zoom background is truncated");
                            Require(window.FindName("SaveMenuButton") == null, "Redundant save dropdown remains");
                        }
                    }
                    finally { window.DisposeRenderPreview(); }
                }
                var tip = new ToolTip { Content = "Показать или скрыть свойства выбранного инструмента и объекта. Длинная подсказка должна переноситься целиком и оставаться читаемой у края окна." };
                tip.Measure(new Size(290, 300)); tip.Arrange(new Rect(tip.DesiredSize)); tip.UpdateLayout();
                Require(tip.ActualWidth <= 290 && tip.ActualHeight > 35 && Descendants(tip).OfType<TextBlock>().Any(t => t.TextWrapping == TextWrapping.Wrap), "Long tooltip is clipped instead of wrapping");
            }
            finally { App.Settings = previous; ThemeService.Apply("blue"); }
        });
        check("New arrows start straight and fully rounded; thick curved arrows keep a filled shaft", () =>
        {
            var surface = new DrawingSurface(); surface.CurrentStyle.ArrowCurve = 0.7; surface.CurrentStyle.ArrowRoundness = 0;
            var fresh = surface.NewObject(EditorTool.Arrow, new Point(10, 20));
            Require(fresh.ArrowCurve == 0 && fresh.ArrowRoundness == 1 && fresh.ArrowControl1 == null && fresh.ArrowControl2 == null, "New arrows inherit the previous bend");
            var picture = ImageOperations.Render(1260, 960, dc =>
            {
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(20, 29, 43)), null, new Rect(0, 0, 1260, 960));
                int column = 0;
                foreach (int thickness in new[] { 1, 4, 10, 20, 30, 60 })
                {
                    dc.DrawText(new FormattedText(thickness + " px", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.White, 1), new Point(column * 210 + 14, 12));
                    for (int row = 0; row < 4; row++)
                    {
                        var a = new Annotation { Tool = EditorTool.Arrow, X = column * 210 + 20, Y = row * 240 + 150, EndX = column * 210 + 185, EndY = row * 240 + 80, Thickness = thickness, ArrowCurve = row == 1 ? 0.65 : row == 2 ? -0.65 : 0 };
                        if (row == 3) { a.ArrowControl1 = new Point(a.X + 15, a.Y - 110); a.ArrowControl2 = new Point(a.EndX - 10, a.EndY + 90); }
                        var geometry = AnnotationGeometry.Arrow(a);
                        Require(!geometry.Bounds.IsEmpty && double.IsFinite(geometry.GetArea()) && geometry.GetArea() > 0, "Invalid thick arrow geometry");
                        var controls = AnnotationGeometry.ArrowControls(a);
                        for (int i = 1; i <= 5; i++)
                        {
                            double t = i / 10.0, u = 1 - t;
                            var centre = new Point(u * u * u * a.X + 3 * u * u * t * controls.First.X + 3 * u * t * t * controls.Second.X + t * t * t * a.EndX, u * u * u * a.Y + 3 * u * u * t * controls.First.Y + 3 * u * t * t * controls.Second.Y + t * t * t * a.EndY);
                            Require(geometry.FillContains(centre), "Arrow shaft folded away from its centre at thickness " + thickness);
                        }
                        dc.DrawGeometry(new SolidColorBrush(Color.FromRgb(238, 100, 120)), null, geometry);
                    }
                    column++;
                }
            });
            Storage.SaveImage(picture, Path.Combine(root, "arrow-thickness-regression.png"));
        });
        check("Copy and paste retain editable tool data with independent identities and undo", () =>
        {
            foreach (var tool in Enum.GetValues<EditorTool>().Except(new[] { EditorTool.Select, EditorTool.Crop, EditorTool.RemoveStrip, EditorTool.Eyedropper, EditorTool.RegionSelect, EditorTool.Image, EditorTool.ProcessConnector, EditorTool.CanvasResize }))
            {
                var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(500, 350));
                var original = new Annotation { Tool = tool, X = 60, Y = 50, EndX = 230, EndY = 140, Text = "Копия\nтекста", FontSize = 25, Number = 12, Thickness = 6, ArrowCurve = 0.3, ArrowControl1 = new Point(95, 10), ArrowControl2 = new Point(190, 190), Points = new() { new Point(60, 50), new Point(90, 100), new Point(170, 80) } };
                surface.Add(original); var copied = surface.CopySelection();
                var clone = surface.PasteObject(EditorClipboard.Deserialize(EditorClipboard.Serialize(copied.Object!)));
                using var nativePayload = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(EditorClipboard.Serialize(copied.Object!)));
                Require(EditorClipboard.Read(nativePayload).Tool == tool, "Native clipboard stream lost its tool data");
                Require(clone.Id != original.Id && clone.Tool == tool && surface.Objects.Count == 2 && clone.Text == original.Text && clone.Number == original.Number, "Copied object was flattened or overwritten: " + tool);
                if (tool == EditorTool.Arrow) Require(clone.ArrowControl1 == original.ArrowControl1 + new Vector(18, 18) && clone.ArrowRoundness == 1, "Copied arrow lost its controls");
                double originalX = original.X; surface.MoveSelected(3, 4); Require(original.X == originalX && clone.X != original.X, "Moving copy changed its source");
                surface.Undo(); Require(surface.Objects.Count == 2, "Undo crossed the paste boundary"); surface.Undo(); Require(surface.Objects.Count == 1, "Paste is not a single undo operation"); surface.Redo(); Require(surface.Objects.Count == 2, "Paste cannot be redone");
            }
        });
        check("Region copies preserve pixels and editable image fragments survive tabs, projects and transforms", () =>
        {
            string folder = Path.Combine(root, "fragments-" + Guid.NewGuid().ToString("N")[..8]); var storage = new Storage(folder);
            var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(420, 300));
            surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = 40, Y = 45, EndX = 140, EndY = 110, Fill = "#FF123456" });
            surface.SetRegionSelection(new Rect(30, 35, 140, 95)); var copied = surface.CopySelection();
            Require(copied.Object?.Tool == EditorTool.Image && copied.Image.PixelWidth == 140 && copied.Image.PixelHeight == 95, "Region copied the entire document");
            EqualPixels(new CroppedBitmap(surface.RenderBitmap(), new Int32Rect(30, 35, 140, 95)), copied.Image);
            var pasted = surface.PasteObject(EditorClipboard.Deserialize(EditorClipboard.Serialize(copied.Object!)));
            surface.ResizeSelected(210, 142); surface.RotateSelected();
            Require(Math.Abs(surface.Bounds(pasted).Width - 142) < 0.1 && Math.Abs(surface.Bounds(pasted).Height - 210) < 0.1, "Fragment transform is incorrect");
            var duplicate = surface.PasteObject(pasted); var workspace = new ScreenshotWorkspace(); workspace.Add(surface.ExportSession(), "Фрагменты");
            storage.Workspace.Save(workspace.Tabs, workspace.Active!.Id);
            Require(Directory.GetFiles(Path.Combine(folder, "workspace"), "asset-*.png").Length == 1, "Duplicate fragments were stored repeatedly");
            var restored = storage.Workspace.Load().Tabs.Single(); var again = new DrawingSurface(); again.RestoreSession(restored.State);
            Require(again.Objects.Count(a => a.Tool == EditorTool.Image) == 2 && again.Objects.Where(a => a.Tool == EditorTool.Image).All(a => a.ImagePng != null), "Image fragments disappeared after restart");
            EqualPixels(surface.RenderBitmap(), again.RenderBitmap());
            string path = Path.Combine(folder, "fragments.shot"); ProjectFile.Save(path, surface.Snapshot());
            var project = ProjectFile.Load(path); again.SetDocument(project.Image, project.Objects); EqualPixels(surface.RenderBitmap(), again.RenderBitmap());
            using var archive = ZipFile.OpenRead(path); Require(archive.Entries.Count(e => e.FullName.StartsWith("assets/", StringComparison.Ordinal)) == 1, "Project repeats the same image asset");
            storage.SaveDraft(surface.Image!, surface.Objects); Require(storage.LoadDraft()!.Objects.Count(a => a.ImagePng != null) == 2, "Draft lost image fragments");
        });
        check("Direct save updates the chosen file atomically and preserves the old output on failure", () =>
        {
            string directory = Path.Combine(root, "direct-save-" + Guid.NewGuid().ToString("N")[..8]); Directory.CreateDirectory(directory);
            var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(200, 160)); string path = Path.Combine(directory, "saved.png");
            DocumentOutput.Save(path, surface.Snapshot(), surface.RenderBitmap, 90); var first = File.ReadAllBytes(path);
            surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = 10, Y = 10, EndX = 120, EndY = 100, Fill = "#FFFFCC00" });
            DocumentOutput.Save(path, surface.Snapshot(), surface.RenderBitmap, 90); Require(!first.SequenceEqual(File.ReadAllBytes(path)), "Direct save did not update the selected file");
            var good = File.ReadAllBytes(path);
            try { DocumentOutput.Save(path, surface.Snapshot(), () => throw new InvalidOperationException("Injected render failure"), 90); } catch (InvalidOperationException) { }
            Require(good.SequenceEqual(File.ReadAllBytes(path)) && Directory.GetFiles(directory, "export-*").Length == 0, "Failed save damaged the previous file");
            string project = Path.Combine(directory, "saved.shot"); DocumentOutput.Save(project, surface.Snapshot(), () => throw new Exception("Project should not flatten the image"), 90);
            Require(ProjectFile.Load(project).Objects.Count == 1, "Unified project save lost editable objects");
        });

        check("History, OCR, stitch and pinned-image buttons remain visible in narrow windows", () =>
        {
            var storage = new Storage(Path.Combine(root, "dialog-layout-" + Guid.NewGuid().ToString("N")[..8]));
            foreach (var window in new Window[] { new HistoryWindow(storage), new TextResultWindow("Пример текста"), new StitchWindow(), new PinWindow(SelfTest.MakeSample(160, 110)) })
            {
                try
                {
                    var content = (FrameworkElement)window.Content;
                    var size = window is PinWindow ? new Size(210, 180) : new Size(400, 320);
                    content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout();
                    foreach (var button in Descendants(content).OfType<Button>().Where(b => b.Visibility == Visibility.Visible && b.ActualHeight > 0))
                    {
                        var bounds = button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize));
                        Require(bounds.Left >= -0.5 && bounds.Right <= size.Width + 0.5 && bounds.Top >= -0.5 && bounds.Bottom <= size.Height + 0.5, window.Title + ": button clipped: " + button.Content + " " + bounds);
                    }
                }
                finally { window.Close(); }
            }
        });
    }
    private static System.Collections.Generic.IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
    private static void EqualPixels(BitmapSource first, BitmapSource second)
    {
        Require(first.PixelWidth == second.PixelWidth && first.PixelHeight == second.PixelHeight, "Image size differs");
        int stride = first.PixelWidth * 4; byte[] a = new byte[stride * first.PixelHeight], b = new byte[a.Length];
        new FormatConvertedBitmap(first, PixelFormats.Pbgra32, null, 0).CopyPixels(a, stride, 0); new FormatConvertedBitmap(second, PixelFormats.Pbgra32, null, 0).CopyPixels(b, stride, 0);
        Require(a.SequenceEqual(b), "Fragment pixels changed during copy or persistence");
    }
}
