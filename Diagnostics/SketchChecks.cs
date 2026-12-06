using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class SketchChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static Annotation Node(double x, double y, string text) => new() { Tool = EditorTool.ProcessBlock, X = x, Y = y, EndX = x + 180, EndY = y + 88, Text = text, FontSize = 22, Color = "#FF156F98", Fill = "#FFFFFFFF", Thickness = 2 };
    private static DrawingSurface Scene()
    {
        var s = new DrawingSurface(); s.SetDocument(ImageOperations.Render(900, 540, dc => dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 900, 540))), new[] { Node(60, 70, "Заявка"), Node(550, 280, "Согласование\nи отправка") }, "#FFFFFFFF"); return s;
    }
    private static bool Near(Point a, Point b) => (a - b).Length < .05;
    private static byte[] Pixels(BitmapSource image) { var bitmap = new FormatConvertedBitmap(image, PixelFormats.Pbgra32, null, 0); byte[] data = new byte[bitmap.PixelWidth * bitmap.PixelHeight * 4]; bitmap.CopyPixels(data, bitmap.PixelWidth * 4, 0); return data; }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Canvas expansion preserves screenshot pixels and object dimensions, including left and top offsets and undo", () =>
        {
            var s = new DrawingSurface(); var image = SelfTest.MakeSample(320, 200); s.SetDocument(image); s.Add(new Annotation { Tool = EditorTool.Text, X = 40, Y = 30, Text = "Test", FontSize = 24 });
            var original = s.Snapshot(); int undo = s.ExportSession().Undo.Count;
            s.ResizeCanvas(440, 280, 40, 30, "#FFFFFFFF");
            var text = s.Objects.Single(a => a.Tool == EditorTool.Text);
            var layer = s.Objects.Single(a => a.IsScreenshotLayer);
            Require(s.Image!.PixelWidth == 440 && text.X == 80 && text.Y == 60 && text.FontSize == 24, "Expansion resampled an object");
            Require(layer.X == 40 && layer.Y == 30 && Pixels(image).SequenceEqual(Pixels(AnnotationAssets.Decode(layer.ImagePng!))),
                "The screenshot absorbed the canvas colour or its pixels were resampled");
            Require(s.ExportSession().Undo.Count == undo + 1, "Canvas expansion is not one undo");
            s.Undo();
            Require(ReferenceEquals(s.Image, original.Image) && s.Objects.Single().X == 40, "Canvas undo lost the original image");
            s.Redo();
            Require(s.Image!.PixelWidth == 440 && s.Objects.Single(a => a.Tool == EditorTool.Text).X == 80, "Canvas redo lost the offset");
            Require(s.SelectScreenshotLayer() && s.Selected?.Id == layer.Id &&
                Near(s.SelectionHandle(0), new Point(40, 30)) && Near(s.SelectionHandle(4), new Point(360, 230)),
                "Screenshot resize grips included the coloured canvas");
            s.MoveSelected(40, 25);
            var exposed = new CroppedBitmap(s.RenderBitmap(), new Int32Rect(45, 35, 1, 1));
            Require(s.CanvasColor == "#FFFFFFFF" && Pixels(exposed).SequenceEqual(new byte[] { 255, 255, 255, 255 }),
                "Moving the screenshot did not reveal the separate canvas colour");
        });
        check("Canvas boundary gestures add margins without trapping input; cancel and size limits leave the document intact", () =>
        {
            var s = Scene(); s.Tool = EditorTool.CanvasResize; int undo = s.ExportSession().Undo.Count;
            Require(s.BeginCanvasInteraction(s.CanvasHandle(0), false), "Cannot grab the canvas boundary"); s.UpdateCanvasInteraction(new Point(-40, -30)); s.CompleteCanvasInteraction();
            Require(s.Image!.PixelWidth == 940 && s.Image.PixelHeight == 570 && s.Objects[0].X == 100 && s.Objects[0].Y == 100 && !s.IsGestureActive, "Boundary resize or input release failed");
            s.Undo(); Require(s.Image!.PixelWidth == 900 && s.ExportSession().Undo.Count == undo, "Boundary undo failed");
            s.BeginCanvasInteraction(s.CanvasHandle(4), false); s.UpdateCanvasInteraction(new Point(1000, 600)); s.CancelGesture(); Require(s.Image.PixelWidth == 900 && !s.IsGestureActive, "Cancelled boundary gesture changed the document");
            bool rejected = false; try { s.ResizeCanvas(24001, 1); } catch (InvalidOperationException) { rejected = true; }
            Require(rejected && s.Image.PixelWidth == 900 && !s.IsGestureActive, "Invalid size changed the canvas");
        });
        check("Sketch background and editable graph survive project and workspace round trips", () =>
        {
            var s = Scene(); var nodes = s.Objects.ToArray(); s.ConnectBlocks(nodes[0].Id, nodes[1].Id); s.ResizeCanvas(1100, 700, 10, 20, "#FFF1F3F5");
            var expected = Pixels(s.RenderBitmap()); string dir = Path.Combine(root, "sketch-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "sketch.shot"); ProjectFile.Save(path, s.Snapshot()); var project = ProjectFile.Load(path); var read = new DrawingSurface(); read.SetDocument(project.Image, project.Objects, project.CanvasColor);
            Require(read.CanvasColor == "#FFF1F3F5" && read.Objects.Count == 3 && Pixels(read.RenderBitmap()).SequenceEqual(expected), "Project changed the sketch");
            var ws = new ScreenshotWorkspace(); ws.Add(s.ExportSession(), "Sketch"); var store = new Storage(dir); store.Workspace.Save(ws.Tabs, ws.Active!.Id); read.RestoreSession(store.Workspace.Load().Tabs.Single().State);
            Require(read.CanvasColor == "#FFF1F3F5" && Pixels(read.RenderBitmap()).SequenceEqual(expected), "Restart lost graph or background");
            read.ResizeCanvas(1200, 800); Require(Pixels(read.Image!).Take(4).SequenceEqual(new byte[] { 245, 243, 241, 255 }), "Sketch background did not extend");
        });
        check("Connections require two blocks, follow movement and resizing, and delete with their node as one undo", () =>
        {
            var s = Scene(); var nodes = s.Objects.ToArray(); var edge = s.ConnectBlocks(nodes[0].Id, nodes[1].Id); var initial = s.PortPosition(nodes[0], BlockPort.Right);
            s.Select(nodes[0]); s.MoveSelected(40, 25); var moved = s.Objects.Single(a => a.Id == nodes[0].Id); Require(Near(s.PortPosition(moved, BlockPort.Right), initial + new Vector(40, 25)), "Port did not follow movement");
            Require(s.ConnectorGeometry(edge).Bounds.Contains(s.PortPosition(moved, BlockPort.Right)), "Connection did not move with its node");
            double font = moved.FontSize; s.TransformSelection(300, 120, 0); moved = s.Objects.Single(a => a.Id == moved.Id);
            Require(Math.Abs(s.Bounds(moved).Width - 300) < .05 && moved.FontSize == font, "Block resize scaled its label or produced the wrong dimensions");
            Require(s.ConnectorGeometry(edge).StrokeContains(new Pen(Brushes.Black, 3), s.PortPosition(moved, BlockPort.Right)), "Resized port detached");
            int count = s.ExportSession().Undo.Count; s.DeleteSelected(); Require(s.Objects.Count == 1 && s.Objects.All(a => a.Tool != EditorTool.ProcessConnector) && s.ExportSession().Undo.Count == count + 1, "Delete left a dangling connection");
            s.Undo(); Require(s.Objects.Count == 3 && s.Objects.Any(a => a.Id == edge.Id), "Undo did not restore the complete relationship");
            bool rejected = false; try { s.ConnectBlocks(nodes[0].Id, nodes[0].Id); } catch (ArgumentException) { rejected = true; } Require(rejected, "Self-connection was accepted");
        });
        check("Dragging a block port only commits on another block and uses its separate connection colour without inheriting selected text", () =>
        {
            var s = Scene(); var nodes = s.Objects.ToArray(); int undo = s.ExportSession().Undo.Count;
            s.Tool = EditorTool.ProcessBlock; Require(s.BeginDiagramInteraction(s.PortPosition(nodes[0], BlockPort.Right), false), "Cannot start at a block port"); s.UpdateDiagramInteraction(new Point(400, 40)); Require(s.CompleteDiagramInteraction() == null && s.Objects.Count == 2 && s.ExportSession().Undo.Count == undo && !s.IsGestureActive, "Dropping on empty canvas created a dangling edge");
            s.BeginDiagramInteraction(s.PortPosition(nodes[0], BlockPort.Right), false); s.UpdateDiagramInteraction(new Point(560, 300)); var edge = s.CompleteDiagramInteraction();
            Require(edge?.SourceBlockId == nodes[0].Id && edge.TargetBlockId == nodes[1].Id && edge.Color == s.NewObject(EditorTool.ProcessConnector, new Point()).Color && !s.IsGestureActive, "A valid connection was not attached with the connector tool colour");
            s.Add(new Annotation { Tool = EditorTool.Text, Text = "Colour source", Color = "#FF913CF5" }); s.Select(s.Selected); s.Select(null);
            Require(new[] { EditorTool.ProcessBlock, EditorTool.Arrow, EditorTool.ProcessConnector }.All(t => s.NewObject(t, new Point()).Color != "#FF913CF5"), "Selecting text overwrote independent drawing colours");
        });
        check("Copy and duplicate remap graph identities; a single node never brings a dangling edge", () =>
        {
            var s = Scene(); var nodes = s.Objects.ToArray(); s.ConnectBlocks(nodes[0].Id, nodes[1].Id); s.SelectMany(nodes); var copied = s.CopySelection(); Require(copied.EditableObjects.Count == 3, "Copying two nodes omitted their edge");
            var data = EditorClipboard.DeserializeObjects(EditorClipboard.SerializeObjects(copied.EditableObjects, copied.Frame)); var pasted = s.PasteObjects(data.Objects, data.Frame); var edge = pasted.Single(a => a.Tool == EditorTool.ProcessConnector);
            Require(pasted.Count == 3 && pasted.All(a => !copied.EditableObjects.Any(b => b.Id == a.Id)) && pasted.Any(a => a.Id == edge.SourceBlockId) && pasted.Any(a => a.Id == edge.TargetBlockId), "Pasted connections point at the original graph");
            s.Undo(); Require(s.Objects.Count == 3, "Graph paste undo is incomplete"); s.Select(s.Objects.Single(a => a.Tool == EditorTool.ProcessConnector)); s.DuplicateSelected(); Require(s.Objects.Count == 6, "Copying a relationship lost one of its endpoints");
            s.Select(s.Objects.First(a => a.Id == nodes[0].Id)); copied = s.CopySelection(); Require(copied.EditableObjects.Count == 1, "Single-node copy brought an external connection");
            Storage.SaveImage(s.RenderBitmap(), Path.Combine(root, "process-diagram.png"));
        });
        check("Inline text drafts commit as one undo, cancel restores text and block captions remain editable", () =>
        {
            var s = Scene(); s.Add(new Annotation { Tool = EditorTool.Text, X = 70, Y = 200, Text = "Before" }); int undo = s.ExportSession().Undo.Count;
            Require(s.BeginInlineText(false), "Cannot begin editing text"); s.UpdateTextDraft("After\nSecond line"); s.UpdateTextDraft("Final\nSecond line"); Require(s.ExportSession().Undo.Count == undo, "Every keystroke added an undo");
            s.FinishInlineText(true); Require(s.Selected!.Text == "Final\nSecond line" && s.ExportSession().Undo.Count == undo + 1 && !s.IsTextEditing, "Text commit failed"); s.Undo(); Require(s.Selected!.Text == "Before", "Text undo did not restore the original");
            s.BeginInlineText(false); s.UpdateTextDraft("Cancel me"); s.FinishInlineText(false); Require(s.Selected!.Text == "Before" && s.ExportSession().Undo.Count == undo, "Cancelled text modified history");
            s.Select(s.Objects.First(a => a.Tool == EditorTool.ProcessBlock)); string text = s.Selected!.Text; s.BeginInlineText(false); s.UpdateTextDraft("Согласовать заявку\nи уведомить клиента"); s.FinishInlineText(true); s.Undo(); Require(s.Selected!.Text == text, "Block text is not undoable");
        });
        check("New text starts empty, cancelling removes it, and a completed label is one undo operation", () =>
        {
            var s = Scene(); int undo = s.ExportSession().Undo.Count; s.CreateTextAt(new Point(40, 200)); Require(s.Selected!.Text == "", "New text starts with a placeholder");
            s.BeginInlineText(false); s.UpdateTextDraft("Discard"); s.FinishInlineText(false); Require(s.Objects.Count == 2 && s.ExportSession().Undo.Count == undo, "Cancel retained the empty text object");
            s.CreateTextAt(new Point(40, 200)); s.BeginInlineText(false); s.FinishInlineText(true); Require(s.Objects.Count == 2 && s.ExportSession().Undo.Count == undo, "An empty label became an object");
            s.CreateTextAt(new Point(40, 200)); s.BeginInlineText(false); s.UpdateTextDraft("New label"); s.FinishInlineText(true); Require(s.Objects.Count == 3 && s.ExportSession().Undo.Count == undo + 1, "New text is not one transaction"); s.Undo(); Require(s.Objects.Count == 2, "Undo left a new label behind");
        });
        check("Text and block tools edit existing labels without creating another object", () =>
        {
            var s = Scene(); s.Add(new Annotation { Tool = EditorTool.Text, X = 70, Y = 210, Text = "Existing" }); int requests = 0; s.TextEditRequested += () => requests++;
            s.Tool = EditorTool.Text; Require(s.BeginSelectionInteraction(new Point(85, 220), ModifierKeys.None, capture: false) && requests == 1 && s.Objects.Count == 3, "Text tool created a second label");
            s.Tool = EditorTool.ProcessBlock; s.Select(null); Require(s.BeginSelectionInteraction(new Point(120, 110), ModifierKeys.None, capture: false), "Block cannot be selected with its tool"); s.CompleteSelectionInteraction();
            Require(s.BeginSelectionInteraction(new Point(120, 110), ModifierKeys.None, 2, false) && requests == 2 && s.Objects.Count == 3 && !s.IsGestureActive, "Double click did not edit the existing block");
        });
        check("Real inline editor uses a caret on the canvas and its controls fit the block at fit and enlarged scales", () =>
        {
            var s = Scene(); var decorator = new AdornerDecorator { Child = s }; var host = new Grid(); host.Children.Add(decorator); var window = new Window { Content = host };
            try
            {
                host.Measure(new Size(1000, 650)); host.Arrange(new Rect(0, 0, 1000, 650)); host.UpdateLayout(); s.Select(s.Objects[0]); Require(s.BeginInlineText(), "No adorner layer for text input"); host.UpdateLayout();
                var layer = AdornerLayer.GetAdornerLayer(s); var adorner = layer.GetAdorners(s)!.Single(); var editor = (TextBox)VisualTreeHelper.GetChild(adorner, 0);
                Require(editor.AcceptsReturn && editor.CaretBrush != null && editor.Text == s.Selected!.Text && editor.ActualWidth > 100 && editor.ActualHeight > 40, "Inline editor has no usable content area");
                editor.Text = "Текст внутри блока"; s.FinishInlineText(true); Require(s.Selected!.Text == "Текст внутри блока" && layer.GetAdorners(s) == null, "Inline editor did not close or lost its text");
            }
            finally { s.FinishInlineText(false); window.Close(); }
        });
    }
}
