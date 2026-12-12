using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Screenshots.Mac.Core;
using SkiaSharp;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    internal async Task CheckLiveCanvasOptions(string report)
    {
        var rectangle = new Mark { Tool = Tool.Rectangle, X = 40, Y = 48, EndX = 160, EndY = 134, Thickness = 2, Color = "#FF25384E" };
        var text = new Mark { Tool = Tool.Text, X = 204, Y = 65, Text = "Live type", FontSize = 19, Color = "#FF25384E", Fill = "#FFF5D69F" };
        var arrow = new Mark { Tool = Tool.Arrow, X = 342, Y = 246, EndX = 224, EndY = 188, Thickness = 4 };
        var step = new Mark { Tool = Tool.Step, X = 398, Y = 200, Number = 7, FontSize = 38, TextOutlineWidth = 6 };
        var document = new Document { Width = 460, Height = 320, Objects = { rectangle, text, arrow, step } };

        static void Require(bool ok, string error)
        {
            if (!ok) throw new InvalidOperationException(error);
        }
        byte[] Paint()
        {
            using var rendered = new RenderTargetBitmap(new PixelSize((int)scene.Width, (int)scene.Height), new Vector(96, 96));
            rendered.Render(scene);
            using var stream = new MemoryStream();
            rendered.Save(stream);
            return stream.ToArray();
        }
        SKColor StrokePixel()
        {
            using var image = SKBitmap.Decode(Paint());
            return image.GetPixel(100, 53);
        }
        void Select(Mark mark)
        {
            document.SelectedId = mark.Id;
            Rebuild();
            UpdateLayout();
        }
        Button OptionAnchor(Button fullSize) => toolOptionsAction.IsVisible ? toolOptionsAction : fullSize;

        AddDocument(document);
        ChooseTool(Tool.Select);
        Fit();
        UpdateLayout();
        try
        {
            Select(rectangle);
            var originalPixel = StrokePixel();
            var flyout = ShapeOptions(OptionAnchor(form));
            var controls = (Control)flyout.Content!;
            controls.GetVisualDescendants().OfType<Slider>().Single(slider =>
                AutomationProperties.GetName(slider) == Words.T("Thickness")).Value = 18;
            await Task.Delay(130);
            Require(StrokePixel() != originalPixel && rectangle.Thickness == 2 && !document.CanUndo,
                "The shape slider must preview on the canvas without changing undo history.");
            flyout.Hide();
            await Task.Delay(130);
            Require(StrokePixel() == originalPixel && !document.CanUndo, "Closing shape options must cancel the preview.");

            var beforeShadow = Paint();
            flyout = ShapeOptions(OptionAnchor(form));
            controls = (Control)flyout.Content!;
            var shadow = controls.GetVisualDescendants().OfType<ShadowEditor>().Single();
            shadow.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;
            await Task.Delay(120);
            var dial = shadow.GetVisualDescendants().OfType<ShadowOffsetDial>().Single();
            dial.PickAt(new Point(dial.Bounds.Width, 0));
            Require(dial.Offset == new Vector(48, -48), "The shadow dial cannot reach the diagonal.");
            dial.PickAt(new Rect(dial.Bounds.Size).Center);
            Require(dial.Offset == default, "The shadow dial cannot reset its offset.");
            dial.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right });
            dial.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Up, KeyModifiers = KeyModifiers.Shift });
            Require(dial.Offset == new Vector(1, -5), "Shadow keyboard nudges must use one and five pixel steps.");
            using (var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true))
            {
                var start = new Rect(dial.Bounds.Size).Center;
                var end = start + new Vector(15, 16);
                var press = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
                var move = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
                var release = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
                dial.RaiseEvent(new PointerPressedEventArgs(dial, pointer, dial, start, 1, press, KeyModifiers.None));
                dial.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, dial, pointer, dial, end, 2, move, KeyModifiers.None));
                Require(pointer.Captured == dial && dial.Offset is { X: > 0, Y: > 0 }, "Dragging the shadow dial must follow the pointer.");
                dial.RaiseEvent(new PointerReleasedEventArgs(dial, pointer, dial, end, 3, release, KeyModifiers.None, MouseButton.Left));
                Require(pointer.Captured == null, "The dial must release the pointer.");
            }
            var opacity = shadow.GetVisualDescendants().OfType<Slider>().Single(slider =>
                AutomationProperties.GetName(slider) == Words.T("Opacity"));
            opacity.Value = 0;
            await Task.Delay(100);
            Require(Paint().SequenceEqual(beforeShadow), "A fully transparent shadow still affects the canvas.");
            opacity.Value = 60;
            shadow.GetVisualDescendants().OfType<Button>().Single(button =>
                AutomationProperties.GetName(button) == Words.T("Shadow colour")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(150);
            var desktop = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
            var picker = desktop.Windows.Single(dialog => dialog.IsVisible && dialog.Title == Words.T("Shadow colour"));
            picker.GetVisualDescendants().OfType<TextBox>().Single(field => AutomationProperties.GetName(field) == "HEX").Text = "#AA2408";
            await Task.Delay(120);
            picker.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Apply")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(130);
            Require(flyout.IsOpen && shadow.Settings is { Enabled: true, Color: "#99AA2408", OffsetX: > 0, OffsetY: > 0 }
                && !beforeShadow.SequenceEqual(Paint()) && rectangle.Shadow == null && !document.CanUndo,
                $"Shadow colour and opacity must preview together. Open: {flyout.IsOpen}, settings: {shadow.Settings}.");
            CaptureUi(controls.GetVisualAncestors().OfType<FlyoutPresenter>().First(), $"{report}-shadow-options.png");
            CaptureUi(this, $"{report}-shadow-canvas.png");
            var beforePicker = Paint();
            shadow.GetVisualDescendants().OfType<Button>().Single(button =>
                AutomationProperties.GetName(button) == Words.T("Shadow colour")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(120);
            picker = desktop.Windows.Single(dialog => dialog.IsVisible && dialog.Title == Words.T("Shadow colour"));
            picker.Close();
            await Task.Delay(120);
            Require(flyout.IsOpen && Paint().SequenceEqual(beforePicker), "Dismissing the colour picker lost the draft shadow.");
            controls.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Cancel")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            Require(Paint().SequenceEqual(beforeShadow) && !document.CanUndo, "Cancel kept the preview shadow.");
            flyout = ShapeOptions(OptionAnchor(form));
            controls = (Control)flyout.Content!;
            shadow = controls.GetVisualDescendants().OfType<ShadowEditor>().Single();
            shadow.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;
            shadow.GetVisualDescendants().OfType<Slider>().Single(slider =>
                AutomationProperties.GetName(slider) == Words.T("Spread")).Value = 9;
            controls.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Apply")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(document.CanUndo && document.Selected?.Shadow is { Enabled: true, Spread: 9 } &&
                preferences.For(Tool.Rectangle).Shadow == null, "Applying a shadow must change only the selected object.");
            document.Undo();
            Rebuild();
            Require(!document.CanUndo && document.Selected?.Shadow == null, "Undo did not remove the entire shadow.");
            Console.WriteLine("PASS shadow dial, nested colour picker, live opacity, Cancel, Apply and single-step undo.");

            Select(text);
            byte[] originalText = Paint();
            flyout = ShowTextOptions(OptionAnchor(textOptions));
            controls = (Control)flyout.Content!;
            var sliders = controls.GetVisualDescendants().OfType<Slider>().ToArray();
            var size = sliders.Single(slider => AutomationProperties.GetName(slider) == Words.T("Font size"));
            var softness = sliders.Single(slider => AutomationProperties.GetName(slider) == Words.T("Text softness"));
            size.Value = 42;
            await Task.Delay(130);
            byte[] largerText = Paint();
            Require(!largerText.SequenceEqual(originalText) && text.FontSize == 19 && !document.CanUndo,
                "The font size slider must change the actual canvas before applying.");
            softness.Value = 2;
            await Task.Delay(130);
            byte[] softText = Paint();
            Require(!softText.SequenceEqual(largerText) && text.TextBlurRadius == 0 && !document.CanUndo,
                "Softness must repaint the canvas without committing a change.");
            CaptureUi(this, $"{report}-live-font-preview.png");
            controls.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Apply")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            Require(document.Selected is { FontSize: 42, TextBlurRadius: 2 } && document.CanUndo,
                "Apply must store the exact preview settings.");
            document.Undo();
            Rebuild();
            Require(document.Selected is { FontSize: 19, TextBlurRadius: 0 } && !document.CanUndo,
                "One undo must restore both text slider values.");

            flyout = ShowColours(OptionAnchor(colour));
            controls = (Control)flyout.Content!;
            var noBackground = controls.GetVisualDescendants().OfType<Button>()
                .Single(button => Equals(button.Content, Words.T("No background")));
            noBackground.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            Require(document.Selected is Mark transparent && transparent.Color == text.Color &&
                RenderEngine.Color(transparent.Fill).Alpha == 0 && document.CanUndo && !Paint().SequenceEqual(originalText),
                "The quick text background control clears only the fill and updates the canvas.");
            flyout.Hide();
            document.Undo();
            Rebuild();
            Require(document.Selected?.Fill == text.Fill && !document.CanUndo, "One undo must restore the text background.");

            Select(document.Objects.Single(mark => mark.Id == step.Id));
            byte[] plainNumber = Paint();
            flyout = ShowTextOptions(OptionAnchor(textOptions));
            controls = (Control)flyout.Content!;
            controls.GetVisualDescendants().OfType<CheckBox>().Single(box => Equals(box.Content, Words.T("Outline"))).IsChecked = true;
            await Task.Delay(130);
            Require(!Paint().SequenceEqual(plainNumber) && document.Selected?.TextOutline == false,
                "Toggling a step number outline previews the digit on the canvas.");
            controls.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Apply")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Require(document.Selected?.TextOutline == true, "Applying the step outline must store it on the number.");

            var editableArrow = document.Objects.Find(mark => mark.Id == arrow.Id)!;
            Select(editableArrow);
            var from = new Pt(editableArrow.EndX, editableArrow.EndY);
            var to = new Pt(190, 220);
            DragCanvas(from, to);
            Require(document.Selected?.Id == editableArrow.Id && Math.Abs(editableArrow.EndX - to.X) < .001 &&
                Math.Abs(editableArrow.EndY - to.Y) < .001, "The visible endpoint must resize an up-left arrow.");
            var controlsBefore = RenderEngine.ArrowControlPoints(editableArrow);
            var firstPoint = RenderEngine.ArrowPoint(editableArrow, 1d / 3);
            DragCanvas(firstPoint, firstPoint + new Pt(0, -32));
            Require(editableArrow.ArrowControl1 != controlsBefore.Control1 && editableArrow.ArrowControl2 == controlsBefore.Control2,
                "The first arrow handle changes its own control point.");
            var firstControl = editableArrow.ArrowControl1;
            var secondPoint = RenderEngine.ArrowPoint(editableArrow, 2d / 3);
            DragCanvas(secondPoint, secondPoint + new Pt(0, 25));
            Require(editableArrow.ArrowControl1 == firstControl && editableArrow.ArrowControl2 != controlsBefore.Control2,
                "The second arrow handle changes its own control point.");

            var padded = new Document
            {
                Width = 460, Height = 320, CanvasColor = "#FFE9EDF2",
                ImagePng = RenderEngine.Png(new Document { Width = 200, Height = 120, CanvasColor = "#FF537BBA" })
            };
            RenderEngine.ResizeCanvas(padded, 461, 321, 66, 50, padded.CanvasColor);
            AddDocument(padded);
            Fit();
            UpdateLayout();
            try
            {
                BeginScreenshotTransform();
                CaptureUi(this, $"{report}-screenshot-handles.png");
                DragCanvas(new Pt(266, 170), new Pt(310, 190));
                Require(padded.Selected is { IsScreenshotLayer: true } layer &&
                    Math.Abs(layer.X - 66) < .001 && Math.Abs(layer.Y - 50) < .001 &&
                    Math.Abs(layer.EndX - 310) < .001 && Math.Abs(layer.EndY - 190) < .001 &&
                    RenderEngine.ImageSize(layer.ImagePng!) == (200, 120),
                    "Screenshot handles must grip the visible image and keep padding out of its layer.");
            }
            finally { CloseTab(padded); }

            var fonts = new Document
            {
                Width = 660, Height = 400,
                Objects =
                {
                    new Mark { Tool = Tool.Text, X = 35, Y = 15, Text = "Aa", FontSize = 70 },
                    new Mark { Tool = Tool.ProcessBlock, X = 210, Y = 45, EndX = 480, EndY = 225, Text = "Aa", FontSize = 70 },
                    new Mark { Tool = Tool.Step, X = 494, Y = 294, Number = 7, FontSize = 70 }
                }
            };
            AddDocument(fonts);
            ChooseTool(Tool.Select);
            Fit();
            UpdateLayout();
            try
            {
                foreach (var mark in fonts.Objects)
                {
                    var layers = ShowLayers(layersAction);
                    ((Control)layers.Content!).GetVisualDescendants().OfType<ListBox>().Single().SelectedItem = mark;
                    layers.Hide();
                    Require(fonts.Selected == mark, "Selecting a text-bearing layer must expose its own font controls.");
                    byte[] before = Paint();
                    var settings = ShowTextOptions(OptionAnchor(textOptions));
                    var fontSize = ((Control)settings.Content!).GetVisualDescendants().OfType<Slider>().Single(slider =>
                        AutomationProperties.GetName(slider) == Words.T("Font size"));
                    fontSize.Value = 105;
                    await Task.Delay(85);
                    Require(!Paint().SequenceEqual(before) && mark.FontSize == 70 && !fonts.CanUndo,
                        $"The {mark.Tool} layer must preview font sizes above 70 without committing.");
                    settings.Hide();
                    await Task.Delay(55);
                }

                var block = fonts.Objects.Single(mark => mark.Tool == Tool.ProcessBlock);
                var blockDefault = preferences.For(Tool.ProcessBlock);
                fonts.SelectedId = block.Id;
                Rebuild();
                byte[] fixedText = Paint();
                var blockSettings = ShowTextOptions(OptionAnchor(textOptions));
                var blockControls = (Control)blockSettings.Content!;
                var autoFit = blockControls.GetVisualDescendants().OfType<CheckBox>().Single(box => Equals(box.Content, Words.T("Auto-fit text")));
                autoFit.IsChecked = true;
                await Task.Delay(90);
                Require(!fixedText.SequenceEqual(Paint()) && !block.AutoFitText && !fonts.CanUndo,
                    "Auto-fit previews the new process label size before applying.");
                CaptureUi(this, $"{report}-block-auto-fit.png");
                blockControls.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Apply")))
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                var fittedBlock = fonts.Selected!;
                var savedDefault = Preferences.Load(PlatformServices.SettingsPath).For(Tool.ProcessBlock);
                Require(fittedBlock.AutoFitText && fittedBlock.FontSize == 70 &&
                    savedDefault.AutoFitText == blockDefault.AutoFitText && savedDefault.FontSize == blockDefault.FontSize,
                    "Auto-fit changes only the selected block and preserves its manual size and the tool defaults.");
                Pt largeCorner = new(fittedBlock.EndX, fittedBlock.EndY);
                Pt smallCorner = new(345, 128);
                float large = RenderEngine.TextEditorMetrics(fittedBlock).Size;
                DragCanvas(largeCorner, smallCorner);
                float small = RenderEngine.TextEditorMetrics(fittedBlock).Size;
                Require(Math.Abs(fittedBlock.EndX - smallCorner.X) < .001 && small < large && fittedBlock.FontSize == 70,
                    "Shrinking the block reduces the fitted font size.");
                DragCanvas(smallCorner, largeCorner);
                Require(Math.Abs(RenderEngine.TextEditorMetrics(fittedBlock).Size - large) < .001,
                    "Expanding the block increases the fitted font size.");
                scene.BeginText(fittedBlock, false);
                var input = scene.InlineEditor!;
                double beforeTyping = input.FontSize;
                input.Text = "Отправить скриншот\nи дождаться ответа";
                await Task.Delay(65);
                Require(input.FontSize < beforeTyping, "Typing resizes the process label directly on the canvas.");
                scene.FinishText(true);
                Require(fittedBlock.Text.Split('\n').Length == 2 && RenderEngine.TextEditorMetrics(fittedBlock).Size < small,
                    "The inline editor and canvas agree on the new multiline label size.");
            }
            finally { CloseTab(fonts); }
        }
        finally
        {
            CloseTab(document);
            ChooseTool(Tool.Select);
            Fit();
        }
        Console.WriteLine("PASS live sliders, process block auto-fit, quick text background, step outline, arrow handles and screenshot content bounds.");
    }

    internal async Task CheckCanvasColourPreview(string report)
    {
        const string initial = "#FF537BBA", changed = "#FFB15A41";
        var document = new Document { Width = 510, Height = 310, CanvasColor = initial };
        byte[] raster = RenderEngine.Png(new Document { Width = 100, Height = 80, CanvasColor = "#FFE4E9EF" });
        document.Objects.Add(new Mark { Tool = Tool.Image, X = 18, Y = 20, EndX = 118, EndY = 100, ImagePng = raster, IsScreenshotLayer = true });
        var desktop = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;

        async Task<Window> FindDialog(string title)
        {
            for (int attempt = 0; attempt < 15; attempt++)
            {
                await Task.Delay(50);
                var window = desktop.Windows.FirstOrDefault(window => window.IsVisible && window.Title == Words.T(title));
                if (window != null) return window;
            }
            throw new InvalidOperationException($"The {title} dialog did not open.");
        }
        static void Click(Window window, string caption) => window.GetVisualDescendants().OfType<Button>()
            .Single(button => Equals(button.Content, Words.T(caption))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static Slider SliderFor(Window palette, string caption) => palette.GetVisualDescendants().OfType<Slider>()
            .Single(slider => AutomationProperties.GetName(slider) == Words.T(caption));
        static TextBox Hex(Window palette) => palette.GetVisualDescendants().OfType<TextBox>()
            .Single(box => AutomationProperties.GetName(box) == "HEX");

        void CheckPixels(string? expectedBackground, string? storedColour, bool canUndo = false)
        {
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)scene.Width, (int)scene.Height), new Vector(96, 96));
            bitmap.Render(scene);
            using var encoded = new MemoryStream();
            bitmap.Save(encoded);
            using var pixels = SKBitmap.Decode(encoded.ToArray());
            var background = pixels.GetPixel((int)(350 * scene.Zoom), (int)(210 * scene.Zoom));
            var photo = pixels.GetPixel((int)(60 * scene.Zoom), (int)(50 * scene.Zoom));
            bool backgroundMatches = expectedBackground == null
                ? background != RenderEngine.Color(initial) && background != RenderEngine.Color(changed)
                : background == RenderEngine.Color(expectedBackground);
            if (!backgroundMatches || photo != RenderEngine.Color("#FFE4E9EF") ||
                document.CanvasColor != storedColour || document.CanUndo != canUndo)
                throw new InvalidOperationException($"Canvas colour preview rendered {background}, expected {expectedBackground ?? "checkerboard"}, or changed the image or undo history.");
        }

        AddDocument(document);
        Fit();
        UpdateLayout();
        try
        {
            var settingsTask = CanvasSettings();
            var settings = await FindDialog("Canvas");
            Click(settings, "Colour");
            var palette = await FindDialog("Colour");
            SliderFor(palette, "Hue").Value = 25;
            await Task.Delay(110);
            string hueColour = Hex(palette).Text!;
            if (hueColour == initial) throw new InvalidOperationException("The hue slider did not change the draft colour.");
            CheckPixels(hueColour, initial);
            SliderFor(palette, "Opacity").Value = 0;
            await Task.Delay(110);
            CheckPixels(null, initial);
            Click(palette, "Cancel");
            await Task.Delay(110);
            CheckPixels(initial, initial);

            Click(settings, "Transparent");
            await Task.Delay(110);
            CheckPixels(null, initial);
            Click(settings, "Colour");
            palette = await FindDialog("Colour");
            Hex(palette).Text = changed;
            await Task.Delay(110);
            CheckPixels(changed, initial);
            CaptureUi(this, $"{report}-canvas-colour-live.png");
            Click(palette, "Apply");
            await Task.Delay(110);
            CheckPixels(changed, initial);
            Click(settings, "Cancel");
            await settingsTask;
            await Task.Delay(110);
            CheckPixels(initial, initial);

            settingsTask = CanvasSettings();
            settings = await FindDialog("Canvas");
            Click(settings, "Colour");
            palette = await FindDialog("Colour");
            Hex(palette).Text = changed;
            Click(palette, "Apply");
            await Task.Delay(110);
            Click(settings, "Apply");
            await settingsTask;
            CheckPixels(changed, changed, true);
            document.Undo();
            Rebuild();
            CheckPixels(initial, initial);
        }
        finally { CloseTab(document); }
        Console.WriteLine("PASS live canvas hue, opacity, HEX and transparency, nested Cancel, Apply and one-step undo.");
    }

    private void DragCanvas(Pt from, Pt to, KeyModifiers modifiers = KeyModifiers.None, KeyModifiers? releaseModifiers = null)
    {
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        Point SurfacePoint(Pt point) => scene.TranslatePoint(new Point(point.X * scene.Zoom, point.Y * scene.Zoom), this)!.Value;
        var press = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        var move = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
        var release = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
        scene.RaiseEvent(new PointerPressedEventArgs(scene, pointer, this, SurfacePoint(from), 1, press, modifiers));
        scene.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, scene, pointer, this, SurfacePoint(to), 2, move, modifiers));
        scene.RaiseEvent(new PointerReleasedEventArgs(scene, pointer, this, SurfacePoint(to), 3, release, releaseModifiers ?? modifiers, MouseButton.Left));
    }
}
