using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Button stylesAction = null!;
    private void StyleCaption()
    {
        if (stylesAction == null) return;
        var current = preferences.Styles.FirstOrDefault(s => s.Id == preferences.SelectedStyleId);
        string label = current == null ? Words.T("Styles") : $"{Words.T("Styles")} · {current.Name}";
        ToolTip.SetTip(stylesAction, label);
        Avalonia.Automation.AutomationProperties.SetName(stylesAction, label);
    }
    private void ApplyStyle(DrawingStyle style, bool selection)
    {
        scene.FinishText(true);
        var targets = selection ? Active.SelectedObjects.Where(mark => style.Tools.ContainsKey(mark.Tool)).ToArray() : [];
        if (selection && Active.SelectedIds.Count != 0)
        {
            if (targets.Length == 0) return;
            Active.Remember();
            foreach (var mark in targets.OrderBy(mark => mark.Tool == Tool.ProcessConnector))
            {
                var before = mark.Clone();
                Appearance.Apply(style.Tools[mark.Tool], mark, applyArrowBend: true);
                ApplyConnectorColour(before, mark);
            }
        }
        else
        {
            preferences.UseStyle(style);
            preferences.Save(PlatformServices.SettingsPath);
        }
        Rebuild();
        StyleCaption();
    }

    private void ShowStyles(Button anchor)
    {
        scene.FinishText(true);
        const int visibleStyles = 5;
        const double rowHeight = 26;
        var styles = preferences.Styles.ToArray();
        var border = new Thickness(1);
        var panel = new StackPanel { Width = 350, Spacing = 6 };
        var list = new ListBox
        {
            ItemsSource = styles,
            SelectedItem = styles.FirstOrDefault(style => style.Id == preferences.SelectedStyleId),
            IsVisible = styles.Length != 0,
            Height = Math.Min(styles.Length, visibleStyles) * rowHeight + border.Top + border.Bottom,
            Padding = new Thickness(0),
            Background = Palette["Input"],
            BorderBrush = Palette["Border"],
            BorderThickness = border,
            CornerRadius = new CornerRadius(10),
            ItemTemplate = new FuncDataTemplate<DrawingStyle>((style, _) =>
            {
                var row = new DockPanel();
                var samples = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
                foreach (var tool in new[] { Tool.Arrow, Tool.Text, Tool.ProcessBlock })
                {
                    if (style == null || !style.Tools.TryGetValue(tool, out var mark) || !ValidColour(mark.Color)) continue;
                    var dot = new Border
                    {
                        Width = 11, Height = 11, CornerRadius = new CornerRadius(6),
                        Background = new SolidColorBrush(Color.Parse(mark.Color)), BorderBrush = Palette["Thumb"],
                        BorderThickness = new Thickness(1)
                    };
                    ToolTip.SetTip(dot, Words.T(ToolName(tool)));
                    samples.Children.Add(dot);
                }
                DockPanel.SetDock(samples, Dock.Right);
                row.Children.Add(samples);
                row.Children.Add(new TextBlock
                {
                    Text = style?.Name ?? "", Margin = new Thickness(0, 0, 8, 0),
                    VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis
                });
                return row;
            })
        };
        list.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(ListBoxItem.HeightProperty, rowHeight),
                new Setter(ListBoxItem.MinHeightProperty, rowHeight),
                new Setter(ListBoxItem.MarginProperty, new Thickness(0)),
                new Setter(ListBoxItem.PaddingProperty, new Thickness(8, 0)),
                new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch),
                new Setter(ListBoxItem.VerticalContentAlignmentProperty, VerticalAlignment.Center)
            }
        });
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Disabled);
        ScrollViewer.SetVerticalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        var hint = new TextBlock
        {
            Text = Words.T(styles.Length == 0 ? "No saved styles yet." : "Each style stores separate settings for every tool."),
            FontSize = 11, Foreground = Palette["Muted"], TextWrapping = TextWrapping.Wrap
        };
        Avalonia.Controls.Flyout flyout = null!;
        var apply = Command("Apply", "Apply", () => { if (list.SelectedItem is DrawingStyle style) { ApplyStyle(style, true); flyout.Hide(); } }, "capture");
        var edit = Command("Edit", "Edit", () => { if (list.SelectedItem is DrawingStyle style) { flyout.Hide(); Run(() => EditStyle(style, false)); } });
        var update = Command("Update from tools", "Update from tools", () => { if (list.SelectedItem is DrawingStyle style) { var draft = preferences.CaptureStyle(style.Name, Active.Selected); ApplyStyle(preferences.SaveStyle(style.Id, draft), false); flyout.Hide(); } });
        void Enable() { apply.IsEnabled = edit.IsEnabled = update.IsEnabled = list.SelectedItem is DrawingStyle; }
        list.SelectionChanged += (_, _) => Enable(); Enable();
        panel.Children.Add(hint); panel.Children.Add(list); panel.Children.Add(CompactRow(apply, edit, update));
        panel.Children.Add(new Border { Height = 1, Background = Palette["Divider"] });
        panel.Children.Add(Command("Save new style", "Save new style", () => {
            flyout.Hide(); string basis = Words.T("My style"), name = basis; int suffix = 2;
            while (preferences.ValidateStyleName(name) != null) name = basis + " " + suffix++;
            Run(() => EditStyle(preferences.CaptureStyle(name, Active.Selected), true));
        }));
        flyout = Options(anchor, "Styles", panel);
    }
    private Task EditStyle(DrawingStyle style, bool create) => BuildStyleWindow(style, create).ShowDialog(this);
    private Window BuildStyleWindow(DrawingStyle style, bool create)
    {
        var draft = style.Clone();
        foreach (Tool tool in Appearance.Tools)
            if (!draft.Tools.ContainsKey(tool)) draft.Tools[tool] = Appearance.Copy(preferences.For(tool));

        const double labelWidth = 146;
        var window = Dialogs.Window(this, "Style card", 550, 650);
        var name = new TextBox
        {
            Text = draft.Name, MinHeight = 32, TextAlignment = TextAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };
        var tools = Appearance.Tools;
        Tool editingTool = Tool.Text;
        bool syncing = false;
        var toolPicker = new ComboBox
        {
            ItemsSource = tools.Select(t => Words.T(ToolName(t))).ToArray(),
            SelectedIndex = Array.IndexOf(tools, editingTool), MinHeight = 32,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var preview = new Image { Height = Math.Min(142, window.MaxHeight * .2), Stretch = Stretch.Uniform };
        var error = InlineError();

        var colour = Button("Colour", () => { });
        var fill = Button("Fill", () => { });
        var noBackground = Button("No background", () => { });
        var connector = Button("Arrow colour", () => { });
        var outlineColour = Button("Outline colour", () => { });
        var colours = new WrapPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, -6, -6),
            Children = { colour, fill, noBackground, connector, outlineColour }
        };
        foreach (var button in colours.Children) button.Margin = new Thickness(0, 0, 6, 6);
        var shadow = new ShadowEditor((initial, previewColour) =>
            Dialogs.Colour(window, initial, previewColour, preferences, allowOpacity: false));

        var (stroke, width) = NumberSlider("Thickness", 2, 1, 80, labelWidth: labelWidth);
        var (bendControl, bend) = NumberSlider("Bend", 0, -1, 1, .01, labelWidth: labelWidth);
        var (sizeControl, size) = NumberSlider("Font size", 28, 6, 600, usualMaximum: 120, labelWidth: labelWidth);
        var (outlineControl, outlineWidth) = NumberSlider("Outline width", 1, .25, 12, .25, labelWidth: labelWidth);
        var (softnessControl, softness) = NumberSlider("Text softness", 0, 0, 4, .1, labelWidth: labelWidth);
        var effects = new Dictionary<Tool, (Grid Row, TextBox Input)>
        {
            [Tool.Arrow] = NumberSlider("Roundness", 100, 0, 100, labelWidth: labelWidth),
            [Tool.Pixelate] = NumberSlider("Strength", 14, 2, 200, labelWidth: labelWidth),
            [Tool.Blur] = NumberSlider("Strength", 16, 1, 100, labelWidth: labelWidth),
            [Tool.Magnify] = NumberSlider("Magnification", 2, 1, 8, .1, labelWidth: labelWidth)
        };
        var family = new TextBox { MinHeight = 32 };
        var font = FormField("Font", family);
        font.ColumnDefinitions = new ColumnDefinitions("146,*");
        font.ColumnSpacing = 12;
        var autoFit = new CheckBox { Content = Words.T("Auto-fit text") };
        var bold = new CheckBox { Content = Words.T("Bold") };
        var italic = new CheckBox { Content = Words.T("Italic") };
        var outline = new CheckBox { Content = Words.T("Outline") };
        var flags = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var flag in new[] { bold, italic })
        {
            flag.Margin = new Thickness(0, 0, 12, 0);
            flags.Children.Add(flag);
        }
        var fontPanel = new StackPanel
        {
            Spacing = 6, Children = { font, autoFit, sizeControl, flags, softnessControl }
        };
        var outlinePanel = new StackPanel { Spacing = 4, Children = { outline, outlineControl } };
        Button save = null!;

        void SetError(string? message)
        {
            if (message == null) error.IsVisible = false;
            else ShowError(error, message);
            save.IsEnabled = message == null;
        }

        bool Capture(bool requireName = true)
        {
            if (syncing) return true;
            try
            {
                var mark = draft.Tools[editingTool];
                if (shadow.IsVisible) mark.Shadow = shadow.Settings;
                if (stroke.IsVisible) mark.Thickness = Read(width, 1, 80);
                if (bendControl.IsVisible) mark.ArrowCurve = Read(bend, -1, 1);
                if (fontPanel.IsVisible)
                {
                    mark.FontFamily = string.IsNullOrWhiteSpace(family.Text) ? "Helvetica" : family.Text.Trim();
                    mark.AutoFitText = editingTool == Tool.ProcessBlock && autoFit.IsChecked == true;
                    if (!mark.AutoFitText) mark.FontSize = Read(size, 6, 600);
                    mark.Bold = bold.IsChecked == true;
                    mark.Italic = italic.IsChecked == true;
                    mark.TextBlurRadius = Read(softness, 0, 4);
                }
                if (outlinePanel.IsVisible)
                {
                    bool enabled = outline.IsChecked == true;
                    if (editingTool == Tool.Highlight) mark.HighlightOutline = enabled;
                    else
                    {
                        mark.TextOutline = enabled;
                    }
                    if (enabled) mark.TextOutlineWidth = Read(outlineWidth, .25, 12);
                }
                if (effects.TryGetValue(editingTool, out var effect))
                {
                    switch (editingTool)
                    {
                        case Tool.Arrow: mark.ArrowRoundness = Read(effect.Input, 0, 100) / 100; break;
                        case Tool.Pixelate: mark.PixelSize = Read(effect.Input, 2, 200); break;
                        case Tool.Blur: mark.BlurRadius = Read(effect.Input, 1, 100); break;
                        case Tool.Magnify: mark.Magnification = Read(effect.Input, 1, 8); break;
                    }
                }
                draft.Name = name.Text ?? "";
                string? problem = preferences.ValidateStyleName(draft.Name, create ? null : draft.Id);
                SetError(problem);
                return !requireName || problem == null;
            }
            catch (ArgumentException e)
            {
                SetError(e.Message);
                return false;
            }
        }

        void PreviewStyle()
        {
            if (syncing || !Capture(false)) return;
            using var stream = new MemoryStream(RenderEngine.StyleSample(draft.Tools[editingTool], Words.T("Sample text")));
            var old = preview.Source as IDisposable;
            preview.Source = new Bitmap(stream);
            old?.Dispose();
        }

        void ColourButton(Button button, string caption, string value)
        {
            string label = Words.T(caption);
            Avalonia.Automation.AutomationProperties.SetName(button, label);
            button.Content = CompactRow(
                new Border
                {
                    Width = 15, Height = 15, CornerRadius = new CornerRadius(4),
                    Background = new SolidColorBrush(Color.Parse(value)), BorderBrush = Palette["Thumb"],
                    BorderThickness = new Thickness(1)
                },
                new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        }

        void Load()
        {
            syncing = true;
            var mark = draft.Tools[editingTool];
            shadow.IsVisible = ShadowSettings.Supports(editingTool);
            shadow.Settings = mark.Shadow;
            string Value(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
            width.Text = Value(mark.Thickness);
            bend.Text = Value(mark.ArrowCurve);
            family.Text = mark.FontFamily;
            size.Text = Value(mark.FontSize);
            autoFit.IsVisible = editingTool == Tool.ProcessBlock;
            autoFit.IsChecked = autoFit.IsVisible && mark.AutoFitText;
            sizeControl.IsVisible = autoFit.IsChecked != true;
            bold.IsChecked = mark.Bold;
            italic.IsChecked = mark.Italic;
            outline.IsChecked = editingTool == Tool.Highlight ? mark.HighlightOutline : mark.TextOutline;
            outlineControl.IsVisible = outline.IsChecked == true;
            outlineWidth.Text = Value(mark.TextOutlineWidth);
            softness.Text = Value(mark.TextBlurRadius);

            fontPanel.IsVisible = editingTool is Tool.Text or Tool.ProcessBlock or Tool.Step;
            stroke.IsVisible = editingTool is Tool.Arrow or Tool.Line or Tool.Rectangle or Tool.Ellipse or Tool.Pen or Tool.ProcessBlock or Tool.ProcessConnector;
            bendControl.IsVisible = editingTool == Tool.Arrow;
            fill.IsVisible = editingTool is Tool.Text or Tool.Rectangle or Tool.Ellipse or Tool.ProcessBlock or Tool.Step;
            noBackground.IsVisible = editingTool == Tool.Text;
            noBackground.Classes.Set("selected", RenderEngine.Color(mark.Fill).Alpha == 0);
            connector.IsVisible = editingTool == Tool.ProcessBlock;
            outlinePanel.IsVisible = fontPanel.IsVisible || editingTool == Tool.Highlight;
            outlineColour.IsVisible = outlinePanel.IsVisible && outline.IsChecked == true;
            ColourButton(colour, editingTool switch { Tool.Step => "Number colour", Tool.Text => "Text colour", _ => "Colour" }, mark.Color);
            ColourButton(fill, editingTool switch { Tool.Step => "Circle colour", Tool.Text => "Background colour", _ => "Fill" }, mark.Fill);
            ColourButton(connector, "Arrow colour", mark.ConnectorColor ?? mark.Color);
            ColourButton(outlineColour, "Outline colour", mark.TextOutlineColor);
            foreach (var (tool, effect) in effects)
                effect.Row.IsVisible = tool == editingTool;
            if (effects.TryGetValue(editingTool, out var currentEffect))
                currentEffect.Input.Text = Value(editingTool switch
                {
                    Tool.Arrow => mark.ArrowRoundness * 100,
                    Tool.Magnify => mark.Magnification,
                    Tool.Pixelate => mark.PixelSize,
                    _ => mark.BlurRadius
                });

            syncing = false;
            PreviewStyle();
        }

        void Picker(Button button, Func<Mark, string> get, Action<Mark, string> set)
        {
            button.Click += (_, _) => Run(async () =>
            {
                var mark = draft.Tools[editingTool];
                string? value = await Colour(window, get(mark));
                if (value == null) return;
                set(mark, value);
                Load();
            });
        }
        Picker(colour, m => m.Color, (m, v) => { m.Color = v; if (m.Tool == Tool.Step) m.StepColorsSeparated = true; });
        Picker(fill, m => m.Fill, (m, v) => { m.Fill = v; if (m.Tool == Tool.Step) m.StepColorsSeparated = true; });
        Picker(connector, m => m.ConnectorColor ?? m.Color, (m, v) => m.ConnectorColor = v);
        Picker(outlineColour, m => m.TextOutlineColor, (m, v) => m.TextOutlineColor = v);
        shadow.Changed += PreviewStyle;
        noBackground.Click += (_, _) =>
        {
            if (!Capture(false)) return;
            draft.Tools[Tool.Text].Fill = "#00000000";
            noBackground.Classes.Set("selected", true);
            var background = draft.Tools[Tool.Text].Fill;
            ColourButton(fill, "Background colour", background);
            PreviewStyle();
        };
        foreach (var input in new[] { name, width, bend, family, size, outlineWidth, softness }.Concat(effects.Values.Select(e => e.Input)))
            input.TextChanged += (_, _) => PreviewStyle();
        autoFit.IsCheckedChanged += (_, _) =>
        {
            sizeControl.IsVisible = autoFit.IsChecked != true;
            PreviewStyle();
        };
        foreach (var input in new[] { bold, italic }) input.IsCheckedChanged += (_, _) => PreviewStyle();
        outline.IsCheckedChanged += (_, _) =>
        {
            if (!syncing && editingTool == Tool.Step) draft.Tools[editingTool].StepOutlineEnabled = outline.IsChecked == true;
            outlineControl.IsVisible = outline.IsChecked == true;
            outlineColour.IsVisible = outlinePanel.IsVisible && outline.IsChecked == true;
            PreviewStyle();
        };
        toolPicker.SelectionChanged += (_, _) =>
        {
            if (syncing || toolPicker.SelectedIndex < 0) return;
            if (!Capture(false))
            {
                syncing = true;
                toolPicker.SelectedIndex = Array.IndexOf(tools, editingTool);
                syncing = false;
                return;
            }
            editingTool = tools[toolPicker.SelectedIndex];
            Load();
        };

        StackPanel NamedField(string caption, Control input)
        {
            Avalonia.Automation.AutomationProperties.SetName(input, Words.T(caption));
            var label = Label(caption);
            label.FontSize = 12;
            label.Foreground = Palette["Muted"];
            label.Margin = default;
            return new StackPanel { Spacing = 6, Children = { label, input } };
        }
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 12 };
        var toolField = NamedField("Tool", toolPicker);
        Grid.SetColumn(toolField, 1);
        header.Children.Add(NamedField("Style name", name));
        header.Children.Add(toolField);
        var settings = new StackPanel { Spacing = 8, Children = { colours, stroke, bendControl } };
        foreach (var effect in effects.Values) settings.Children.Add(effect.Row);
        settings.Children.Add(fontPanel);
        settings.Children.Add(outlinePanel);
        settings.Children.Add(shadow);
        var fixedHeader = new StackPanel { Spacing = 12, Children = { header, Dialogs.Preview(preview) } };

        save = Button("Save", () =>
        {
            if (!Capture()) return;
            var saved = preferences.SaveStyle(create ? null : draft.Id, draft);
            ApplyStyle(saved, false);
            window.Close();
        });
        var actions = new DockPanel { LastChildFill = false };
        var right = Row(Button("Cancel", () => window.Close()), save);
        DockPanel.SetDock(right, Dock.Right);
        actions.Children.Add(right);
        if (!create)
        {
            var remove = Button("Delete style", () =>
            {
                preferences.DeleteStyle(draft.Id);
                preferences.Save(PlatformServices.SettingsPath);
                StyleCaption();
                window.Close();
            });
            remove.Classes.Add("close");
            actions.Children.Add(remove);
        }
        var bottom = new StackPanel { Spacing = 6, Children = { error, actions } };
        SetContent(window, settings, bottom, fixedHeader);
        window.Closed += (_, _) => (preview.Source as IDisposable)?.Dispose();
        Load();
        return window;
    }
}
