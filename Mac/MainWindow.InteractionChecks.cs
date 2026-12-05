using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private bool checkingLifetime;
    internal async Task CheckCanvasZoom(string report)
    {
        double previousWidth = Width;
        Width = MinWidth;
        await Task.Delay(120);
        var almostFits = new Document { Width = (int)viewport.Viewport.Width - 16, Height = 310 };
        var wide = new Document { Width = 1120, Height = 520, CanvasColor = "#FFDAE8FA" };

        async Task Show(Document document)
        {
            AddDocument(document);
            await Task.Delay(90);
            Fit();
            UpdateLayout();
        }
        async Task SelectZoom(string value)
        {
            zoomAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var menu = zoomAction.ContextMenu;
            if (menu?.IsOpen != true)
                throw new InvalidOperationException("The zoom button did not open its menu.");
            menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, value))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            await Dispatcher.UIThread.InvokeAsync(UpdateLayout, DispatcherPriority.Background);
        }
        void CheckZoomCaption(string value)
        {
            var text = new TextBlock { Text = value, FontSize = zoomCaption.FontSize, FontWeight = zoomCaption.FontWeight };
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var origin = zoomCaption.TranslatePoint(default, zoomAction)!.Value;
            var buttonOrigin = zoomAction.TranslatePoint(default, this)!.Value;
            var chevron = ((StackPanel)zoomAction.Content!).Children.OfType<EditorIcon>().Single();
            var arrowOrigin = chevron.TranslatePoint(default, zoomAction)!.Value;
            if (zoomCaption.Text != value || text.DesiredSize.Width > zoomCaption.Bounds.Width || origin.X < 0 ||
                origin.X + zoomCaption.Bounds.Width > arrowOrigin.X ||
                arrowOrigin.X + chevron.Bounds.Width > zoomAction.Bounds.Width ||
                buttonOrigin.X + zoomAction.Bounds.Width > ClientSize.Width)
                throw new InvalidOperationException($"The zoom button clips its caption or arrow at {value}.");
        }
        Point CanvasOrigin() => scene.TranslatePoint(default, viewport)!.Value;

        try
        {
            await Show(almostFits);
            await SelectZoom("100%");
            if (Math.Abs(scene.Zoom - 1) > .001 || CanvasOrigin().X < 1 ||
                CanvasOrigin().X + scene.Bounds.Width > viewport.Viewport.Width - 1)
                throw new InvalidOperationException($"A canvas that fits at 100% is clipped by the viewport. Zoom {scene.Zoom}, origin {CanvasOrigin()}, scene {scene.Bounds.Size}, viewport {viewport.Viewport}, offset {viewport.Offset}.");
            CloseTab(almostFits);

            await Show(wide);
            double viewportWidth = viewport.Viewport.Width;
            foreach (var (label, factor) in new[] { ("100%", 1d), ("150%", 1.5), ("200%", 2d), ("400%", 4d) })
            {
                await SelectZoom(label);
                CheckZoomCaption(label);
                double canvasWidth = scene.Bounds.Width;
                var origin = CanvasOrigin();
                double center = origin.X + canvasWidth / 2;
                if (Math.Abs(scene.Zoom - factor) > .001 || Math.Abs(canvasWidth - wide.Width * factor) > 1 ||
                    Math.Abs(viewport.Viewport.Width - viewportWidth) > 1 || Math.Abs(center - viewportWidth / 2) > 2)
                    throw new InvalidOperationException($"The canvas does not stay centred at {label}. Canvas origin {origin}, viewport {viewport.Viewport}, offset {viewport.Offset}.");

                Vector middle = viewport.Offset;
                viewport.Offset = new Vector(0, middle.Y);
                UpdateLayout();
                if (CanvasOrigin().X < 15)
                    throw new InvalidOperationException($"The left edge of the canvas is unreachable at {label}.");
                viewport.Offset = new Vector(viewport.Extent.Width - viewport.Viewport.Width, middle.Y);
                UpdateLayout();
                double right = CanvasOrigin().X + canvasWidth;
                if (right > viewportWidth - 15 || right < viewportWidth - 48)
                    throw new InvalidOperationException($"The right edge of the canvas is unreachable at {label}.");
                if (factor == 1.5) CaptureUi(this, $"{report}-zoom-right-edge.png");
                if (factor == 4) CaptureUi(zoomAction, $"{report}-zoom-400.png");
                viewport.Offset = middle;
                UpdateLayout();
            }
            ZoomAt(2, new Point(scene.Bounds.Width / 2, scene.Bounds.Height / 2));
            UpdateLayout();
            CheckZoomCaption("800%");
            await SelectZoom(Words.T("Fit"));
            if (CanvasOrigin().X < 1 || CanvasOrigin().X + scene.Bounds.Width > viewportWidth - 1 ||
                wide.Width != 1120 || wide.Height != 520 || wide.CanUndo)
                throw new InvalidOperationException("Fit must restore the full canvas without editing the document.");
        }
        finally
        {
            if (documents.Contains(almostFits)) CloseTab(almostFits);
            if (documents.Contains(wide)) CloseTab(wide);
            Width = previousWidth;
            UpdateLayout();
            Fit();
        }
        Console.WriteLine("PASS zoom menu, full captions up to 800%, and reachable canvas edges at 100%, 150%, 200% and 400%.");
    }

    internal async Task CheckInteractions(string report)
    {
        if (!StartupCheck.Active) throw new InvalidOperationException("Interaction checks require the isolated startup-test profile.");
        void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); Console.WriteLine("PASS " + message); }
        void Capture(Control control, string suffix)
        {
            control.UpdateLayout(); var bounds = control.Bounds;
            using var bitmap = new RenderTargetBitmap(new PixelSize(Math.Max(1,(int)Math.Ceiling(bounds.Width)), Math.Max(1,(int)Math.Ceiling(bounds.Height))), new Vector(96,96));
            bitmap.Render(control); bitmap.Save(report + "-" + suffix + ".png");
        }
        var text = new Mark { Tool = Tool.Text, X = 80, Y = 90, Text = "", FontSize = 28, Color = "#FF315B8A" };
        Active.Objects.Add(text); Active.SelectedId = text.Id; scene.BeginText(text, true);
        await Task.Delay(120); UpdateLayout();
        scene.InlineEditor!.Text = "First line"; UpdateLayout(); double y = scene.InlineBounds.Y;
        scene.InlineEditor.Text = "First line\n"; UpdateLayout();
        Require(Math.Abs(scene.InlineBounds.Y - y) < .1, "Enter keeps inline text anchored before the next character");
        scene.InlineEditor.Text = "First line\nSecond line"; UpdateLayout(); Capture(this, "inline"); scene.FinishText(true);
        scene.BeginText(text, false); await Task.Delay(120); UpdateLayout();
        Require(scene.InlineEditor!.Text == "First line\nSecond line" && scene.InlineEditor.SelectionStart == scene.InlineEditor.SelectionEnd, "Reopening text preserves content without selecting it all");
        scene.InlineEditor.Text = "Cancel this"; scene.FinishText(false);
        Require(text.Text == "First line\nSecond line", "Escape restores existing inline text");
        var firstStep = new Mark { Tool = Tool.Step, X = 180, Y = 410, Number = 1 };
        var secondStep = new Mark { Tool = Tool.Step, X = 450, Y = 410, Number = 2 };
        Active.Objects.AddRange(new[] { firstStep, secondStep });
        scene.Tool = Tool.Step;
        scene.Rebuild();
        Point At(double x, double y) => scene.TranslatePoint(new Point(x * scene.Zoom, y * scene.Zoom), this)!.Value;
        void Drag(Pt from, Pt to, KeyModifiers modifiers = KeyModifiers.None)
        {
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var pressed = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
            var moving = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
            var released = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
            scene.RaiseEvent(new PointerPressedEventArgs(scene, pointer, this, At(from.X, from.Y), 1, pressed, KeyModifiers.None));
            scene.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, scene, pointer, this, At(to.X, to.Y), 2, moving, modifiers));
            scene.RaiseEvent(new PointerReleasedEventArgs(scene, pointer, this, At(to.X, to.Y), 3, released, modifiers, MouseButton.Left));
        }
        Drag(new(firstStep.X, firstStep.Y), new(secondStep.X, secondStep.Y));
        Require(Active.Selected is { Tool: Tool.Arrow } arrow && arrow.SourceBlockId == firstStep.Id && arrow.TargetBlockId == secondStep.Id, "Dragging from a numbered step creates an attached arrow");
        Capture(this, "step-arrow");
        scene.Tool = Tool.Select;
        var firstBlock = new Mark { Tool = Tool.ProcessBlock, X = 530, Y = 480, EndX = 650, EndY = 545 };
        var secondBlock = new Mark { Tool = Tool.ProcessBlock, X = 760, Y = 550, EndX = 900, EndY = 625 };
        Active.Objects.AddRange(new[] { firstBlock, secondBlock });
        Drag(firstBlock.BlockPort(3), secondBlock.BlockPort(1));
        Require(Active.Selected is { Tool: Tool.ProcessConnector, SourcePort: 3, TargetPort: 1 } connection &&
            connection.SourceBlockId == firstBlock.Id && connection.TargetBlockId == secondBlock.Id,
            "Dragging directly from a process block creates a connector between the chosen ports in Select mode");
        Capture(this, "block-connector");

        var editing = Active.Objects.Find(mark => mark.Tool == Tool.Text && mark.Text == "First line\nSecond line")!;
        var beforeEdit = Active;
        var replacementDialog = EditReplacement(beforeEdit, editing.Clone(), original: editing);
        await Task.Delay(150);
        var application = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var replacementWindow = application.Windows.Single(window => window.IsVisible && window.Title == Words.T("Replace text"));
        var controls = replacementWindow.GetVisualDescendants().ToArray();
        controls.OfType<TextBox>().Single(box => box.AcceptsReturn).Text = "Edited text";
        controls.OfType<Slider>().Single(slider => Avalonia.Automation.AutomationProperties.GetName(slider) == Words.T("Text softness")).Value = 1.5;
        Capture(replacementWindow, "text-replacement");
        controls.OfType<Button>().Single(button => Equals(button.Content, Words.T("Apply")))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await replacementDialog;
        Require(Active.Selected is { Text: "Edited text", TextBlurRadius: 1.5 }, "Replacement dialog applies editable softened text");
        Active.Undo();
        scene.Rebuild();
        var raster = RenderEngine.Png(new Document { Width = 200, Height = 100, CanvasColor = "#FF537BBA" });
        var imageDocument = new Document { Width = 200, Height = 100, ImagePng = raster, CanvasColor = null };
        AddDocument(imageDocument);
        UpdateLayout();
        BeginScreenshotTransform();
        Drag(new Pt(200, 100), new Pt(300, 105), KeyModifiers.Shift);
        Require(imageDocument.Selected is { IsScreenshotLayer: true } background &&
            Math.Abs(background.Bounds().Width / background.Bounds().Height - 2) < .001 &&
            imageDocument.Width == 300 && imageDocument.Height == 150 &&
            background.ImagePng!.SequenceEqual(raster), "Shift drag scales the editable screenshot layer and grows the canvas");
        Drag(new Pt(300, 150), new Pt(160, 140), KeyModifiers.Shift);
        Require(imageDocument.Selected is { IsScreenshotLayer: true } smaller &&
            smaller.Bounds().Width < 299 && Math.Abs(smaller.Bounds().Width / smaller.Bounds().Height - 2) < .001,
            "Shift drag also shrinks the screenshot proportionally");
        imageDocument.Undo();
        imageDocument.Undo();
        Require(imageDocument.Width == 200 && imageDocument.ImagePng!.SequenceEqual(raster) &&
            imageDocument.Objects.Count == 0, "Undo restores the original screenshot and canvas");
        CloseTab(imageDocument);
        scene.Tool = Tool.Select;
        var recorder = ShortcutRecorder("Region", "Ctrl+Option+S", () => { });
        var typed = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.A, PhysicalKey = PhysicalKey.A };
        recorder.RaiseEvent(typed);
        Require(recorder.IsReadOnly && typed.Handled && recorder.Text == "Ctrl+Option+S", "Shortcut recorder ignores plain text input");
        var chord = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Key = Key.A, PhysicalKey = PhysicalKey.A,
            KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift
        };
        recorder.RaiseEvent(chord);
        Require(chord.Handled && recorder.Text == "Ctrl+Shift+A", "Shortcut recorder captures the pressed physical key and modifiers");
        var custom = ParseCaptureHotkeys(new[] { recorder.Text, "Option+B", "Ctrl+Command+C" });
        Require(custom != null && custom[0].Text == "Ctrl+Shift+A" && custom[2].Key == PhysicalKey.C &&
            ParseCaptureHotkeys(new[] { "Ctrl+A", "CTRL+A", "Option+C" }) == null, "Capture shortcut changes are validated and normalized");
        preferences.CaptureHotkeys = custom!.Select(shortcut => shortcut.Text).ToArray();
        preferences.Save(PlatformServices.SettingsPath);
        var restoredShortcuts = ParseCaptureHotkeys(Preferences.Load(PlatformServices.SettingsPath).CaptureHotkeys);
        Require(restoredShortcuts != null && restoredShortcuts.SequenceEqual(custom), "Custom capture shortcuts survive a settings reload");
        var style = preferences.CaptureStyle("CI preset", text); style.Tools[Tool.Arrow].Thickness = 15;
        var saved = preferences.SaveStyle(null, style); ApplyStyle(saved, false);
        var loaded = Preferences.Load(PlatformServices.SettingsPath);
        Require(loaded.Styles.Any(s => s.Id == saved.Id) && loaded.For(Tool.Arrow).Thickness == 15, "Saved style restores independent tool settings");
        var layers = ShowLayers(layersAction); await Task.Delay(200);
        Capture((Control)layers.Content!, "layers"); layers.Hide();
        var card = BuildStyleWindow(saved, false); card.Show(this); await Task.Delay(200); card.UpdateLayout();
        Require(card.ClientSize.Height <= card.MaxHeight + 1 && card.ClientSize.Height > 200, "Style card fits the available screen height");
        Capture(card, "style-card"); card.Close();
        var small = Dialogs.Window(this, "Canvas", 360, 600); small.Content = new TextBlock { Text = "Small content", Margin = new Thickness(20) }; small.Show(this); await Task.Delay(150); small.UpdateLayout();
        Require(small.ClientSize.Height < 180, "Small dialogs size to their content"); small.Close();
        InitializeTray(true);
        Require(tray != null && tray.IsVisible && tray.Menu!.Items.Count >= 5, "Native menu-bar icon and actions are available");
        WindowState = WindowState.Minimized; await Task.Delay(150);
        Require(!exiting && tray!.IsVisible && (Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)!.Windows.Contains(this), "Minimising keeps the application and menu-bar icon running");
        RestoreEditor(); await Task.Delay(120);
        int count = documents.Count;
        checkingLifetime = true; Close(); await Task.Delay(120);
        Require(!IsVisible && !exiting && (Application.Current!.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)!.ShutdownMode == ShutdownMode.OnExplicitShutdown, "Closing hides the editor without terminating the app");
        RestoreEditor(); await Task.Delay(120); checkingLifetime = false;
        Require(IsVisible && documents.Count == count, "Restoring the window keeps the open tabs without duplicating them");
        tray?.Dispose(); tray = null;
        preferences.DeleteStyle(saved.Id); preferences.Save(PlatformServices.SettingsPath); StyleCaption();
        Console.WriteLine("PASS macOS styles / inline text / layers / dialog sizing / resident lifetime interactions");
    }
}
