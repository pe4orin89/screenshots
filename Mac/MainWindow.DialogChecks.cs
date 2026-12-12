using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media.Imaging;
using Avalonia.Media;
using SkiaSharp;
using Avalonia.VisualTree;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    internal async Task CheckStitchFromEmptyWorkspace()
    {
        if (documents.Count != 0) return;
        imageAction.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        var menu = imageAction.ContextMenu;
        var stitch = menu?.Items.OfType<MenuItem>().SingleOrDefault(item => Equals(item.Header, Words.T("Stitch images")));
        if (menu?.IsOpen != true || stitch?.IsEnabled != true)
            throw new InvalidOperationException("Stitch images is unavailable in the empty editor’s Image menu.");
        stitch.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        menu.Close();
        await Task.Delay(100);
        var desktop = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var dialog = desktop.Windows.SingleOrDefault(candidate => candidate.IsVisible && candidate.Title == Words.T("Stitch images"));
        if (dialog == null) throw new InvalidOperationException("The Image menu did not open the stitching dialog.");
        dialog.Close();
        Console.WriteLine("PASS Image menu opens stitching from an empty editor.");
    }

    internal async Task CheckDialogLayouts(string report)
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        string originalTheme = preferences.Theme;
        var original = Active.Objects.First(mark => mark.Tool == Tool.Text);
        var style = preferences.CaptureStyle("Visual check", original);
        style.Tools[Tool.Text].Fill = "#FFF5D69F";
        try
        {
            foreach (var (theme, suffix) in new[] { ("Blue", "blue"), ("Graphite", "graphite"), ("Light", "light") })
            {
                preferences.Theme = theme;
                ApplyTheme();
                await Task.Delay(400);
                var expectedBackground = ((ISolidColorBrush)Palette["PropertiesSurface"]).Color;

                async Task Capture(Task opened, string title, string name)
                {
                    Window? dialog = null;
                    for (int attempt = 0; attempt < 16 && dialog == null; attempt++)
                    {
                        await Task.Delay(100);
                        if (opened.IsFaulted) await opened;
                        dialog = desktop.Windows.FirstOrDefault(window => window.IsVisible && window.Title == Words.T(title));
                    }
                    if (dialog == null) throw new InvalidOperationException($"Dialog {title} did not open in {theme}.");
                    await Task.Delay(180);
                    dialog.UpdateLayout();
                    var actions = dialog.GetVisualDescendants().OfType<Button>().FirstOrDefault(button =>
                        button.IsVisible && (button.Classes.Contains("primary") || button.IsCancel));
                    if (dialog.ClientSize.Height > dialog.MaxHeight + 1 || actions == null)
                        throw new InvalidOperationException($"Dialog {title} does not fit or has no visible footer in {theme}.");
                    var buttonLocation = actions.TranslatePoint(default, dialog);
                    if (buttonLocation == null || buttonLocation.Value.Y + actions.Bounds.Height > dialog.ClientSize.Height + 1)
                        throw new InvalidOperationException($"Dialog {title} clips its actions in {theme}.");
                    CheckCenteredButtons(dialog);
                    string path = $"{report}-{name}-{suffix}.png";
                    for (int attempt = 0; ; attempt++)
                    {
                        using var bitmap = new RenderTargetBitmap(new PixelSize((int)Math.Ceiling(dialog.ClientSize.Width), (int)Math.Ceiling(dialog.ClientSize.Height)), new Vector(96, 96));
                        bitmap.Render(dialog);
                        bitmap.Save(path);
                        using var rendered = SKBitmap.Decode(path);
                        var pixel = rendered.GetPixel(4, 4);
                        if (pixel.Red == expectedBackground.R && pixel.Green == expectedBackground.G && pixel.Blue == expectedBackground.B) break;
                        if (attempt == 4)
                            throw new InvalidOperationException($"Dialog {title} did not render the {theme} background. Got {pixel}, expected {expectedBackground}.");
                        dialog.InvalidateVisual();
                        await Task.Delay(180);
                    }
                    if (name == "settings")
                    {
                        var choices = dialog.GetVisualDescendants().OfType<RadioButton>()
                            .Where(button => button.GroupName == "editor-theme").ToArray();
                        if (choices.Length != ThemeChoices.Length || !Equals(choices.Single(item => item.IsChecked == true).Tag, theme))
                            throw new InvalidOperationException("The theme picker does not show the current theme.");
                        foreach (var choice in choices)
                        {
                            choice.IsChecked = true;
                            if (choices.Single(item => item.IsChecked == true) != choice || preferences.Theme != theme)
                                throw new InvalidOperationException("A pending theme must stay local to Settings until Apply.");
                        }
                    }
                    if (name == "settings" && theme == "Blue")
                    {
                        var sections = dialog.GetVisualDescendants().OfType<TabControl>().Single();
                        sections.SelectedIndex = 1;
                        await Task.Delay(240);
                        dialog.UpdateLayout();
                        if (dialog.GetVisualDescendants().OfType<TextBox>().Count(field => field.IsReadOnly && field.IsVisible) != CaptureShortcuts.Length)
                            throw new InvalidOperationException("Capture settings lost a shortcut recorder.");
                        CaptureUi(dialog, $"{report}-settings-capture.png");
                        sections.SelectedIndex = 2;
                        await Task.Delay(240);
                        dialog.UpdateLayout();
                        var ocrLanguages = dialog.GetVisualDescendants().OfType<CheckBox>()
                            .Where(field => field.IsEffectivelyVisible && field.Tag is string code && Preferences.OcrCodes.Contains(code)).ToArray();
                        if (ocrLanguages.Length != 5 || !ocrLanguages.Any(field => field.IsChecked == true))
                            throw new InvalidOperationException("Recognition settings lost the independent OCR language choices.");
                        CaptureUi(dialog, $"{report}-settings-ocr.png");
                    }
                    if (name == "style") await CheckStyleCardFields(dialog, report, suffix);
                    dialog.Close();
                    await opened;
                }

                await Capture(Settings(), "Settings", "settings");
                await Capture(EditReplacement(Active, original.Clone(), original: original), "Replace text", "replace");
                await Capture(CanvasSettings(), "Canvas", "canvas");
                await Capture(Colour(this, "#FF537BBA"), "Colour", "colour");
                await Capture(EditStyle(style, true), "Style card", "style");
                await Capture(ShowHistory(), "Screenshot history", "history");
                await Capture(StitchImages(), "Stitch images", "stitch");
                await Capture(Help(), "Help", "help");
            }
        }
        finally
        {
            preferences.Theme = originalTheme;
            ApplyTheme();
        }
        await CheckHelpLanguages(desktop, report);
        Console.WriteLine("PASS modal layout and centred buttons for settings, text replacement, canvas, palette, styles, history, stitching and help in all three themes.");
    }

    private async Task CheckHelpLanguages(IClassicDesktopStyleApplicationLifetime desktop, string report)
    {
        string originalLanguage = Words.Current;
        var originalHotkeys = mainEditor.captureHotkeys;
        const string customShortcut = "Option+Z";
        mainEditor.captureHotkeys = ReadCaptureHotkeys([customShortcut, .. CaptureShortcuts.Skip(1).Select(item => item.DefaultGesture)]);
        try
        {
            foreach (var (language, title, firstSentence) in new[]
            {
                ("en", "Help", "Use the arrow"), ("ru", "Справка", "Стрелка рядом"), ("es", "Ayuda", "Usa la flecha"),
                ("fr", "Aide", "La flèche à côté"), ("de", "Hilfe", "Über den Pfeil")
            })
            {
                Words.Current = language;
                var shown = Help();
                var window = desktop.Windows.Single(candidate => candidate.IsVisible && candidate.Title == title);
                try
                {
                    window.UpdateLayout();
                    if (!window.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text?.StartsWith(firstSentence, StringComparison.Ordinal) == true))
                        throw new InvalidOperationException($"Help instructions did not render in {language}.");
                    window.GetVisualDescendants().OfType<TabControl>().Single().SelectedIndex = 1;
                    window.UpdateLayout();
                    if (!window.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == customShortcut))
                        throw new InvalidOperationException($"Help did not show the current capture shortcut in {language}.");
                    if (language == originalLanguage) CaptureUi(window, $"{report}-help-shortcuts.png");
                }
                finally { window.Close(); }
                await shown;
            }
        }
        finally
        {
            mainEditor.captureHotkeys = originalHotkeys;
            Words.Current = originalLanguage;
        }
        Console.WriteLine("PASS Help uses all five interface languages and displays the current capture shortcuts.");
    }

    private static async Task CheckStyleCardFields(Window dialog, string report, string theme)
    {
        var picker = dialog.GetVisualDescendants().OfType<ComboBox>().Single();
        var preview = dialog.GetVisualDescendants().OfType<Image>().Single();
        byte[] Sample()
        {
            using var stream = new MemoryStream();
            ((Bitmap)preview.Source!).Save(stream);
            return stream.ToArray();
        }
        async Task VerifySlider(Slider slider, params double[] values)
        {
            byte[] previousSample = Sample();
            foreach (double value in values)
            {
                slider.Value = value;
                await Task.Delay(55);
                byte[] next = Sample();
                if (Math.Abs(slider.Value - value) > .001 || previousSample.SequenceEqual(next))
                    throw new InvalidOperationException($"The {AutomationProperties.GetName(slider)} sample did not change at {value}.");
                previousSample = next;
            }
        }
        var name = dialog.GetVisualDescendants().OfType<TextBox>().Single(input =>
            AutomationProperties.GetName(input) == Words.T("Style name"));
        if (name.TextAlignment != TextAlignment.Center)
            throw new InvalidOperationException("The style name does not align to the centre of its field.");

        var noBackground = dialog.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, Words.T("No background")));
        byte[] filled = Sample();
        noBackground.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
        if (!noBackground.Classes.Contains("selected") || filled.SequenceEqual(Sample()))
            throw new InvalidOperationException("The style card did not clear the sample text background.");

        byte[] previewBefore = Sample();
        var fontSlider = dialog.GetVisualDescendants().OfType<Slider>().Single(slider =>
            AutomationProperties.GetName(slider) == Words.T("Font size"));
        var autoFit = dialog.GetVisualDescendants().OfType<CheckBox>().Single(box => Equals(box.Content, Words.T("Auto-fit text")));
        fontSlider.Value = 41;
        await Task.Delay(70);
        if (previewBefore.SequenceEqual(Sample()))
            throw new InvalidOperationException("The style card slider did not update its sample.");

        using var overview = theme == "blue" ? SKSurface.Create(new SKImageInfo(728, 7 * 130)) : null;
        using var face = SKTypeface.FromFamilyName("Helvetica", SKFontStyle.Bold);
        using var label = new SKPaint { Typeface = face, TextSize = 14, Color = new SKColor(34, 54, 77), IsAntialias = true };
        overview?.Canvas.Clear(new SKColor(226, 233, 243));
        byte[]? previous = null;
        double? sliderLeft = null, valueLeft = null;
        for (int i = 0; i < Appearance.Tools.Length; i++)
        {
            var tool = Appearance.Tools[i];
            picker.SelectedIndex = i;
            dialog.UpdateLayout();
            byte[] sample = Sample();
            if (sample.SequenceEqual(previous ?? []) || noBackground.IsEffectivelyVisible != (tool == Tool.Text))
                throw new InvalidOperationException($"The style card did not refresh its controls and preview for {tool}.");
            if (autoFit.IsEffectivelyVisible != (tool == Tool.ProcessBlock))
                throw new InvalidOperationException($"Auto-fit is shown in the wrong style card for {tool}.");
            previous = sample;
            using var pixels = SKBitmap.Decode(sample);
            if (tool == Tool.Ellipse)
            {
                var backdrop = pixels.GetPixel(0, 0);
                var rows = Enumerable.Range(0, pixels.Height).Where(y => pixels.GetPixel(pixels.Width / 2, y) != backdrop).ToArray();
                var columns = Enumerable.Range(0, pixels.Width).Where(x => pixels.GetPixel(x, pixels.Height / 2) != backdrop).ToArray();
                if (rows.Length == 0 || columns.Length == 0 || rows[0] == 0 || rows[^1] == pixels.Height - 1 ||
                    (columns[^1] - columns[0]) / (double)(rows[^1] - rows[0]) is < 1.3 or > 2.4)
                    throw new InvalidOperationException("The ellipse sample is clipped or has incorrect proportions.");
            }
            if (overview != null)
            {
                int x = 12 + i % 2 * 358, y = 10 + i / 2 * 130;
                overview.Canvas.DrawText(Words.T(ToolName(tool)), x, y + 14, label);
                overview.Canvas.DrawBitmap(pixels, new SKRect(x, y + 22, x + 346, y + 118));
            }
            var sliders = dialog.GetVisualDescendants().OfType<Slider>().Where(slider => slider.IsEffectivelyVisible).ToArray();
            foreach (var slider in sliders)
            {
                var input = ((Grid)slider.Parent!).Children.OfType<TextBox>().Single();
                var track = slider.TranslatePoint(default, dialog)!.Value;
                var value = input.TranslatePoint(default, dialog)!.Value;
                sliderLeft ??= track.X;
                valueLeft ??= value.X;
                if (Math.Abs(track.X - sliderLeft.Value) > 1 || Math.Abs(value.X - valueLeft.Value) > 1 ||
                    track.X + slider.Bounds.Width > value.X || input.Bounds.Right <= input.Bounds.Left ||
                    value.X + input.Bounds.Width > dialog.ClientSize.Width)
                    throw new InvalidOperationException($"Style fields for {tool} do not align in {theme}.");
            }
            if (tool == Tool.ProcessConnector && theme == "blue")
            {
                var thickness = sliders.Single();
                double original = thickness.Value;
                thickness.Value = 25;
                await Task.Delay(60);
                byte[] thicker = Sample();
                thickness.Value = thickness.Maximum;
                await Task.Delay(60);
                if (sample.SequenceEqual(thicker) || thicker.SequenceEqual(Sample()))
                    throw new InvalidOperationException("The connector's preview stopped growing before the end of its thickness slider.");
                thickness.Value = original;
                await Task.Delay(60);
            }
            if (theme == "blue" && tool is Tool.Text or Tool.ProcessBlock or Tool.Step)
            {
                await Task.Delay(55);
                double original = fontSlider.Value;
                await VerifySlider(fontSlider, 76, 108, 120);
                var field = ((Grid)fontSlider.Parent!).Children.OfType<TextBox>().Single();
                byte[] previousSize = Sample();
                foreach (string size in new[] { "260", "600" })
                {
                    field.Text = size;
                    await Task.Delay(55);
                    byte[] next = Sample();
                    if (fontSlider.Value != int.Parse(size) || previousSize.SequenceEqual(next))
                        throw new InvalidOperationException($"The {tool} preview stopped growing at size {size}.");
                    previousSize = next;
                }
                if (tool == Tool.ProcessBlock) CaptureUi(dialog, $"{report}-style-large-process-text.png");
                fontSlider.Value = original;
                await Task.Delay(55);
            }
            if (theme == "blue" && tool == Tool.Arrow)
            {
                var thickness = sliders.Single(slider => AutomationProperties.GetName(slider) == Words.T("Thickness"));
                var roundness = sliders.Single(slider => AutomationProperties.GetName(slider) == Words.T("Roundness"));
                var bend = sliders.Single(slider => AutomationProperties.GetName(slider) == Words.T("Bend"));
                double originalWidth = thickness.Value, originalRoundness = roundness.Value, originalBend = bend.Value;
                await VerifySlider(thickness, 25, 55, 80);
                await VerifySlider(roundness, 25, 70, 100);
                await VerifySlider(bend, -.55, -1, 1);
                CaptureUi(dialog, $"{report}-style-arrow-bend.png");
                thickness.Value = originalWidth;
                roundness.Value = originalRoundness;
                bend.Value = originalBend;
                await Task.Delay(55);
            }
            if (theme == "blue" && tool is Tool.ProcessBlock or Tool.Arrow or Tool.Pixelate)
            {
                await Task.Delay(70);
                CaptureUi(dialog, $"{report}-style-{tool.ToString().ToLowerInvariant()}.png");
            }
            if (tool == Tool.ProcessBlock)
            {
                byte[] fixedSize = Sample();
                autoFit.IsChecked = true;
                dialog.UpdateLayout();
                if (fontSlider.IsEffectivelyVisible || fixedSize.SequenceEqual(Sample()))
                    throw new InvalidOperationException("Auto-fit did not update the block style preview.");
                if (theme == "blue") CaptureUi(dialog, $"{report}-style-auto-fit.png");
                autoFit.IsChecked = false;
            }
        }
        if (overview != null)
        {
            using var image = overview.Snapshot();
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            using var output = File.Create($"{report}-style-samples.png");
            png.SaveTo(output);
        }
        picker.SelectedIndex = Array.IndexOf(Appearance.Tools, Tool.Text);
        await Task.Delay(70);
        if (fontSlider.Value != 41)
            throw new InvalidOperationException("Changing style tools discarded the previous tool's font size.");
        var shadow = dialog.GetVisualDescendants().OfType<ShadowEditor>().Single();
        var beforeShadow = Sample();
        shadow.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;
        await Task.Delay(100);
        var dial = shadow.GetVisualDescendants().OfType<ShadowOffsetDial>().Single();
        dial.PickAt(new Point(53, 57));
        var blur = shadow.GetVisualDescendants().OfType<Slider>().Single(slider =>
            AutomationProperties.GetName(slider) == Words.T("Blur"));
        blur.Value = 8;
        dialog.UpdateLayout();
        var scrolling = shadow.GetVisualAncestors().OfType<ScrollViewer>().First();
        scrolling.ScrollToEnd();
        await Task.Delay(100);
        dialog.UpdateLayout();
        var previewTop = dialog.GetVisualDescendants().OfType<Image>().Single().TranslatePoint(default, dialog);
        if (beforeShadow.SequenceEqual(Sample()) || previewTop is not { Y: >= 0 } || dial.Bounds.Width < 70)
            throw new InvalidOperationException("The shadow dial and live style preview must stay visible together.");
        CaptureUi(dialog, $"{report}-style-shadow-{theme}.png");
        picker.SelectedIndex = Array.IndexOf(Appearance.Tools, Tool.Ellipse);
        if (shadow.Settings != null) throw new InvalidOperationException("The text shadow leaked into ellipse settings.");
        picker.SelectedIndex = Array.IndexOf(Appearance.Tools, Tool.Text);
        if (shadow.Settings is not { Enabled: true, Blur: 8, OffsetX: > 0, OffsetY: > 0 })
            throw new InvalidOperationException("Changing style tools lost the text shadow.");
    }

    internal async Task CheckCompactToolbar(string report)
    {
        double previousWidth = Width, previousHeight = Height;
        string previousTheme = preferences.Theme;
        Rect OnWindow(Control control) => new(control.TranslatePoint(default, this)!.Value, control.Bounds.Size);

        void CheckRow(Control container, int minimum)
        {
            var row = OnWindow(container);
            var buttons = container.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible)
                .Select(OnWindow).OrderBy(bounds => bounds.Left).ToArray();
            if (buttons.Length < minimum || buttons[0].Left < 0 || buttons[^1].Right > ClientSize.Width ||
                buttons.Any(bounds => Math.Abs(bounds.Center.Y - row.Center.Y) > 1) ||
                buttons.Zip(buttons.Skip(1)).Any(pair => pair.First.Right > pair.Second.Left + .5))
                throw new InvalidOperationException($"Toolbar buttons do not fit in one row at width {ClientSize.Width}.");
        }

        void CheckPlacement(bool fitted)
        {
            var island = OnWindow(toolIsland);
            var canvas = OnWindow(viewport);
            if (island.Top < canvas.Top || island.Bottom > canvas.Top + 52 ||
                Math.Abs(island.Center.X - canvas.Center.X) > 1)
                throw new InvalidOperationException("The tool island is not centred at the top of the canvas viewport.");
            if (fitted && OnWindow(canvasFrame).Top < island.Bottom + 4)
                throw new InvalidOperationException("The tool island overlaps the fitted image.");
            if (!tools.Children.Contains(imageAction) ||
                tools.Children.OfType<Button>().Count(button => button.IsEffectivelyVisible) != PrimaryTools.Length + 2)
                throw new InvalidOperationException("The island lost a primary tool or its Image button.");
            CheckRow(toolIslandRow, PrimaryTools.Length + 3);
            CheckRow(documentToolbar, 7);
        }
        try
        {
            foreach (string theme in new[] { "Blue", "Graphite", "Light" })
            {
                string suffix = theme.ToLowerInvariant();
                preferences.Theme = theme;
                ApplyTheme();
                ChooseTool(Tool.ProcessBlock);
                Width = 1320;
                Height = previousHeight;
                await Task.Delay(150);
                Fit();
                UpdateLayout();
                CheckPlacement(fitted: true);
                CheckCenteredButtons(this);
                CaptureUi(this, $"{report}-island-{suffix}.png");

                Width = MinWidth;
                Height = MinHeight;
                await Task.Delay(150);
                Fit();
                UpdateLayout();
                CheckPlacement(fitted: true);
                CheckCenteredButtons(this);
                if (!toolOptionsAction.IsEffectivelyVisible || properties.IsEffectivelyVisible)
                    throw new InvalidOperationException("The window at minimum width must show one button for tool options.");
                CaptureUi(this, $"{report}-island-compact-{suffix}.png");
                if (theme == "Blue") CaptureUi(this, $"{report}-toolbar-compact.png");

                var fullViewport = OnWindow(viewport);
                double fittedZoom = scene.Zoom;
                toolIslandRow.IsVisible = false;
                UpdateLayout();
                Fit();
                if (OnWindow(viewport) != fullViewport || scene.Zoom != fittedZoom)
                    throw new InvalidOperationException("The island changes the available canvas space or Fit scale.");
                toolIslandRow.IsVisible = true;
                UpdateLayout();

                var beforeZoom = OnWindow(toolIsland);
                ZoomAt(2 / scene.Zoom, new Point(scene.Width / 2, scene.Height / 2));
                UpdateLayout();
                viewport.Offset = new Vector(viewport.Offset.X, 0);
                UpdateLayout();
                if (OnWindow(scene).Top < beforeZoom.Bottom + 4)
                    throw new InvalidOperationException("The top edge cannot be reached below the floating tools at 200%.");
                if (theme == "Blue") CaptureUi(this, $"{report}-island-zoomed.png");
                viewport.Offset = new Vector(viewport.Offset.X, viewport.Extent.Height - viewport.Viewport.Height);
                UpdateLayout();
                CheckPlacement(fitted: false);
                if (OnWindow(toolIsland) != beforeZoom || OnWindow(scene).Bottom > fullViewport.Bottom + 1)
                    throw new InvalidOperationException("Scrolling shifted the island or left the bottom edge unreachable.");
            }

            ChooseTool(Tool.Select);
            toolButtons[Tool.RegionSelect].RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            if (scene.Tool != Tool.RegionSelect || !toolButtons[Tool.RegionSelect].Classes.Contains("selected") ||
                extraTools.Classes.Contains("selected"))
                throw new InvalidOperationException("The island region button did not activate area copying.");
            ChooseTool(Tool.ProcessBlock);
            UpdateLayout();
            await CheckIslandDrag();
            double viewportHeight = viewport.Bounds.Height;
            ToggleFocus();
            UpdateLayout();
            if (toolIslandRow.IsEffectivelyVisible || viewport.Bounds.Height <= viewportHeight)
                throw new InvalidOperationException("Focus mode must hide the island and expand the viewport to the window.");
            ToggleFocus();
            UpdateLayout();

            var original = Active;
            int tabCount = documents.Count;
            void CheckNewTab()
            {
                var added = Active;
                string prefix = Words.T("Canvas") + " ";
                if (added == original || documents.Count != tabCount + 1 ||
                    !added.Title.StartsWith(prefix, StringComparison.Ordinal) ||
                    !TimeOnly.TryParseExact(added.Title[prefix.Length..], "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    throw new InvalidOperationException("The new canvas tab title must display hours and minutes.");
                CloseTab(added);
            }
            tabs.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            CheckNewTab();

            imageAction.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            var imageMenu = imageAction.ContextMenu;
            if (imageMenu == null || !imageMenu.IsOpen || imageMenu.Placement != PlacementMode.BottomEdgeAlignedRight ||
                new[] { "Canvas", "Recognise text" }.Any(label =>
                    !imageMenu.Items.OfType<MenuItem>().Any(item => Equals(item.Header, Words.T(label)))))
                throw new InvalidOperationException("The Image button did not open its canvas commands below the island.");
            await WaitForMenu(imageMenu);
            if (imageMenu.PointToScreen(default).Y < imageAction.PointToScreen(new Point(0, imageAction.Bounds.Height)).Y - 2)
                throw new InvalidOperationException("The Image menu appeared above its button.");
            CheckMenuIcons(imageMenu);
            CheckMenuIcons(scene.ContextMenu!);
            CaptureUi(imageMenu, $"{report}-image-menu.png");
            imageMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, Words.T("New canvas")))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            imageMenu.Close();
            CheckNewTab();

            var moreIcon = extraTools.Content;
            ChooseTool(Tool.Ellipse);
            foreach (var (theme, nextTool) in new[] { ("Blue", Tool.Pen), ("Graphite", Tool.Blur), ("Light", Tool.Magnify) })
            {
                preferences.Theme = theme;
                ApplyTheme();
                extraTools.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                var overflow = extraTools.ContextMenu!;
                var tools = overflow.Items.OfType<MenuItem>().ToArray();
                if (!overflow.IsOpen || tools.Length != AdditionalTools.Length)
                    throw new InvalidOperationException("The island menu did not reopen with all secondary tools.");
                CheckMenuIcons(overflow);
                var active = tools.Single(item => item.Classes.Contains("active-tool"));
                if (!Equals(active.Header, Words.T(ToolName(scene.Tool))))
                    throw new InvalidOperationException("The menu highlighted the wrong tool.");
                await WaitForMenu(overflow);
                overflow.UpdateLayout();
                string path = $"{report}-active-tool-{theme.ToLowerInvariant()}.png";
                CaptureUi(overflow, path);
                var point = active.TranslatePoint(new Point(active.Bounds.Width - 10, active.Bounds.Height / 2), overflow)!.Value;
                using (var menuImage = SKBitmap.Decode(path))
                {
                    var background = menuImage.GetPixel((int)point.X, (int)point.Y);
                    var selected = ((ISolidColorBrush)Palette["Selected"]).Color;
                    if (background.Red != selected.R || background.Green != selected.G || background.Blue != selected.B)
                        throw new InvalidOperationException($"The active row was not painted with the {theme} selection colour.");
                }
                tools.Single(item => Equals(item.Header, Words.T(ToolName(nextTool))))
                    .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                overflow.Close();
                if (scene.Tool != nextTool || !extraTools.Classes.Contains("selected") || !ReferenceEquals(extraTools.Content, moreIcon))
                    throw new InvalidOperationException("The selected tool must preserve the three-dot menu button.");
            }

            ChooseTool(Tool.Highlight);
            if (!colour.IsVisible || form.IsVisible)
                throw new InvalidOperationException("The highlighter must have colour and no shape options.");
            foreach (var (tool, title) in new[] { (Tool.Highlight, "Colour"), (Tool.Blur, "Strength"), (Tool.Magnify, "Strength") })
            {
                ChooseTool(tool);
                toolOptionsAction.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                if (toolOptionsAction.ContextMenu?.IsOpen == true || FlyoutBase.GetAttachedFlyout(toolOptionsAction) is not Flyout
                    { IsOpen: true, Content: StackPanel panel } direct || ((DockPanel)panel.Children[0]).Children.OfType<TextBlock>().Single().Text != Words.T(title))
                    throw new InvalidOperationException($"{tool} did not open {title} on its first click.");
                direct.Hide();
            }

            ChooseTool(Tool.ProcessBlock);
            toolOptionsAction.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            var options = toolOptionsAction.ContextMenu!;
            var entries = options.Items.OfType<MenuItem>().Select(item => item.Header).ToArray();
            if (!options.IsOpen || new[] { "Colour", "Shape", "Text options" }.Any(label => !entries.Contains(Words.T(label))))
                throw new InvalidOperationException("The compact options menu lost a tool command.");
            CheckMenuIcons(options);
            options.Items.OfType<MenuItem>().Single(item => Equals(item.Header, Words.T("Text options")))
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            options.Close();
            await Task.Delay(200);
            if (FlyoutBase.GetAttachedFlyout(toolOptionsAction) is not Flyout { Content: Control textPanel } flyout ||
                !textPanel.GetVisualDescendants().OfType<AutoCompleteBox>().Any(field => field.IsVisible))
                throw new InvalidOperationException("Text formatting popover does not show the font field.");
            var presenter = textPanel.GetVisualAncestors().OfType<FlyoutPresenter>().First();
            CaptureUi(presenter, $"{report}-text-options.png");
            flyout.Hide();
        }
        finally
        {
            preferences.Theme = previousTheme;
            ApplyTheme();
            ChooseTool(Tool.Select);
            Width = previousWidth;
            Height = previousHeight;
            UpdateLayout();
            Fit();
        }
        Console.WriteLine("PASS floating island layout, repeated tool switching through the three-dot menu, canvas viewport and tab titles.");
        Console.WriteLine("PASS centred editor buttons, menu command icons and no highlighter shape controls.");
        Console.WriteLine("PASS a single tool option opens directly and multiple options use a menu.");
    }

    internal async Task CheckStylesPopover(string report)
    {
        var originalStyles = preferences.Styles;
        var originalStyle = preferences.SelectedStyleId;
        string originalTheme = preferences.Theme;
        double originalWidth = Width, originalHeight = Height;
        try
        {
            Width = MinWidth;
            Height = MinHeight;
            foreach (string theme in new[] { "Blue", "Graphite", "Light" })
            {
                preferences.Theme = theme;
                ApplyTheme();
                await Task.Delay(150);
                UpdateLayout();
                foreach (int count in new[] { 5, 7 })
                {
                    preferences.Styles = Enumerable.Range(1, count).Select(index => preferences.CaptureStyle($"Style {index}")).ToList();
                    preferences.SelectedStyleId = preferences.Styles[0].Id;
                    stylesAction.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
                    if (FlyoutBase.GetAttachedFlyout(stylesAction) is not Flyout { Content: Control panel } flyout)
                        throw new InvalidOperationException("The Styles button did not open its popover.");
                    try
                    {
                        await Task.Delay(150);
                        var presenter = panel.GetVisualAncestors().OfType<FlyoutPresenter>().First();
                        presenter.UpdateLayout();
                        var list = panel.GetVisualDescendants().OfType<ListBox>().Single();
                        var scroll = (ScrollViewer)list.Scroll!;
                        var clip = scroll.GetVisualDescendants().OfType<ScrollContentPresenter>()
                            .First(part => part.TemplatedParent == scroll);
                        var outerScroll = list.GetVisualAncestors().OfType<ScrollViewer>().First();
                        int[] VisibleRows() => Enumerable.Range(0, count).Where(index =>
                        {
                            if (list.ContainerFromIndex(index) is not Control row || row.TranslatePoint(default, clip) is not Point top)
                                return false;
                            return top.Y >= -.5 && top.Y + row.Bounds.Height <= clip.Bounds.Height + .5;
                        }).ToArray();

                        var rows = VisibleRows();
                        if (!rows.SequenceEqual(Enumerable.Range(0, 5)) || list.SelectedIndex != 0 ||
                            (scroll.Extent.Height > scroll.Viewport.Height + .5) != (count > 5))
                            throw new InvalidOperationException($"{theme}: expected styles 1–5 fully visible with {count} styles. Visible indices: {string.Join(", ", rows)}.");

                        foreach (string label in new[] { "Apply", "Edit", "Update from tools", "Save new style" })
                        {
                            var button = panel.GetVisualDescendants().OfType<Button>().Single(item => Equals(item.Content, Words.T(label)));
                            if (!button.IsEnabled || button.TranslatePoint(default, outerScroll) is not Point top ||
                                top.Y < 0 || top.Y + button.Bounds.Height > outerScroll.Viewport.Height + .5)
                                throw new InvalidOperationException($"{theme}: the Styles popover clips or disables {label}.");
                        }
                        if (count == 5) CaptureUi(presenter, $"{report}-styles-popover-{theme.ToLowerInvariant()}.png");
                        else
                        {
                            scroll.Offset = new Vector(0, scroll.Extent.Height - scroll.Viewport.Height);
                            presenter.UpdateLayout();
                            if (!VisibleRows().SequenceEqual(Enumerable.Range(2, 5)))
                                throw new InvalidOperationException($"{theme}: the Styles list cannot scroll to the last style.");
                        }
                    }
                    finally { flyout.Hide(); }
                }
            }
        }
        finally
        {
            preferences.Styles = originalStyles;
            preferences.SelectedStyleId = originalStyle;
            preferences.Theme = originalTheme;
            ApplyTheme();
            StyleCaption();
            Width = originalWidth;
            Height = originalHeight;
            UpdateLayout();
        }
        Console.WriteLine("PASS five full Styles rows and all actions at minimum window size in three themes, with scrolling for additional styles.");
    }

    private static async Task WaitForMenu(ContextMenu menu)
    {
        // Sample the final painted colour, including on slower display refresh rates.
        await Task.Delay(90);
        for (int i = 0; i < 20 && menu.Opacity < 1; i++) await Task.Delay(16);
        if (menu.Opacity < 1) throw new InvalidOperationException("The menu did not finish fading in.");
    }

    private static void CheckMenuIcons(ContextMenu menu)
    {
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            if (item.Icon is not EditorIcon { Width: 16, Height: 16 })
                throw new InvalidOperationException($"Menu command {item.Header} has no 16px icon.");
        }
    }

    private static void CheckCenteredButtons(Control surface)
    {
        foreach (var button in surface.GetVisualDescendants().OfType<Button>().Where(button => button.GetType() == typeof(Button) && button.IsEffectivelyVisible))
        {
            var presenter = button.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault(part =>
                part.Name == "PART_ContentPresenter" && part.TemplatedParent == button);
            if (presenter?.Child is not Control content || content.Bounds.Width <= 0 || content.Bounds.Height <= 0) continue;
            Point center = new(content.Bounds.Width / 2, content.Bounds.Height / 2);
            double textOffset = content is TextBlock ? EditorStyles.ButtonTextOffset : 0;
            if (presenter.HorizontalContentAlignment != HorizontalAlignment.Center || presenter.VerticalContentAlignment != VerticalAlignment.Center ||
                content.TranslatePoint(center, button) is not Point actual || Math.Abs(actual.X - button.Bounds.Width / 2) > 1 ||
                Math.Abs(actual.Y - textOffset - button.Bounds.Height / 2) > 1 ||
                content.GetSelfAndVisualDescendants().OfType<TextBlock>().Any(label =>
                    label.RenderTransform is not TranslateTransform { Y: EditorStyles.ButtonTextOffset }))
                throw new InvalidOperationException($"Button {button.Content} is not centred within its visible bounds.");
        }
    }

    private static void CaptureUi(Control control, string path)
    {
        var size = new PixelSize((int)Math.Ceiling(control.Bounds.Width), (int)Math.Ceiling(control.Bounds.Height));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(control);
        bitmap.Save(path);
    }

}
