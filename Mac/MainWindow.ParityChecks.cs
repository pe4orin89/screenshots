using System.IO.Compression;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Controls.ApplicationLifetimes;
using SkiaSharp;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private static void VerifyParity(bool value, string error)
    {
        if (!value) throw new InvalidOperationException(error);
    }

    private async Task CheckIslandDrag()
    {
        var original = toolIsland.TranslatePoint(default, workspace)!.Value;
        using var pointer = new Pointer(Pointer.GetNextFreeId(), PointerType.Mouse, true);
        var press = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        var move = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other);
        var up = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
        Point grip = islandGrip.TranslatePoint(new Point(6, 15), workspace)!.Value;
        islandGrip.RaiseEvent(new PointerPressedEventArgs(islandGrip, pointer, workspace, grip, 1, press, KeyModifiers.None));
        var destination = grip + new Vector(-85, 110);
        islandGrip.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, islandGrip, pointer, workspace, destination, 2, move, KeyModifiers.None));
        islandGrip.RaiseEvent(new PointerReleasedEventArgs(islandGrip, pointer, workspace, destination, 3, up, KeyModifiers.None, MouseButton.Left));
        await Task.Delay(45);
        var moved = toolIsland.TranslatePoint(default, workspace)!.Value;
        VerifyParity(((Vector)(moved - original)).Length > 50, "Dragging the grip did not move the island.");
        PlaceIsland(new Point(10000, 10000));
        var clamped = toolOptionsAction.TranslatePoint(new Point(toolOptionsAction.Bounds.Width, 0), workspace)!.Value;
        VerifyParity(clamped.X <= workspace.Bounds.Width && clamped.Y <= workspace.Bounds.Height,
            "The dragged island lost its options outside the viewport.");
        grip = islandGrip.TranslatePoint(new Point(6, 15), workspace)!.Value;
        islandGrip.RaiseEvent(new PointerPressedEventArgs(islandGrip, pointer, workspace, grip, 4, press, KeyModifiers.None, 2));
        await Task.Delay(45);
        VerifyParity(((Vector)(toolIsland.TranslatePoint(default, workspace)!.Value - original)).Length < 1,
            "Double-clicking the grip did not reset the island.");
        Console.WriteLine("PASS island area button, grip drag, viewport clamp and double-click reset.");
    }

    internal void CheckSessionAndClipboard()
    {
        var initialTabs = documents.ToArray();
        var initialActive = Active;
        var initialEditor = lastActiveEditor;
        var closed = closedTabs.ToArray();
        string session = Path.Combine(PlatformServices.Profile, "session");
        string manifest = Path.Combine(session, "tabs.json");
        var a = new Mark { Tool = Tool.ProcessBlock, X = 20, Y = 35, EndX = 155, EndY = 115, Text = "First" };
        var b = new Mark { Tool = Tool.ProcessBlock, X = 210, Y = 95, EndX = 380, EndY = 170, Text = "Second" };
        var connection = new Mark
        {
            Tool = Tool.ProcessConnector, SourceBlockId = a.Id, TargetBlockId = b.Id, TargetPort = 0
        };
        var diagram = new Document
        {
            Title = "Saved diagram", Width = 480, Height = 300, Objects = { connection, a, b },
            SavedPath = Path.Combine(PlatformServices.Profile, "export.shot")
        };
        var next = new Document { Title = "Other tab", Width = 80, Height = 60 };
        try
        {
            documents.Clear();
            lastActiveEditor = this;
            AddDocument(diagram);
            AddDocument(next);
            Switch(diagram);
            CloseTab(diagram);
            RestoreClosedTabs();
            VerifyParity(Active == diagram && documents.SequenceEqual(new[] { diagram, next }),
                "Restoring a closed tab lost its document or order.");

            SaveSession();
            documents.Clear();
            RestoreSession();
            VerifyParity(documents.Count == 2 && Active.Id == diagram.Id && Active.SavedPath == diagram.SavedPath &&
                Active.Objects.Count == 3, "Restart lost the active tab, file path or editable objects.");

            File.WriteAllText(manifest, JsonSerializer.Serialize(new[] { new { diagram.Id, diagram.Title } }));
            documents.Clear();
            RestoreSession();
            VerifyParity(documents.Count == 1 && Active.Id == diagram.Id && Active.SavedPath == null,
                "Old tab manifests must open without treating the session copy as the save path.");

            diagram.SelectMany([a.Id, b.Id]);
            var clipboard = ClipboardSelection(diagram, null)!;
            var target = new Document { Width = 540, Height = 340 };
            VerifyParity(clipboard.Items.Length == 3 && target.PasteSelection(clipboard.Items.Select(item => item.Restore())) &&
                target.Objects.Count == 3 && target.CanUndo, "An editable group did not include its connection.");
            var pastedEdge = target.Objects.Single(mark => mark.Tool == Tool.ProcessConnector);
            VerifyParity(pastedEdge.SourceBlockId != a.Id && pastedEdge.TargetBlockId != b.Id &&
                target.Objects.Count(mark => mark.Id == pastedEdge.SourceBlockId || mark.Id == pastedEdge.TargetBlockId) == 2,
                "The pasted connection still pointed at the original blocks.");
            target.Undo();
            VerifyParity(target.Objects.Count == 0, "Pasting a group must undo as a single edit.");

            var fragment = ClipboardSelection(diagram, new Box(20, 20, 80, 60))!.Items.Single();
            VerifyParity(fragment.Mark.Tool == Tool.Image && RenderEngine.ImageSize(fragment.Image!) == (80, 60) &&
                RenderEngine.ImageSize(RenderEngine.Png(diagram)) == (480, 300), "Area clipboard lost the separate internal and full-image formats.");
        }
        finally
        {
            documents.Clear();
            documents.AddRange(initialTabs);
            closedTabs.Clear();
            closedTabs.AddRange(closed);
            lastActiveEditor = initialEditor;
            Switch(initialActive);
            SaveSession();
            Fit();
        }
        Console.WriteLine("PASS editable grouped clipboard, separate area preview, closed tabs and legacy/current session restore.");
    }

    private void CheckLegacyScreenshotLayer(byte[] screenshot)
    {
        const int width = 200, height = 100;
        var annotation = new Mark { Tool = Tool.Line, X = 35, Y = 22, EndX = 95, EndY = 55 };
        foreach (bool hasScreenshot in new[] { true, false })
        {
            byte[] raster = hasScreenshot ? screenshot :
                RenderEngine.Png(new Document { Width = width, Height = height, CanvasColor = null });
            string path = Path.Combine(PlatformServices.Profile, hasScreenshot ? "legacy-background.shot" : "legacy-blank.shot");
            using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using (var image = archive.CreateEntry("image.png").Open()) image.Write(raster);
                using var data = archive.CreateEntry("document.json").Open();
                JsonSerializer.Serialize(data, new { CanvasColor = "#FFF4F6F7", Objects = new[] { annotation } });
            }
            var previous = ShotFile.Load(path, RenderEngine.ImageSize);
            OpenPath(path);
            var reopened = Active;
            VerifyParity(reopened.ImagePng == null && reopened.Objects.Any(mark => mark.Id == annotation.Id) &&
                (reopened.ScreenshotLayer != null) == hasScreenshot &&
                RenderEngine.Png(reopened).SequenceEqual(RenderEngine.Png(previous)),
                "Opening an older project did not separate its background, or changed its visible content.");
            string roundTrip = Path.Combine(PlatformServices.Profile, "independent-layer.shot");
            ShotFile.Save(roundTrip, reopened, RenderEngine.Background(reopened));
            var reloaded = RenderEngine.LoadProject(roundTrip);
            VerifyParity(reloaded.ImagePng == null && (reloaded.ScreenshotLayer != null) == hasScreenshot &&
                reloaded.Width == width && reloaded.Height == height, "Saving the project lost the distinction between the canvas and the screenshot.");
            CloseTab(reopened, remember: false);
        }
        Console.WriteLine("PASS old embedded screenshots become layers, empty canvases stay empty and .shot preserves both.");
    }

    internal async Task CheckScreenshotAndConnections(string report)
    {
        var initial = Active;
        var shot = new Document { Width = 540, Height = 340, CanvasColor = "#FFE0E8F0" };
        var content = new Document
        {
            Width = 220, Height = 140,
            ImagePng = RenderEngine.Png(new Document { Width = 180, Height = 90, CanvasColor = "#FF427DA9" }),
            CanvasColor = null
        };
        RenderEngine.ResizeCanvas(content, 240, 150, 30, 25, null);
        var original = new Mark
        {
            Tool = Tool.Image, IsScreenshotLayer = true, X = 100, Y = 85, EndX = 340, EndY = 235,
            Angle = 25, Transform = new Affine { M11 = 1.1, M22 = 1.1, OffsetX = 11 },
            ImagePng = RenderEngine.Png(content)
        };
        shot.Objects.Add(original);
        string path = Path.Combine(PlatformServices.Profile, "legacy-padded.shot");
        ShotFile.Save(path, shot, RenderEngine.Background(shot));
        var loaded = ShotFile.Load(path, RenderEngine.ImageSize);
        AddDocument(loaded);
        Fit();
        UpdateLayout();
        try
        {
            var visible = new Box(130, 110, 180, 90);
            var anchor = original.ToCanvas(new Pt(visible.X, visible.Y));
            var from = original.ToCanvas(new Pt(visible.X + visible.Width, visible.Y + visible.Height));
            var to = original.ToCanvas(new Pt(visible.X + visible.Width * 1.24, visible.Y + visible.Height * 1.24));
            var before = RenderEngine.Png(loaded);
            BeginScreenshotTransform();
            CaptureUi(this, $"{report}-rotated-shot.png");
            DragCanvas(from, to, KeyModifiers.Shift);
            var layer = loaded.Selected;
            VerifyParity(layer?.Id == original.Id && RenderEngine.ImageSize(layer.ImagePng!) == (180, 90) &&
                Math.Abs(layer.Bounds().Width / layer.Bounds().Height - 2) < .02 &&
                (layer.ToCanvas(new Pt(layer.X, layer.Y)) - anchor).Length < 1.1 &&
                Math.Abs(layer.Transform!.M12) > .1, "Rotated legacy screenshot lost its visible corners, ratio or angle.");
            loaded.Undo();
            VerifyParity(loaded.Objects.Single().Angle == 25 && RenderEngine.Png(loaded).SequenceEqual(before),
                "Undo did not restore the legacy screenshot with its original padding.");
        }
        finally { CloseTab(loaded, remember: false); }

        var a = new Mark { Tool = Tool.ProcessBlock, X = 45, Y = 65, EndX = 150, EndY = 130, Text = "A" };
        var b = new Mark { Tool = Tool.ProcessBlock, X = 330, Y = 65, EndX = 445, EndY = 130, Text = "B" };
        var c = new Mark { Tool = Tool.ProcessBlock, X = 330, Y = 205, EndX = 445, EndY = 270, Text = "C" };
        var rectangle = new Mark { Tool = Tool.Rectangle, X = 55, Y = 205, EndX = 175, EndY = 275 };
        var marker = new Mark { Tool = Tool.Highlight, X = 200, Y = 170, EndX = 310, EndY = 240 };
        var sketch = new Document { Width = 480, Height = 320, Objects = { a, b, c, rectangle, marker } };
        AddDocument(sketch);
        ChooseTool(Tool.Select);
        Fit();
        UpdateLayout();
        try
        {
            DragCanvas(a.BlockPort(2), b.BlockPort(0));
            var edge = sketch.Selected!;
            VerifyParity(edge.Tool == Tool.ProcessConnector, "Dragging from a block did not create a connection.");
            DragCanvas(b.BlockPort(0), c.BlockPort(0));
            VerifyParity(sketch.Selected == edge && edge.TargetBlockId == c.Id && sketch.Objects.Count == 6,
                "Dragging the endpoint must reconnect the same edge.");
            sketch.Undo();
            VerifyParity(sketch.Objects.Single(mark => mark.Id == edge.Id).TargetBlockId == b.Id,
                "Undo did not restore the original port.");

            var current = sketch.Objects.Single(mark => mark.Id == rectangle.Id);
            sketch.SelectedId = current.Id;
            var turnCenter = current.Bounds().Center;
            var grip = new Pt(turnCenter.X, current.Y - 21 / scene.Zoom);
            DragCanvas(grip, Affine.Rotate(turnCenter, 30).Map(grip), KeyModifiers.Shift);
            VerifyParity(current.Transform is { } transform && Math.Abs(transform.M12 - .5) < .05,
                "The single-object rotation handle did not rotate and snap the object.");

            var previous = preferences.For(Tool.Highlight);
            sketch.SelectedId = marker.Id;
            Rebuild();
            var quickPalette = ShowColours(toolOptionsAction);
            ((Control)quickPalette.Content!).GetVisualDescendants().OfType<Button>()
                .Single(button => Equals(button.Content, Words.T("Outline and shadow"))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var editor = (Avalonia.Controls.Flyout)Avalonia.Controls.Primitives.FlyoutBase.GetAttachedFlyout(toolOptionsAction)!;
            var contentPanel = (Control)editor.Content!;
            contentPanel.GetVisualDescendants().OfType<CheckBox>().Single(box => Equals(box.Content, Words.T("Outline"))).IsChecked = true;
            contentPanel.GetVisualDescendants().OfType<Slider>().Single(slider =>
                Avalonia.Automation.AutomationProperties.GetName(slider) == Words.T("Outline width")).Value = 6;
            contentPanel.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("Apply")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var outlined = sketch.Selected;
            VerifyParity(outlined is { HighlightOutline: true, TextOutlineWidth: 6 },
                $"Marker outline was not applied. Enabled: {outlined?.HighlightOutline}, width: {outlined?.TextOutlineWidth}.");
            var currentDefault = preferences.For(Tool.Highlight);
            VerifyParity(currentDefault.HighlightOutline == previous.HighlightOutline &&
                currentDefault.TextOutlineWidth == previous.TextOutlineWidth,
                "Marker outline unexpectedly changed the future tool settings.");

            ChooseTool(Tool.RemoveStrip);
            DragCanvas(new Pt(0, 133), new Pt(460, 157));
            VerifyParity(sketch.Width == 480 && sketch.Height is >= 295 and <= 297 && sketch.Objects.Count == 1 && sketch.ScreenshotLayer != null,
                "Strip removal did not join the two remaining parts.");
            sketch.Undo();
            VerifyParity(sketch.Height == 320 && sketch.Objects.Count == 6, "Undo lost the objects removed with the strip.");
        }
        finally { CloseTab(sketch, remember: false); }
        Switch(initial);
        ChooseTool(Tool.Select);
        Fit();
        await Task.Delay(45);
        Console.WriteLine("PASS rotated padded .shot, fixed Shift anchor, single rotation, reconnect, isolated marker style and undoable strip removal.");
    }
    internal async Task CheckNewSettingsAndClear(string report)
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        async Task<Window> Opened(string title)
        {
            for (int attempt = 0; attempt < 20; attempt++)
            {
                await Task.Delay(25);
                if (desktop.Windows.FirstOrDefault(window => window.IsVisible && window.Title == Words.T(title)) is Window dialog)
                {
                    dialog.UpdateLayout();
                    return dialog;
                }
            }
            throw new InvalidOperationException($"The {title} dialog did not open.");
        }

        void Click(Window window, string button) =>
            window.GetVisualDescendants().OfType<Button>().Single(control => Equals(control.Content, Words.T(button)))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

        string beforeLanguages = preferences.OcrLanguage;
        string beforeFormat = preferences.ExportFormat;
        int beforeQuality = preferences.JpegQuality;
        var beforeColours = preferences.PaletteColors.ToList();
        try
        {
            var settingsTask = Settings();
            var settings = await Opened("Settings");
            var sections = settings.GetVisualDescendants().OfType<TabControl>().Single();
            sections.SelectedIndex = 2;
            await Task.Delay(90);
            settings.UpdateLayout();
            foreach (var choice in settings.GetVisualDescendants().OfType<CheckBox>()
                         .Where(field => field.Tag is string code && Preferences.OcrCodes.Contains(code)))
                choice.IsChecked = choice.Tag is "spa" or "fra";
            sections.SelectedIndex = 4;
            await Task.Delay(90);
            settings.UpdateLayout();
            settings.GetVisualDescendants().OfType<ComboBox>().Single(control => control.IsEffectivelyVisible).SelectedItem = "JPEG";
            settings.GetVisualDescendants().OfType<Slider>().Single(control => control.IsEffectivelyVisible).Value = 71;
            CaptureUi(settings, $"{report}-settings-export.png");
            Click(settings, "Apply");
            await settingsTask;
            var saved = Preferences.Load(PlatformServices.SettingsPath);
            VerifyParity(saved.OcrLanguage == "spa+fra" && saved.ExportFormat == "JPEG" && saved.JpegQuality == 71,
                "Settings did not save the custom OCR subset and export preferences.");

            var paletteTask = Colour(this, "#FF2376A9");
            var palette = await Opened("Colour");
            var swatch = palette.GetVisualDescendants().OfType<Button>()
                .First(button => button.ContextMenu?.Items.OfType<MenuItem>().Any(item => Equals(item.Header, Words.T("Save current colour here"))) == true);
            swatch.ContextMenu!.Items.OfType<MenuItem>().First().RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Click(palette, "Cancel");
            await paletteTask;
            VerifyParity(SavedPalette.At(Preferences.Load(PlatformServices.SettingsPath), 0) == "#FF2376A9",
                "The custom colour did not persist in its palette slot.");
        }
        finally
        {
            preferences.OcrLanguage = beforeLanguages;
            preferences.ExportFormat = beforeFormat;
            preferences.JpegQuality = beforeQuality;
            preferences.PaletteColors = beforeColours;
            preferences.Save(PlatformServices.SettingsPath);
        }

        var initial = Active;
        var document = new Document
        {
            Width = 200, Height = 120, CanvasColor = "#FF527DAC",
            Objects = { new Mark { Tool = Tool.Text, Text = "Old text", X = 35, Y = 35, FontSize = 17 } }
        };
        AddDocument(document);
        try
        {
            var clearTask = ClearArea(document, new Box(26, 27, 112, 45));
            var dialog = await Opened("Clear to background");
            Click(dialog, "Transparent");
            Click(dialog, "Apply");
            await clearTask;
            using var image = SKBitmap.Decode(RenderEngine.Png(document));
            VerifyParity(document.Selected is { ReplacesUnderlay: true } &&
                image.GetPixel(45, 42).Alpha == 0 && image.GetPixel(170, 100).Alpha == 255,
                "Clearing to transparent must replace underlying pixels inside the editable patch.");
            document.Undo();
            VerifyParity(document.Objects.Count == 1 && !document.CanUndo, "The clear patch did not undo in one operation.");
        }
        finally
        {
            CloseTab(document, remember: false);
            Switch(initial);
            Fit();
        }
        Console.WriteLine("PASS export settings, custom palette persistence, independent OCR subset and editable transparent clearing.");
    }
}
