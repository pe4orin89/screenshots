using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Document? textReplacementDocument;
    private bool clearSelectedBackground;

    private void BeginCanvasResize() => BeginResize(false);
    private void BeginScreenshotTransform() => BeginResize(true);

    private void BeginResize(bool screenshot)
    {
        if (documents.Count == 0 || screenshot && !scene.HasScreenshot) return;
        textReplacementDocument = null;
        scene.FinishText(true);
        Active.SelectedId = null;
        scene.EnterResizeMode(screenshot);
        scene.ClearRegion();
        scene.Focus();
        RefreshControls();
        SetStatus(Words.T(screenshot ? "Drag the screenshot handles. Shift keeps proportions." : "Drag the canvas edges to resize."));
    }

    private void BeginTextReplacement() => BeginTextOperation(false);
    private void BeginClearToBackground() => BeginTextOperation(true);

    private void BeginTextOperation(bool clear)
    {
        if (documents.Count == 0 || busy) return;
        scene.FinishText(true);
        var document = Active;
        if (document.Selected is { Tool: Tool.Text or Tool.ProcessBlock } mark)
        {
            if (!clear) Run(() => EditReplacement(document, mark.Clone(), original: mark));
            else
            {
                if (mark.Tool == Tool.Text) document.Delete();
                else { document.Remember(); mark.Text = ""; }
                Rebuild();
            }
            return;
        }
        if (scene.Region is { Width: >= 2, Height: >= 2 } area)
        {
            Run(() => EditTextArea(document, area, clear));
            return;
        }
        textReplacementDocument = document;
        clearSelectedBackground = clear;
        document.SelectedId = null;
        scene.Tool = Tool.RegionSelect;
        scene.ClearRegion();
        RefreshControls();
        scene.Focus();
        SetStatus(Words.T(clear ? "Select the area to clear." : "Select the text to replace."));
    }

    private Task EditTextArea(Document document, Box area, bool clear) =>
        clear ? ClearArea(document, area) : ReplaceSelectedText(document, area);

    private async Task ClearArea(Document document, Box area)
    {
        if (busy || Active != document) return;
        var sample = RenderEngine.SampleText(document, area);
        var draft = new Mark { Tool = Tool.Text, Text = "" };
        var patch = RenderEngine.ReplacementPatch(sample.Area, sample.Background);
        string background = sample.Background;
        var window = Dialogs.Window(this, "Clear to background", 450, 240);
        var swatch = new Border { Height = 38, CornerRadius = new CornerRadius(6) };

        void PreviewBackground(string value)
        {
            background = value;
            patch = RenderEngine.ReplacementPatch(sample.Area, value);
            swatch.Background = new SolidColorBrush(Color.Parse(value));
            scene.PreviewMark(document, draft, null, patch);
        }

        var colour = Button("Background colour", () => Run(async () =>
        {
            string initial = background;
            var value = await Colour(window, initial, PreviewBackground);
            PreviewBackground(value ?? initial);
        }));
        var panel = new StackPanel
        {
            Spacing = 10,
            Children = { Preview(swatch), Row(colour,
                Button("Transparent", () => PreviewBackground("#00000000"))) }
        };
        var apply = Button("Apply", () =>
        {
            if (Active == document)
            {
                document.Remember();
                document.Objects.Add(patch);
                document.SelectedId = patch.Id;
                scene.ClearMarkPreview(draft);
                scene.ClearRegion();
                scene.Tool = Tool.Select;
                Rebuild();
            }
            window.Close();
        });
        SetContent(window, panel, Row(Button("Cancel", () => window.Close()), apply));
        PreviewBackground(background);
        try { await window.ShowDialog(this); }
        finally { scene.ClearMarkPreview(draft); }
    }

    private async Task ReplaceSelectedText(Document document, Box area)
    {
        if (busy) return;
        busy = true;
        SetStatus(Words.T("Recognising…"));
        try
        {
            var sample = RenderEngine.SampleText(document, area);
            var recognized = await PlatformServices.OcrSelection(sample.Png, preferences.OcrLanguage);
            if (document != Active) return;
            var mark = preferences.For(Tool.Text);
            mark.Text = recognized.Text;
            mark.Fill = "#00000000";
            mark.Color = sample.Ink;
            mark.FontSize = Math.Clamp(sample.InkHeight / mark.Text.Split('\n').Length * 1.35, 6, 600);
            mark.X = sample.InkOrigin.X;
            mark.Y = Math.Max(sample.Area.Y, sample.InkOrigin.Y - mark.FontSize * .17);
            mark.TextBlurRadius = .4;
            RenderEngine.FontSuggestion[] matches = [];
            if (recognized.Bounds != null)
            {
                SetStatus(Words.T("Matching fonts…"));
                var installed = FontManager.Current.SystemFonts.Select(font => font.Name).ToArray();
                matches = await Task.Run(() => RenderEngine.MatchFonts(sample, recognized, installed));
                if (document != Active) return;
                if (matches.Length > 0) ApplyFontSuggestion(mark, matches[0]);
            }
            await EditReplacement(document, mark, sample, matches: matches);
        }
        finally
        {
            busy = false;
            Changed();
        }
    }

    private static void ApplyFontSuggestion(Mark draft, RenderEngine.FontSuggestion suggestion)
    {
        draft.FontFamily = suggestion.Family;
        draft.FontSize = suggestion.Size;
        draft.Bold = suggestion.Bold;
        draft.Italic = suggestion.Italic;
        draft.X = suggestion.Origin.X;
        draft.Y = suggestion.Origin.Y;
    }

    private async Task EditReplacement(Document document, Mark draft, RenderEngine.TextSample? sample = null, Mark? original = null,
        IReadOnlyList<RenderEngine.FontSuggestion>? matches = null)
    {
        var window = Dialogs.Window(this, "Replace text", 560, 530);
        var panel = new StackPanel { Spacing = 10 };
        var input = new TextBox { Text = draft.Text, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 76, MaxHeight = 150 };
        var family = new ComboBox
        {
            ItemsSource = FontManager.Current.SystemFonts.Select(font => font.Name).Append(draft.FontFamily).Distinct().Order().ToArray(),
            SelectedItem = draft.FontFamily, HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var (sizeControl, size) = NumberSlider("Font size", draft.FontSize, 6, 600, usualMaximum: 120);
        var (softnessControl, softness) = NumberSlider("Text softness", draft.TextBlurRadius, 0, 4, .1);
        var bold = new CheckBox { Content = Words.T("Bold"), IsChecked = draft.Bold };
        var italic = new CheckBox { Content = Words.T("Italic"), IsChecked = draft.Italic };
        var outline = new CheckBox { Content = Words.T("Outline"), IsChecked = draft.TextOutline };
        var (outlineWidthControl, outlineWidth) = NumberSlider("Outline width", draft.TextOutlineWidth, .25, 12, .25);
        var outlinePanel = new StackPanel { Spacing = 6, IsVisible = draft.TextOutline };
        bool applyingSuggestion = false;
        string background = sample?.Background ?? "#00000000";
        var preview = new Image { MaxHeight = 148, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
        Bitmap? bitmap = null;
        Mark? patch = sample == null ? null : RenderEngine.ReplacementPatch(sample.Area, background);
        string patchColour = background;

        void ReadDraft()
        {
            draft.Text = input.Text ?? "";
            draft.FontFamily = (string?)family.SelectedItem ?? draft.FontFamily;
            draft.FontSize = Read(size, 6, 600);
            draft.TextBlurRadius = Read(softness, 0, 4);
            draft.Bold = bold.IsChecked == true;
            draft.Italic = italic.IsChecked == true;
            draft.TextOutline = outline.IsChecked == true;
            if (draft.TextOutline) draft.TextOutlineWidth = Read(outlineWidth, .25, 12);
        }

        void RefreshPreview()
        {
            if (applyingSuggestion) return;
            try { ReadDraft(); }
            catch (ArgumentException) { return; }
            if (sample != null && patchColour != background)
            {
                patch = RenderEngine.ReplacementPatch(sample.Area, background);
                patchColour = background;
            }
            scene.PreviewMark(document, draft, original, patch);
            var mark = draft.Clone();
            mark.X = 6; mark.Y = 4;
            mark.EndX = 485; mark.EndY = 140;
            mark.Transform = null; mark.Angle = 0;
            var image = new Document { Width = 492, Height = 148, CanvasColor = sample != null ? background : document.CanvasColor };
            image.Objects.Add(mark);
            using var stream = new MemoryStream(RenderEngine.Png(image));
            var next = new Bitmap(stream);
            preview.Source = next;
            bitmap?.Dispose();
            bitmap = next;
        }

        input.TextChanged += (_, _) => RefreshPreview();
        size.TextChanged += (_, _) => RefreshPreview();
        family.SelectionChanged += (_, _) => RefreshPreview();
        softness.TextChanged += (_, _) => RefreshPreview();
        bold.IsCheckedChanged += (_, _) => RefreshPreview();
        italic.IsCheckedChanged += (_, _) => RefreshPreview();
        outlineWidth.TextChanged += (_, _) => RefreshPreview();
        outline.IsCheckedChanged += (_, _) =>
        {
            outlinePanel.IsVisible = outline.IsChecked == true;
            RefreshPreview();
        };
        panel.Children.Add(input);
        if (matches is { Count: > 0 })
        {
            var suggestions = new ComboBox { ItemsSource = matches, SelectedIndex = 0 };
            suggestions.SelectionChanged += (_, _) =>
            {
                if (suggestions.SelectedItem is not RenderEngine.FontSuggestion suggestion) return;
                applyingSuggestion = true;
                ApplyFontSuggestion(draft, suggestion);
                family.SelectedItem = draft.FontFamily;
                size.Text = draft.FontSize.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
                bold.IsChecked = draft.Bold;
                italic.IsChecked = draft.Italic;
                applyingSuggestion = false;
                RefreshPreview();
            };
            panel.Children.Add(FormField("Similar fonts", suggestions));
        }
        panel.Children.Add(FormField("Font", family));
        panel.Children.Add(sizeControl);
        panel.Children.Add(Row(bold, italic, outline));
        outlinePanel.Children.Add(outlineWidthControl);
        outlinePanel.Children.Add(Button("Outline colour", () => Run(async () =>
        {
            string initial = draft.TextOutlineColor;
            var colour = await Colour(window, initial, next => { draft.TextOutlineColor = next; RefreshPreview(); });
            draft.TextOutlineColor = colour ?? initial;
            RefreshPreview();
        })));
        panel.Children.Add(outlinePanel);
        panel.Children.Add(softnessControl);
        var ink = Button("Text colour", () => Run(async () =>
        {
            string initial = draft.Color;
            string? value = await Colour(window, initial, next => { draft.Color = next; RefreshPreview(); });
            draft.Color = value ?? initial;
            RefreshPreview();
        }));
        var colours = Row(ink);
        if (sample != null)
            colours.Children.Add(Button("Background colour", () => Run(async () =>
            {
                string initial = background;
                string? value = await Colour(window, initial, next => { background = next; RefreshPreview(); });
                background = value ?? initial;
                RefreshPreview();
            })));
        panel.Children.Add(colours);
        panel.Children.Add(Label("Preview"));
        panel.Children.Add(Preview(preview));
        var error = InlineError();
        panel.Children.Add(error);
        size.TextChanged += (_, _) => error.IsVisible = false;
        softness.TextChanged += (_, _) => error.IsVisible = false;
        outlineWidth.TextChanged += (_, _) => error.IsVisible = false;
        var actions = Row(Button("Cancel", () => window.Close()), Button("Apply", () =>
        {
            try { ReadDraft(); }
            catch (ArgumentException e) { ShowError(error, e.Message); return; }
            int originalIndex = original == null ? -1 : document.Objects.IndexOf(original);
            if (Active != document || original != null && originalIndex < 0) { window.Close(); return; }
            scene.ClearMarkPreview(draft);
            document.Remember();
            if (patch != null) document.Objects.Add(patch);
            if (originalIndex >= 0) document.Objects[originalIndex] = draft;
            else if (!string.IsNullOrEmpty(draft.Text)) document.Objects.Add(draft);
            document.SelectedId = string.IsNullOrEmpty(draft.Text) && patch != null ? patch.Id : draft.Id;
            scene.Tool = Tool.Select;
            scene.ClearRegion();
            Rebuild();
            window.Close();
        }));
        SetContent(window, panel, actions);
        window.Opened += (_, _) => input.Focus();
        RefreshPreview();
        try { await window.ShowDialog(this); }
        finally
        {
            scene.ClearMarkPreview(draft);
            bitmap?.Dispose();
        }
    }
}
