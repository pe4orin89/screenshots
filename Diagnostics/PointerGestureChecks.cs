using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class PointerGestureChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static bool Near(Point a, Point b) => (a - b).Length < .001;
    private static DrawingSurface Scene(bool rectangle = false)
    {
        var s = new DrawingSurface(); s.SetDocument(SelfTest.MakeSample(640, 400), rectangle ? new[] { new Annotation { Tool = EditorTool.Rectangle, X = 100, Y = 100, EndX = 240, EndY = 200 } } : null); return s;
    }
    private static void Down(DrawingSurface s, Point p, ModifierKeys modifiers = ModifierKeys.None, int clicks = 1) => Require(s.BeginPointerInteraction(p, modifiers, clicks, false), "Pointer down was not accepted");
    private static void Up(DrawingSurface s, Point p, ModifierKeys modifiers = ModifierKeys.None) => s.CompletePointerInteraction(p, modifiers);
    private static void Click(DrawingSurface s, Point p, ModifierKeys modifiers = ModifierKeys.None) { Down(s, p, modifiers); Up(s, p, modifiers); }
    private static void Drag(DrawingSurface s, Point a, Point b, ModifierKeys modifiers = ModifierKeys.None) { Down(s, a, modifiers); s.UpdatePointerInteraction(b, modifiers); Up(s, b, modifiers); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("A click or sub-threshold jitter selects and deselects with every drag tool without creating objects, edits or undo entries at any zoom", () =>
        {
            foreach (EditorTool tool in Enum.GetValues<EditorTool>().Where(DrawingSurface.IsDragTool)) foreach (double zoom in new[] { .25, .66, 1, 2, 4, 8 })
            {
                var s = Scene(true); s.Tool = tool; s.Zoom = zoom; var original = s.Objects.Single(); var image = s.Image; int changes = 0; s.DocumentChanged += () => changes++; double scale = zoom * VisualTreeHelper.GetDpi(s).DpiScaleX; var p = new Point(170, 150); var jitter = p + new Vector(4.8 / scale, 0);
                Down(s, p); Require(s.Objects.Count == 1 && s.Selected == null && s.IsGestureActive, "Pressing created or selected an object before the gesture was known: " + tool);
                for (int i = 0; i < 4; i++) s.UpdatePointerInteraction(i % 2 == 0 ? jitter : p, ModifierKeys.None); Up(s, jitter);
                Require(s.Objects.Count == 1 && s.Selected?.Id == original.Id && original.Transform == null && !s.CanUndo && changes == 0 && ReferenceEquals(image, s.Image) && s.Tool == tool && !s.IsGestureActive, "Click or jitter changed the document: " + tool + " at " + zoom);
                Down(s, p); s.UpdatePointerInteraction(jitter, ModifierKeys.None); Up(s, jitter); Require(original.Transform == null && !s.CanUndo && changes == 0, "A selected object moved because of hand jitter");
                Click(s, new Point(410, 310)); Require(s.SelectionCount == 0 && s.Objects.Count == 1 && changes == 0 && !s.CanUndo && s.Tool == tool, "Clicking empty image space created a mark or changed the tool");
                s.Select(original); Click(s, new Point(-40, -30)); Require(s.SelectionCount == 0 && !s.IsGestureActive && !s.CanUndo, "Empty workspace clicks cannot deselect an object");
            }
        });
        check("Dragging creates one editable annotation, keeps the tool active, and handles a second drag and a fast mouse release correctly", () =>
        {
            foreach (EditorTool tool in new[] { EditorTool.Arrow, EditorTool.Line, EditorTool.Rectangle, EditorTool.Ellipse, EditorTool.Pen, EditorTool.Highlight, EditorTool.Pixelate, EditorTool.Blur, EditorTool.Spotlight, EditorTool.Magnify, EditorTool.ProcessBlock })
            {
                var s = Scene(); s.Tool = tool; s.TextEditRequested += () => s.BeginInlineText(false); int changes = 0; s.DocumentChanged += () => changes++; var a = new Point(25, 30); var b = new Point(190, 135);
                Down(s, a); s.UpdatePointerInteraction(b, ModifierKeys.None); Require(s.Objects.Count == 1 && !s.CanUndo && changes == 0, "Drawing preview was not deferred or already committed: " + tool); Up(s, b); if (s.IsTextEditing) s.FinishInlineText(true);
                Require(s.Objects.Single().Tool == tool && s.Selected?.Tool == tool && s.Tool == tool && s.ExportSession().Undo.Count == 1 && changes == 1 && !s.IsGestureActive, "A completed drawing changed the tool or its undo transaction: " + tool);
                Down(s, new Point(350, 230)); Up(s, new Point(540, 340)); if (s.IsTextEditing) s.FinishInlineText(true); Require(s.Objects.Count == 2 && s.ExportSession().Undo.Count == 2 && s.Tool == tool && !s.IsGestureActive, "A second or fast drag did not use the same tool: " + tool);
                s.Undo(); Require(s.Objects.Count == 1, "Undo did not remove only the last drawing"); s.Redo(); Require(s.Objects.Count == 2, "Redo lost a drawing");
            }
        });
        check("The drawing threshold stays at five screen pixels across zooms and degenerate off-image drags add no dirty state or history", () =>
        {
            foreach (double zoom in new[] { .25, .66, 1, 2, 4, 8 })
            {
                var s = Scene(); s.Tool = EditorTool.Line; s.Zoom = zoom; double scale = zoom * VisualTreeHelper.GetDpi(s).DpiScaleX; var p = new Point(50, 50); Down(s, p); s.UpdatePointerInteraction(p + new Vector(4.9 / scale, 0), ModifierKeys.None); Require(s.Objects.Count == 0, "Drawing began before five screen pixels"); s.UpdatePointerInteraction(p + new Vector(5.1 / scale, 0), ModifierKeys.None); Require(s.Objects.Count == 1, "Drawing did not begin after five screen pixels"); Up(s, p + new Vector(5.1 / scale, 0)); Require(s.Objects.Count == 1 && s.ExportSession().Undo.Count == 1, "A high-zoom drawing was discarded");
            }
            foreach (EditorTool tool in new[] { EditorTool.Arrow, EditorTool.Line, EditorTool.Pen, EditorTool.Rectangle })
            {
                var s = Scene(); s.Tool = tool; int changes = 0; s.DocumentChanged += () => changes++; var p = new Point(639, 399); Drag(s, p, new Point(700, 450)); Require(s.Objects.Count == 0 && changes == 0 && !s.CanUndo && !s.IsGestureActive, "A drag entirely beyond an image edge created a dirty dot: " + tool);
            }
        });
        check("Unselected objects allow drawing over them; selected objects and groups move without switching tools or accumulating transforms", () =>
        {
            var s = Scene(true); s.Tool = EditorTool.Arrow; var rectangle = s.Objects.Single(); var original = s.Bounds(rectangle); Drag(s, new Point(170, 150), new Point(330, 260)); var arrow = s.Selected!;
            Require(s.Objects.Count == 2 && arrow.Tool == EditorTool.Arrow && s.Bounds(rectangle) == original && Near(new Point(arrow.X, arrow.Y), new Point(170, 150)), "Dragging on an unselected object moved it instead of drawing");
            var point = new Point(250, 205); var bounds = s.Bounds(arrow); int undo = s.ExportSession().Undo.Count; Drag(s, point, point + new Vector(25, -10)); Require(Near(s.Bounds(arrow).TopLeft, bounds.TopLeft + new Vector(25, -10)) && s.ExportSession().Undo.Count == undo + 1 && s.Tool == EditorTool.Arrow, "A selected object cannot move with a drawing tool active");
            Click(s, new Point(125, 145)); Click(s, new Point(275, 195), ModifierKeys.Control); Require(s.SelectionCount == 2, "Ctrl-click cannot form a group while a drawing tool is active"); var before = s.SelectedObjects.Select(s.Bounds).ToArray(); undo = s.ExportSession().Undo.Count; Drag(s, new Point(125, 145), new Point(145, 170)); var after = s.SelectedObjects.Select(s.Bounds).ToArray(); Require(after.Zip(before, (a, b) => Near(a.TopLeft, b.TopLeft + new Vector(20, 25))).All(v => v) && s.ExportSession().Undo.Count == undo + 1 && s.Tool == EditorTool.Arrow, "Moving a group drew an extra arrow or created multiple undo entries");
            var pixels = PrototypeService.Pixels(s.RenderBitmap()); s.Undo(); s.Redo(); Require(PrototypeService.Pixels(s.RenderBitmap()).SequenceEqual(pixels), "Group movement undo/redo changed pixels"); Storage.SaveImage(s.RenderBitmap(), Path.Combine(root, "pointer-group.png"));
            s.Select(null); undo = s.ExportSession().Undo.Count; Drag(s, new Point(10, 10), new Point(620, 375), ModifierKeys.Control); Require(s.SelectionCount == 2 && s.ExportSession().Undo.Count == undo && s.Objects.Count == 2, "Ctrl-drag selection drew a new object or modified undo");
            Down(s, new Point(10, 360), ModifierKeys.Control); s.UpdatePointerInteraction(new Point(200, 390), ModifierKeys.Control); s.CancelGesture(); Require(s.SelectionCount == 2 && s.ExportSession().Undo.Count == undo, "Cancelling a marquee lost the previous group");
        });
        check("Esc, capture loss, changing tools and changing documents cancel pending or active drawings without committing preview objects", () =>
        {
            foreach (EditorTool tool in new[] { EditorTool.Arrow, EditorTool.Pen, EditorTool.Blur, EditorTool.ProcessBlock }) foreach (bool promote in new[] { false, true })
            {
                var s = Scene(true); s.Tool = tool; s.Select(s.Objects[0]); var id = s.Selected!.Id; var pixels = PrototypeService.Pixels(s.RenderBitmap()); int changes = 0; s.DocumentChanged += () => changes++;
                Down(s, new Point(350, 230)); if (promote) s.UpdatePointerInteraction(new Point(510, 350), ModifierKeys.None); s.CancelGesture(); Require(s.Objects.Count == 1 && s.Selected?.Id == id && !s.CanUndo && changes == 0 && !s.IsGestureActive && PrototypeService.Pixels(s.RenderBitmap()).SequenceEqual(pixels), "Cancelling a drawing did not restore the previous state");
                Down(s, new Point(350, 230)); if (promote) s.UpdatePointerInteraction(new Point(510, 350), ModifierKeys.None); s.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = Mouse.LostMouseCaptureEvent }); Require(s.Objects.Count == 1 && !s.IsGestureActive && !s.CanUndo && changes == 0, "Capture loss left a stuck drawing");
                Down(s, new Point(350, 230)); if (promote) s.UpdatePointerInteraction(new Point(510, 350), ModifierKeys.None); s.Tool = EditorTool.Line; Require(s.Objects.Count == 1 && !s.IsGestureActive && !s.CanUndo && changes == 0, "Changing tools committed an incomplete annotation");
                Down(s, new Point(350, 230)); s.SetDocument(SelfTest.MakeSample(300, 200)); Require(s.Objects.Count == 0 && !s.IsGestureActive && !s.CanUndo && s.Image!.PixelWidth == 300, "A pending gesture survived a document change");
            }
        });
        check("Crop, copy-region selection and strip removal require dragging, preserve their active tool and commit only their own operation", () =>
        {
            var crop = Scene(); crop.Tool = EditorTool.Crop; var image = crop.Image; Click(crop, new Point(40, 50)); Require(ReferenceEquals(crop.Image, image) && !crop.CanUndo, "A click cropped the screenshot"); Drag(crop, new Point(20, 30), new Point(300, 200)); Require(crop.Image!.PixelWidth == 280 && crop.Image.PixelHeight == 170 && crop.ExportSession().Undo.Count == 1 && crop.Tool == EditorTool.Crop, "Crop did not remain a drag operation"); crop.Undo(); Require(crop.Image!.PixelWidth == 640, "Crop undo failed");
            var region = Scene(); region.Tool = EditorTool.RegionSelect; int events = 0; region.RegionSelected += _ => events++; Drag(region, new Point(50, 60), new Point(230, 150)); var area = region.RegionSelection; Require(area == new Rect(50, 60, 180, 90) && events == 1 && !region.CanUndo && region.Tool == EditorTool.RegionSelect, "Region selection changed the document or tool"); Down(region, new Point(350, 200)); region.UpdatePointerInteraction(new Point(520, 340), ModifierKeys.None); region.CancelGesture(); Require(region.RegionSelection == area && events == 1, "Cancelling a new region lost the old region or fired a completion event");
            var strip = Scene(); strip.Tool = EditorTool.RemoveStrip; Click(strip, new Point(40, 50)); Require(strip.Image!.PixelHeight == 400 && !strip.CanUndo, "A click removed pixels"); Drag(strip, new Point(20, 50), new Point(620, 100)); Require(strip.Image!.PixelHeight == 350 && strip.ExportSession().Undo.Count == 1 && strip.Tool == EditorTool.RemoveStrip, "Strip removal did not complete as one drag action");
        });
        check("Text, numbered steps and eyedropper keep click actions, while double-click edits existing text or blocks with any drawing tool active", () =>
        {
            var steps = Scene(); steps.Tool = EditorTool.Step; Down(steps, new Point(100, 90)); steps.UpdatePointerInteraction(new Point(200, 150), ModifierKeys.None); Up(steps, new Point(200, 150)); Down(steps, new Point(310, 260), clicks: 2); Up(steps, new Point(310, 260)); Require(steps.Objects.Count == 2 && steps.Objects.Select(a => a.Number).SequenceEqual(new[] { 1, 2 }) && steps.Tool == EditorTool.Step, "Step placement now requires dragging or produces extra numbers");
            var picker = Scene(); picker.Tool = EditorTool.Eyedropper; string? color = null; picker.ColorPicked += value => color = value; Click(picker, new Point(32, 45)); Require(color != null && picker.Objects.Count == 0 && !picker.CanUndo && picker.Tool == EditorTool.Eyedropper && !picker.IsGestureActive, "Eyedropper no longer samples on a click");
            var text = Scene(); text.Tool = EditorTool.Text; int requests = 0; text.TextEditRequested += () => { requests++; text.BeginInlineText(false); }; Down(text, new Point(30, 35)); Require(text.IsTextEditing && text.Selected?.Text == "", "Text click did not create an inline caret"); text.UpdateTextDraft("Hello"); text.FinishInlineText(true); Require(text.Objects.Count == 1 && text.ExportSession().Undo.Count == 1, "Text entry is not one undo operation");
            text.Tool = EditorTool.Arrow; text.Select(null); var bounds = text.Bounds(text.Objects[0]); var centre = new Point(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2); Click(text, centre); Require(requests == 1 && !text.IsTextEditing && text.Tool == EditorTool.Arrow && text.Objects.Count == 1, "Clicking text created an arrow or immediately edited it"); Down(text, centre, clicks: 2); Require(requests == 2 && text.IsTextEditing && text.Objects.Count == 1 && text.Tool == EditorTool.Arrow, "Double-click cannot edit text without switching tools"); text.FinishInlineText(true);
            text.Add(new Annotation { Tool = EditorTool.ProcessBlock, X = 280, Y = 150, EndX = 470, EndY = 250, Text = "Process" }); text.Tool = EditorTool.Ellipse; text.Select(null); Down(text, new Point(370, 200), clicks: 2); Require(requests == 3 && text.IsTextEditing && text.Objects.Count == 2 && text.Selected?.Tool == EditorTool.ProcessBlock && text.Tool == EditorTool.Ellipse, "Double-click created a new shape over a process block"); text.FinishInlineText(true);
        });
        check("Re-selecting the current toolbar tool clears selection so drawing can start on an existing object", () =>
        {
            var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Arrow); var s = (DrawingSurface)window.FindName("Surface"); s.Add(new Annotation { Tool = EditorTool.Arrow, X = 80, Y = 80, EndX = 280, EndY = 180, Thickness = 6 }); var original = s.Objects[0]; var bounds = s.Bounds(original); var tools = (StackPanel)window.FindName("ToolsPanel"); var button = tools.Children.OfType<ToggleButton>().Single(b => Equals(b.Tag, EditorTool.Arrow)); button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Require(s.SelectionCount == 0 && s.Tool == EditorTool.Arrow && button.IsChecked == true, "Re-selecting a tool left its old object selected");
                Drag(s, new Point(180, 130), new Point(410, 280)); Require(s.Objects.Count == 2 && s.Bounds(original) == bounds && s.Tool == EditorTool.Arrow && button.IsChecked == true, "The toolbar drawing tool did not remain active");
                s.Select(s.Objects[0]); Require(s.SelectionCursorAt(new Point(170, 125)) == Cursors.SizeAll, "Selected body does not advertise moving"); s.Select(null); Require(s.SelectionCursorAt(new Point(500, 330)) == Cursors.Cross, "Empty space does not advertise drawing");
            }
            finally { window.DisposeRenderPreview(); }
        });
        check("Block ports, reconnection endpoints and visible object handles remain direct gestures with drawing tools active", () =>
        {
            var s = Scene(); var a = new Annotation { Tool = EditorTool.ProcessBlock, X = 80, Y = 80, EndX = 220, EndY = 180, Text = "A" }; var b = new Annotation { Tool = EditorTool.ProcessBlock, X = 360, Y = 80, EndX = 500, EndY = 180, Text = "B" }; var c = new Annotation { Tool = EditorTool.ProcessBlock, X = 360, Y = 240, EndX = 500, EndY = 340, Text = "C" }; s.SetDocument(s.Image!, new[] { a, b, c }); a = s.Objects[0]; b = s.Objects[1]; c = s.Objects[2]; s.Tool = EditorTool.ProcessBlock;
            Click(s, s.PortPosition(a, BlockPort.Right)); Require(s.Objects.Count == 3 && !s.CanUndo && !s.IsGestureActive, "Clicking a port created a connection without a drag"); Drag(s, s.PortPosition(a, BlockPort.Right), s.PortPosition(b, BlockPort.Left)); var edge = s.Objects.Single(x => x.Tool == EditorTool.ProcessConnector); Require(edge.SourceBlockId == a.Id && edge.TargetBlockId == b.Id && s.ExportSession().Undo.Count == 1 && s.Tool == EditorTool.ProcessBlock, "Port dragging created a block or an unbound connection");
            s.Tool = EditorTool.Ellipse; s.Select(null); Click(s, new Point(290, 130)); Require(s.Selected?.Id == edge.Id, "A connection cannot be selected with a shape tool active"); Drag(s, s.PortPosition(a, BlockPort.Right), s.PortPosition(c, BlockPort.Left)); Require(edge.SourceBlockId == c.Id && edge.TargetBlockId == b.Id && s.Objects.Count == 4 && s.ExportSession().Undo.Count == 2 && s.Tool == EditorTool.Ellipse, "Endpoint dragging cannot reconnect with a drawing tool active");
            var resize = Scene(true); resize.Tool = EditorTool.Blur; resize.Select(resize.Objects[0]); var grip = resize.SelectionHandle(4); Drag(resize, grip, grip + new Vector(60, 35)); Require(resize.Objects.Count == 1 && resize.ExportSession().Undo.Count == 1 && resize.SelectionSize.Width > 195 && resize.SelectionSize.Height > 130 && resize.Tool == EditorTool.Blur, "A visible resize grip drew a blur area");
            var arrowSurface = Scene();
            var arrow = new Annotation { Tool = EditorTool.Arrow, X = 80, Y = 80, EndX = 320, EndY = 160, ArrowControl1 = new Point(120, 220), ArrowControl2 = new Point(260, 20), Thickness = 6 };
            arrowSurface.SetDocument(arrowSurface.Image!, new[] { arrow });
            arrow = arrowSurface.Objects[0]; arrowSurface.Tool = EditorTool.Rectangle; arrowSurface.Select(arrow);
            var bend = AnnotationGeometry.ArrowPoint(arrow, 1d / 3);
            Click(arrowSurface, bend);
            Require(!arrowSurface.CanUndo && arrow.ArrowControl1 == new Point(120, 220), "Clicking an arrow grip changed the curve");
            var target = bend + new Vector(20, 15);
            Drag(arrowSurface, bend, target);
            Require(Near(AnnotationGeometry.ArrowPoint(arrow, 1d / 3), target) && arrow.ArrowControl2 == new Point(260, 20) &&
                arrowSurface.Objects.Count == 1 && arrowSurface.ExportSession().Undo.Count == 1 && arrowSurface.Tool == EditorTool.Rectangle,
                "The on-curve grip did not follow the pointer or bent the wrong part of the arrow");
        });
        check("Screenshot grips follow the rotated image edges and Shift resizes from the opposite corner", () =>
        {
            var surface = Scene();
            var screenshot = new Annotation
            {
                Tool = EditorTool.Image, IsScreenshotLayer = true, Angle = 24,
                X = 120, Y = 90, EndX = 320, EndY = 210,
                ImagePng = AnnotationAssets.Encode(SelfTest.MakeSample(200, 120))
            };
            surface.SetDocument(surface.Image!, new[] { screenshot });
            surface.Zoom = 2;
            screenshot = surface.Objects.Single();
            surface.Tool = EditorTool.Select;
            surface.Select(screenshot);
            var matrix = AnnotationTransforms.Full(screenshot);
            Point[] edge = [new(120, 90), new(220, 90), new(320, 90), new(320, 150),
                new(320, 210), new(220, 210), new(120, 210), new(120, 150)];
            Require(edge.Select(matrix.Transform).Select((point, i) => Near(surface.SelectionHandle(i), point)).All(value => value),
                "An image grip was offset from its rotated edge");
            matrix.Invert();
            Require(new Rect(120, 90, 200, 120).Contains(matrix.Transform(surface.SelectionHandle(8))),
                "The rotation grip was outside the screenshot");

            var anchor = surface.SelectionHandle(0);
            var grip = surface.SelectionHandle(4);
            var target = anchor + 1.25 * (grip - anchor);
            Drag(surface, grip, target, ModifierKeys.Shift);
            Require(Near(surface.SelectionHandle(0), anchor) && Near(surface.SelectionHandle(4), target) &&
                Math.Abs(surface.SelectionSize.Width / surface.SelectionSize.Height - 200d / 120) < .001 &&
                surface.ExportSession().Undo.Count == 1, "Shift resize lost the opposite anchor, proportions, or undo");
            surface.Undo();
            Require(Near(surface.SelectionHandle(4), grip), "Undo did not restore the image grips");
        });
        check("The screenshot command selects the visible raster inside a larger transparent canvas", () =>
        {
            var editor = new MainWindow(true, true);
            try
            {
                editor.PrepareRenderPreview(SelfTest.MakeSample(200, 120), EditorTool.Select);
                var surface = (DrawingSurface)editor.FindName("Surface");
                surface.ResizeCanvas(461, 321, 66, 50);
                surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = 330, Y = 210, EndX = 420, EndY = 270 });
                var markup = surface.Objects.Single();
                var before = PrototypeService.Pixels(surface.RenderBitmap());
                ((MenuItem)editor.FindName("ScreenshotTransformMenuItem")).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                Require(surface.Selected is { IsScreenshotLayer: true, ImagePng: byte[] png } &&
                    AnnotationAssets.Decode(png).PixelWidth == 200 && AnnotationAssets.Decode(png).PixelHeight == 120,
                    "The screenshot layer included the transparent canvas padding");
                var start = new Point(66, 50);
                var bottomRight = new Point(266, 170);
                Require(Near(surface.SelectionHandle(0), start) && Near(surface.SelectionHandle(4), bottomRight) &&
                    PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(before), "Selection moved or clipped the screenshot");

                Drag(surface, bottomRight, new Point(316, 200), ModifierKeys.Shift);
                Require(Near(surface.SelectionHandle(0), start) && Near(surface.SelectionHandle(4), new Point(316, 200)) &&
                    surface.Image!.PixelWidth == 461 && surface.Image.PixelHeight == 321 &&
                    markup.X == 330 && markup.Y == 210 && markup.Transform == null,
                    "Resizing the screenshot changed the canvas, moved the markup, or lost the anchor");
                surface.Undo();
                Require(Near(surface.SelectionHandle(4), bottomRight) &&
                    PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(before), "Undo did not restore the screenshot and canvas");
            }
            finally { editor.DisposeRenderPreview(); }
        });
        check("Saved padded screenshot layers use their visible edges through existing scale, rotation and undo", () =>
        {
            var surface = Scene();
            var sample = SelfTest.MakeSample(200, 120);
            var padded = ImageOperations.Render(400, 280, dc => dc.DrawImage(sample, new Rect(37, 29, 200, 120)));
            var canvas = ImageOperations.Render(640, 400, _ => { });
            var screenshot = new Annotation
            {
                Tool = EditorTool.Image, IsScreenshotLayer = true, Angle = 16,
                X = 24, Y = 20, EndX = 424, EndY = 300,
                Transform = AffineTransform.From(new Matrix(.72, 0, 0, .60, 70, 38)),
                ImagePng = AnnotationAssets.Encode(padded)
            };
            surface.SetDocument(canvas, new[] { screenshot });
            var before = PrototypeService.Pixels(surface.RenderBitmap());
            string path = Path.Combine(root, "padded-screenshot-layer.shot");
            ProjectFile.Save(path, surface.Snapshot());
            var saved = ProjectFile.Load(path);
            var full = AnnotationTransforms.Full(screenshot);
            surface.RestoreSession(new EditorSessionState
            {
                Document = saved, SelectedId = screenshot.Id,
                SelectionFrame = SelectionFrameState.From(new Rect(24, 20, 400, 280), full)
            });
            var anchor = full.Transform(new Point(61, 49));
            var edge = full.Transform(new Point(261, 169));
            Require(Near(surface.SelectionHandle(0), anchor) && Near(surface.SelectionHandle(4), edge),
                "A saved selection frame restored the padded rectangle");
            Require(surface.SelectScreenshotLayer() && surface.Selected?.Id == screenshot.Id && !surface.CanUndo &&
                PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(before), "Selecting the saved layer rewrote the document");

            var initialSize = surface.SelectionSize;
            var end = anchor + (edge - anchor) * 1.25;
            Drag(surface, edge, end, ModifierKeys.Shift);
            Require(Near(surface.SelectionHandle(0), anchor) && Near(surface.SelectionHandle(4), end) &&
                Math.Abs(surface.SelectionSize.Width / surface.SelectionSize.Height - initialSize.Width / initialSize.Height) < .001 &&
                surface.ExportSession().Undo.Count == 1, "Shift resize used the padded rectangle");
            surface.Undo();
            Require(Near(surface.SelectionHandle(4), edge) &&
                PrototypeService.Pixels(surface.RenderBitmap()).SequenceEqual(before), "Undo lost the original padded asset or transform");
        });
    }
}
