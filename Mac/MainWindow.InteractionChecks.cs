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
            CheckMenuIcons(menu);
            menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, value))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            await Dispatcher.UIThread.InvokeAsync(UpdateLayout, DispatcherPriority.Background);
        }
        void CheckZoomCaption(string value)
        {
            var text = new TextBlock { Text = value, FontSize = zoomCaption.FontSize, FontWeight = zoomCaption.FontWeight };
            text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var valueOrigin = zoomCaption.TranslatePoint(default, this)!.Value;
            var buttonOrigin = zoomAction.TranslatePoint(default, this)!.Value;
            if (zoomCaption.Text != value || text.DesiredSize.Width > zoomCaption.Bounds.Width - zoomCaption.Padding.Left - zoomCaption.Padding.Right ||
                valueOrigin.X < 0 || valueOrigin.X + zoomCaption.Bounds.Width > buttonOrigin.X + .5 ||
                buttonOrigin.X + zoomAction.Bounds.Width > ClientSize.Width)
                throw new InvalidOperationException($"The zoom field clips its caption or arrow at {value}.");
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
            foreach (var (label, factor) in new[] { ("100%", 1d), ("110%", 1.1), ("150%", 1.5), ("200%", 2d), ("400%", 4d) })
            {
                await SelectZoom(label);
                CheckZoomCaption(label);
                double viewportWidth = viewport.Viewport.Width;
                double canvasWidth = scene.Bounds.Width;
                var origin = CanvasOrigin();
                double center = origin.X + canvasWidth / 2;
                if (Math.Abs(scene.Zoom - factor) > .001 || Math.Abs(canvasWidth - wide.Width * factor) > 1 ||
                    Math.Abs(center - viewportWidth / 2) > 6)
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
            zoomCaption.Text = "135%";
            zoomCaption.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            CheckZoomCaption("135%");
            if (Math.Abs(scene.Zoom - 1.35) > .001) throw new InvalidOperationException("Typing a custom zoom did not set it.");
            await SelectZoom("400%");
            viewport.Offset = new Vector(viewport.Offset.X, viewport.Extent.Height - viewport.Viewport.Height);
            UpdateLayout();
            double bottom = CanvasOrigin().Y + scene.Bounds.Height;
            if (bottom > viewport.Viewport.Height || bottom < viewport.Viewport.Height - 30)
                throw new InvalidOperationException("The bottom canvas edge is unreachable at 400%.");
            viewport.Offset = new Vector(viewport.Offset.X, 0);
            UpdateLayout();
            if (CanvasOrigin().Y < 4) throw new InvalidOperationException("The top canvas edge is unreachable at 400%.");
            ZoomAt(2, new Point(scene.Bounds.Width / 2, scene.Bounds.Height / 2));
            UpdateLayout();
            CheckZoomCaption("800%");
            await SelectZoom(Words.T("Fit"));
            if (CanvasOrigin().X < 1 || CanvasOrigin().X + scene.Bounds.Width > viewport.Viewport.Width - 1 ||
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
        Console.WriteLine("PASS typed zoom, full captions through 800%, and reachable canvas edges at 110% and 400%.");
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

        Drag(new(499, 460), new(927, 646));
        Require(Active.SelectedIds.SetEquals([firstBlock.Id, secondBlock.Id]), "Marquee selects several objects without selecting the image layer");
        var groupFrame = scene.GroupBounds()!.Value;
        Drag(new(groupFrame.X + groupFrame.Width, groupFrame.Y + groupFrame.Height),
            new(groupFrame.X + groupFrame.Width + 35, groupFrame.Y + groupFrame.Height + 8), KeyModifiers.Shift);
        var scaledGroup = scene.GroupBounds()!.Value;
        Require(scaledGroup.Width > groupFrame.Width &&
            Math.Abs(scaledGroup.Width / scaledGroup.Height - groupFrame.Width / groupFrame.Height) < .01,
            "Group handles preserve proportions with Shift");
        scene.TransformGroup(scaledGroup.Width, scaledGroup.Height, 90);
        var rotatedGroup = scene.GroupBounds()!.Value;
        Require(Math.Abs(rotatedGroup.Width - scaledGroup.Height) < .01 && Math.Abs(rotatedGroup.Height - scaledGroup.Width) < .01,
            "Numeric group transform rotates the selected objects together");
        Active.Undo(); Active.Undo(); scene.Rebuild();
        Require(Active.SelectedIds.SetEquals([firstBlock.Id, secondBlock.Id]) && Active.Objects.First(mark => mark.Id == firstBlock.Id).Transform == null,
            "Undo restores group geometry and selection");

        var editing = Active.Objects.Find(mark => mark.Tool == Tool.Text && mark.Text == "First line\nSecond line")!;
        var beforeEdit = Active;
        var replacementDialog = EditReplacement(beforeEdit, editing.Clone(), original: editing);
        await Task.Delay(150);
        var application = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var replacementWindow = application.Windows.Single(window => window.IsVisible && window.Title == Words.T("Replace text"));
        var controls = replacementWindow.GetVisualDescendants().ToArray();
        controls.OfType<TextBox>().Single(box => box.AcceptsReturn).Text = "Edited text";
        controls.OfType<Slider>().Single(slider => Avalonia.Automation.AutomationProperties.GetName(slider) == Words.T("Text softness")).Value = 1.5;
        controls.OfType<CheckBox>().Single(box => Equals(box.Content, Words.T("Outline"))).IsChecked = true;
        await Task.Delay(80);
        replacementWindow.GetVisualDescendants().OfType<Slider>()
            .Single(slider => Avalonia.Automation.AutomationProperties.GetName(slider) == Words.T("Outline width")).Value = 4;
        Capture(replacementWindow, "text-replacement");
        controls.OfType<Button>().Single(button => Equals(button.Content, Words.T("Apply")))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await replacementDialog;
        Require(Active.Selected is { Text: "Edited text", TextBlurRadius: 1.5, TextOutline: true, TextOutlineWidth: 4 },
            "Replacement dialog applies editable softened text and outline");
        Require(undoAction.IsEnabled && !redoAction.IsEnabled, "A fresh edit enables Undo and disables Redo");
        undoAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(redoAction.IsEnabled && Active.Objects.Any(mark => mark.Text == "First line\nSecond line"),
            "Undo restores the original text and enables Redo");
        redoAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(!redoAction.IsEnabled && Active.Selected?.Text == "Edited text", "Redo reapplies the edit and updates the toolbar");
        undoAction.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var raster = RenderEngine.Png(new Document { Width = 200, Height = 100, CanvasColor = "#FF537BBA" });
        AddImage(raster, "New capture", newTab: true, addToHistory: false);
        var imageDocument = Active;
        var initialLayer = imageDocument.ScreenshotLayer;
        Require(imageDocument.ImagePng == null && imageDocument.CanvasColor == null &&
            imageDocument.Objects.Count == 1 && initialLayer?.ImagePng?.SequenceEqual(raster) == true,
            "A new capture puts the raster in a separate layer from the start.");
        ChooseTool(Tool.Select);
        Fit();
        UpdateLayout();
        var captureLayers = ShowLayers(layersAction);
        ((Control)captureLayers.Content!).GetVisualDescendants().OfType<ListBox>().Single().SelectedItem = initialLayer;
        captureLayers.Hide();
        Require(imageDocument.Selected == initialLayer, "The screenshot layer is selectable in Layers.");
        DragCanvas(new Pt(200, 100), new Pt(130, 92), KeyModifiers.Shift, releaseModifiers: KeyModifiers.None);
        Require(imageDocument is { Width: 200, Height: 100 } && imageDocument.Selected is Mark proportional &&
            Math.Abs(proportional.EndX - 130) < .001 && Math.Abs(proportional.EndY - 65) < .001,
            "Shift in the normal Layers workflow keeps the screenshot ratio and leaves the canvas size alone.");
        imageDocument.Undo();
        Rebuild();
        DragCanvas(new Pt(200, 100), new Pt(130, 92));
        Require(imageDocument.Selected is Mark stretched && Math.Abs(stretched.EndX - 130) < .001 &&
            Math.Abs(stretched.EndY - 92) < .001,
            "Dragging an image without Shift allows changing its proportions.");
        imageDocument.Undo();
        Rebuild();

        BeginScreenshotTransform();
        DragCanvas(new Pt(200, 100), new Pt(300, 105), KeyModifiers.Shift, releaseModifiers: KeyModifiers.None);
        Require(imageDocument.Selected is { IsScreenshotLayer: true } background &&
            Math.Abs(background.Bounds().Width / background.Bounds().Height - 2) < .001 &&
            imageDocument.Width == 300 && imageDocument.Height == 150 &&
            background.ImagePng!.SequenceEqual(raster), "Shift keeps proportions even when it is released just before the mouse.");
        DragCanvas(new Pt(300, 150), new Pt(160, 140), KeyModifiers.Shift);
        Require(imageDocument.Selected is { IsScreenshotLayer: true } smaller &&
            smaller.Bounds().Width < 299 && Math.Abs(smaller.Bounds().Width / smaller.Bounds().Height - 2) < .001,
            "Shift drag also shrinks the screenshot proportionally");
        imageDocument.Undo();
        imageDocument.Undo();
        Require(imageDocument.Width == 200 && imageDocument.ImagePng == null &&
            imageDocument.ScreenshotLayer?.ImagePng?.SequenceEqual(raster) == true && imageDocument.Objects.Count == 1,
            "Undo restores the screenshot layer and the independent canvas.");
        CloseTab(imageDocument);
        CheckLegacyScreenshotLayer(raster);
        scene.Tool = Tool.Select;
        ContextMenu OpenMoreMenu(MainWindow editor)
        {
            editor.UpdateLayout();
            var button = editor.GetVisualDescendants().OfType<Button>().Single(control =>
                Avalonia.Automation.AutomationProperties.GetName(control) == Words.T("More"));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var menu = button.ContextMenu!;
            string[] expected = ["Screenshot history", "Settings", "Always on top", "Clear tabs", "Quit", "Help"];
            if (!editor.IsMainEditor) expected = [.. expected, "Return to main window"];
            if (editor.mainEditor.closedTabs.Count != 0) expected = [.. expected, "Restore closed tab"];
            if (editor.documents.Count != 0) expected = [.. expected, "Save as…"];
            var commands = menu.Items.OfType<MenuItem>().Select(item => item.Header).ToArray();
            Require(menu.IsOpen && commands.Length == expected.Length && commands.ToHashSet().SetEquals(expected.Select(Words.T)),
                "More shows one entry per action and offers Return only in a separate window");
            CheckMenuIcons(menu);
            return menu;
        }

        var mainMenu = OpenMoreMenu(this);
        await Task.Delay(80);
        Capture(mainMenu, "more-menu");
        mainMenu.Close();
        tabs.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var detached = Active;
        UpdateLayout();
        var tab = (Border)tabs.Children[documents.IndexOf(detached)];
        var tabMenu = tab.ContextMenu!;
        tabMenu.Open(tab);
        tabMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, Words.T("Open in separate window")))
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        tabMenu.Close();
        var secondary = detachedEditors.Single(window => window.documents.Contains(detached));
        Require(secondary.IsVisible && !documents.Contains(detached), "Detaching a tab moves its document into a real window");
        var secondaryMenu = OpenMoreMenu(secondary);
        secondaryMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, Words.T("Return to main window")))
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        secondaryMenu.Close();
        Require(!detachedEditors.Contains(secondary) && documents.Count(document => document == detached) == 1,
            "Returning a detached window moves its document back once");
        CloseTab(detached);
        await CheckTabDragging(report);

        history.Add(raster, preferences.HistoryLimit);
        var savedCapture = history.List().First();
        int historyCount = history.List().Length;
        var historyDialog = ShowHistory();
        await Task.Delay(150);
        var historyWindow = application.Windows.Single(window => window.IsVisible && window.Title == Words.T("Screenshot history"));
        Capture(historyWindow, "history-populated");
        CheckCenteredButtons(historyWindow);
        var labels = new[] { "Open history folder", "Delete screenshot", "Clear history", "Cancel", "Open in editor" }.Select(Words.T).ToArray();
        var footer = historyWindow.GetVisualDescendants().OfType<Button>()
            .Where(button => button.IsEffectivelyVisible && button.Content is string label && labels.Contains(label))
            .Select(button => new Rect(button.TranslatePoint(default, historyWindow)!.Value, button.Bounds.Size))
            .OrderBy(bounds => bounds.X).ToArray();
        Require(footer.Length == labels.Length && footer[0].X >= 0 && footer[^1].Right <= historyWindow.ClientSize.Width &&
            footer.All(bounds => Math.Abs(bounds.Center.Y - footer[0].Center.Y) <= 1),
            "All five history actions fit in the same bottom row");
        var reopen = historyWindow.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Open in editor")));
        Require(reopen.IsEnabled, "History shows a preview and can reopen a saved screenshot");
        reopen.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await historyDialog;
        Require(Active.ScreenshotLayer?.ImagePng?.SequenceEqual(raster) == true && history.List().Length == historyCount,
            "Opening a capture from history does not add a duplicate entry");
        CloseTab(Active);
        history.Remove(savedCapture);

        history.Add(raster, preferences.HistoryLimit);
        int openTabCount = documents.Count;
        var clearHistoryDialog = ShowHistory();
        await Task.Delay(150);
        var historyControls = application.Windows.Single(window => window.IsVisible && window.Title == Words.T("Screenshot history"));
        var clearHistory = historyControls.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Clear history")));
        clearHistory.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(120);
        var confirmClearHistory = application.Windows.Single(window => window.IsVisible && window.Title == Words.T("Clear history"));
        confirmClearHistory.Close();
        await Task.Delay(90);
        Require(history.List().Length == 1, "Closing the clear-history confirmation preserves snapshots");
        clearHistory.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(120);
        confirmClearHistory = application.Windows.Single(window => window.IsVisible && window.Title == Words.T("Clear history"));
        confirmClearHistory.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Delete all")))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(120);
        Require(history.List().Length == 0 && documents.Count == openTabCount, "Confirmed history cleanup leaves open editor tabs intact");
        historyControls.Close();
        await clearHistoryDialog;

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
        var recorded = recorder.Text;
        recorder.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Back });
        Require(recorder.Text == "" && ParseCaptureHotkeys(["", "F6", "Option+4", "Ctrl+Option+R"]) is { } mixed &&
            mixed[0].Code == 0 && mixed[1].Key == PhysicalKey.F6 && mixed[2].Key == PhysicalKey.Digit4,
            "Shortcut recorder supports disabled commands, number keys and function keys");
        var migrated = ReadCaptureHotkeys(["Ctrl+Option+R", "Option+B", "Ctrl+Command+C"]);
        Require(migrated[0].Text == "Ctrl+Option+R" && migrated[3].Text != migrated[0].Text,
            "Old capture shortcuts keep their bindings when the repeat action is added");
        var custom = ParseCaptureHotkeys([recorded, "Option+B", "Ctrl+Command+C", "Ctrl+Option+R"]);
        Require(custom != null && custom[0].Text == "Ctrl+Shift+A" && custom[2].Key == PhysicalKey.C &&
            ParseCaptureHotkeys(["Ctrl+A", "CTRL+A", "Option+C", "Ctrl+Option+R"]) == null, "Capture shortcut changes are validated and normalized");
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
        using (var encoded = new MemoryStream())
        {
            tray!.Icon!.Save(encoded);
            using var icon = SkiaSharp.SKBitmap.Decode(encoded.ToArray());
            var pixels = icon.Pixels;
            Require(MacOSProperties.GetIsTemplateIcon(tray) && pixels.Any(pixel => pixel.Alpha == 0) &&
                pixels.Any(pixel => pixel.Alpha == 255) && pixels.All(pixel => pixel.Alpha == 0 || (pixel.Red | pixel.Green | pixel.Blue) == 0),
                "The menu bar uses a monochrome, transparent macOS template icon");
        }
        var nativeMenu = tray!.Menu;
        var nativeCommands = nativeMenu!.Items.OfType<NativeMenuItem>().Where(item => item is not NativeMenuItemSeparator).ToArray();
        foreach (var item in nativeCommands)
        {
            if (item.Icon is not Bitmap bitmap || bitmap.PixelSize != new PixelSize(16, 16))
                throw new InvalidOperationException($"Native menu command {item.Header} has no 16px icon.");
            using var encoded = new MemoryStream();
            bitmap.Save(encoded);
            using var pixels = SkiaSharp.SKBitmap.Decode(encoded.ToArray());
            if (pixels.Pixels.All(pixel => pixel.Alpha == 0))
                throw new InvalidOperationException($"Native menu command {item.Header} has a transparent icon.");
        }
        Console.WriteLine("PASS every native menu command has a visible icon.");
        var previousRegion = preferences.LastRegion;
        preferences.LastRegion = null;
        RefreshTrayMenu();
        Require(!trayCaptureItems[^1].IsEnabled, "Repeat capture is disabled in the tray before a region is saved");
        preferences.LastRegion = new ScreenRegion(12, 14, 48, 36);
        RefreshTrayMenu();
        Require(ReferenceEquals(nativeMenu, tray.Menu) && trayCaptureItems[^1].IsEnabled,
            "Refreshing capture commands updates the existing native tray menu");
        preferences.LastRegion = previousRegion;
        RefreshTrayMenu();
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

    private async Task CheckTabDragging(string report)
    {
        var original = Active;
        var originalOffset = tabScroll.Offset;
        var first = new Document { Title = "First", Width = 200, Height = 100 };
        var second = new Document { Title = "Second", Width = 200, Height = 100, SavedPath = "/tmp/second.shot" };
        second.Remember();
        second.Objects.Add(new Mark { Tool = Tool.Text, Text = "Saved edit" });
        var third = new Document { Title = "Third", Width = 200, Height = 100 };
        var samples = new List<Document> { first, second, third };
        var openedWindows = detachedEditors.ToArray();

        static void Require(bool condition, string error)
        {
            if (!condition) throw new InvalidOperationException(error);
        }

        Point TabPoint(Document document, double portion)
        {
            UpdateLayout();
            var tab = tabs.Children[documents.IndexOf(document)];
            return tab.TranslatePoint(new Point(tab.Bounds.Width * portion, tab.Bounds.Height / 2), this)!.Value;
        }

        async Task SendTabGesture(Document document, Point? destination = null, Action? whileDragging = null, int hold = 0, bool cancel = false)
        {
            var tab = (Border)tabs.Children[documents.IndexOf(document)];
            var title = ((Panel)tab.Child!).Children.OfType<Button>().First();
            var start = title.TranslatePoint(new Point(title.Bounds.Width / 2, title.Bounds.Height / 2), this)!.Value;
            Point to = destination ?? start;
            using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
            var press = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
            var move = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
            var release = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
            pointer.Capture(title);
            title.RaiseEvent(new PointerPressedEventArgs(title, pointer, this, start, 1, press, KeyModifiers.None));
            bool pressed = title.IsPressed;
            title.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, title, pointer, this, to, 2, move, KeyModifiers.None));
            if (hold > 0) await Task.Delay(hold);
            whileDragging?.Invoke();
            if (cancel)
                RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            var target = (Control?)pointer.Captured ?? tabStrip;
            var up = new PointerReleasedEventArgs(target, pointer, this, to, 3, release, KeyModifiers.None, MouseButton.Left);
            target.RaiseEvent(up);
            if (destination == null && Active != document)
                throw new InvalidOperationException($"Click did not activate the tab. Pressed {pressed}, release handled {up.Handled}, hit {this.InputHitTest(start)?.GetType().Name}.");
        }

        try
        {
            foreach (var sample in samples) AddDocument(sample);
            tabScroll.Offset = default;
            await Task.Delay(100);
            UpdateLayout();
            await SendTabGesture(second);
            Require(Active == second && documents.TakeLast(3).SequenceEqual(samples), "A tab click must still switch the canvas without a drag.");
            Switch(third);
            await SendTabGesture(first, TabPoint(third, .9), () =>
            {
                UpdateLayout();
                Require(tabDropMarker.IsVisible && tabDropMarker.Bounds.Height > 0, "A tab drag must draw its insertion point before release.");
                CaptureUi(this, $"{report}-tab-insertion.png");
            });
            Require(documents.TakeLast(3).SequenceEqual(new[] { second, third, first }) && Active == third,
                "Dragging right must reorder tabs without switching the canvas.");
            await SendTabGesture(first, TabPoint(second, .1), cancel: true);
            Require(documents.TakeLast(3).SequenceEqual(new[] { second, third, first }) && !tabDropMarker.IsVisible,
                "Escape must cancel a tab drag and clear the insertion point.");
            await SendTabGesture(first, TabPoint(second, .1));
            Require(documents.TakeLast(3).SequenceEqual(new[] { first, second, third }), "Dragging left must reorder tabs.");

            UpdateLayout();
            var belowTabs = TabPoint(second, .5) + new Vector(0, 100);
            await SendTabGesture(second, belowTabs);
            var detached = detachedEditors.Single(window => !openedWindows.Contains(window));
            await Task.Delay(120);
            Require(detached.IsVisible && detached.Active == second && !documents.Contains(second),
                "Pulling a tab away from the strip must move the same document into a separate window.");
            Require(detached.scene.IsFocused && detached.Active.SavedPath == "/tmp/second.shot" &&
                detached.Active.CanUndo && detached.Active.Objects.Single().Text == "Saved edit",
                "The new window did not receive keyboard focus, save path and undo history.");
            detached.Close();
            Require(documents.Count(document => document == second) == 1, "Closing the separate window must return its tab once.");

            var outsideEditor = new Point(-24, TabPoint(first, .5).Y);
            await SendTabGesture(first, outsideEditor);
            detached = detachedEditors.Single(window => !openedWindows.Contains(window));
            Require(detached.IsVisible && detached.Active == first && !documents.Contains(first),
                "Dropping past the editor window must also detach the tab.");
            detached.Close();

            for (int index = 0; index < 8; index++)
            {
                var extra = new Document { Title = $"Long tab for horizontal scrolling {index}", Width = 80, Height = 80 };
                samples.Add(extra);
                AddDocument(extra);
            }
            UpdateLayout();
            tabScroll.Offset = default;
            UpdateLayout();
            var rightEdge = tabStrip.TranslatePoint(new Point(tabStrip.Bounds.Width - 4, tabStrip.Bounds.Height / 2), this)!.Value;
            int startIndex = documents.IndexOf(first);
            await SendTabGesture(first, rightEdge, () => Require(tabScroll.Offset.X > 0, "Dragging near the tab strip edge must reveal more tabs."), hold: 170);
            Require(documents.IndexOf(first) > startIndex, "Dropping after autoscroll must use the newly visible tab order.");
        }
        finally
        {
            foreach (var window in detachedEditors.Except(openedWindows).ToArray()) window.Close();
            foreach (var sample in samples.Where(documents.Contains)) CloseTab(sample);
            Switch(original);
            tabScroll.Offset = originalOffset;
        }
        Console.WriteLine("PASS tab dragging reorders, scrolls, detaches and cancels through routed pointer input.");
    }
}
