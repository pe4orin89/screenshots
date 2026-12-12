using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Flyout Options(Button anchor, string title, Control body, Control? footer = null)
    {
        bool belowIsland = anchor != layersAction && anchor != stylesAction;
        var flyout = new Flyout
        {
            Placement = belowIsland ? PlacementMode.BottomEdgeAlignedRight : PlacementMode.TopEdgeAlignedRight,
            VerticalOffset = belowIsland ? 6 : -6
        };
        var header = new DockPanel { LastChildFill = true };
        var close = IconButton("close", "Close", () => flyout.Hide(), height: 24); close.Classes.Add("close");
        DockPanel.SetDock(close, Dock.Right); header.Children.Add(close);
        header.Children.Add(new TextBlock { Text = Words.T(title), FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        var panel = new StackPanel { Spacing = 10 }; panel.Children.Add(header);
        panel.Children.Add(new ScrollViewer
        {
            Content = body, MaxHeight = footer == null ? Math.Max(180, ClientSize.Height - 200) : Math.Max(330, ClientSize.Height - 240),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        });
        if (footer != null) panel.Children.Add(footer);
        flyout.Content = panel;
        FlyoutBase.GetAttachedFlyout(anchor)?.Hide();
        FlyoutBase.SetAttachedFlyout(anchor, flyout);
        flyout.Closed += (_, _) =>
        {
            if (FlyoutBase.GetAttachedFlyout(anchor) == flyout) FlyoutBase.SetAttachedFlyout(anchor, null);
        };
        flyout.ShowAt(anchor);
        return flyout;
    }

    private async Task<string?> PickOptionColour(Button anchor, string initial, Action<string> preview, bool allowOpacity)
    {
        // A native modal window dismisses the active popup. Restore its draft when the picker returns.
        var flyout = FlyoutBase.GetAttachedFlyout(anchor);
        var document = Active;
        var selected = document.Selected;
        var tool = scene.Tool;
        flyout?.Hide();
        var result = await Dialogs.Colour(this, initial, preview, preferences, allowOpacity);
        if (flyout != null && IsVisible && anchor.IsEffectivelyVisible && Active == document &&
            document.Selected == selected && scene.Tool == tool && FlyoutBase.GetAttachedFlyout(anchor) == null)
        {
            FlyoutBase.SetAttachedFlyout(anchor, flyout);
            flyout.ShowAt(anchor);
        }
        return result;
    }
    private Flyout ShowColours(Button anchor)
    {
        var mark = Active.Selected ?? preferences.For(scene.Tool);
        var panel = new StackPanel { Width = 270, Spacing = 14 };
        Flyout flyout = null!;
        var values = Enumerable.Range(0, SavedPalette.Colours.Length).Select(index => SavedPalette.At(preferences, index)).ToArray();
        void Add(string title, string initial, Action<Mark, string> change, bool allowNoBackground = false)
        {
            string selected = initial;
            var group = new StackPanel { Spacing = 7 };
            var caption = new DockPanel(); var sample = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Color.Parse(initial)), BorderBrush = Palette["Border"], BorderThickness = new Thickness(1), HorizontalAlignment = HorizontalAlignment.Right };
            DockPanel.SetDock(sample, Dock.Right); caption.Children.Add(sample);
            caption.Children.Add(new TextBlock { Text = Words.T(title), FontSize = 12, FontWeight = FontWeight.Medium, VerticalAlignment = VerticalAlignment.Center }); group.Children.Add(caption);
            var swatches = new WrapPanel { Orientation = Orientation.Horizontal };
            Button? noBackground = null;
            void Pick(string next)
            {
                if (selected == next) return;
                Change(m => change(m, next));
                selected = next;
                sample.Background = new SolidColorBrush(Color.Parse(next));
                foreach (var swatch in swatches.Children.OfType<Button>())
                {
                    bool active = Equals(swatch.Tag, next);
                    swatch.BorderBrush = active ? Palette["Accent"] : Palette["Border"];
                    swatch.BorderThickness = new Thickness(active ? 2 : 1);
                }
                noBackground?.Classes.Set("selected", RenderEngine.Color(next).Alpha == 0);
            }
            foreach (string value in values)
            {
                var button = new Button { Tag = value, Width = 24, Height = 24, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(0, 0, 7, 7), CornerRadius = new CornerRadius(12), Background = new SolidColorBrush(Color.Parse(value)), BorderBrush = initial == value ? Palette["Accent"] : Palette["Border"], BorderThickness = new Thickness(initial == value ? 2 : 1) };
                ToolTip.SetTip(button, value);
                button.Click += (_, _) => Pick(value);
                swatches.Children.Add(button);
            }
            group.Children.Add(swatches);
            var palette = Command("Palette…", "Colour", () => Run(async () =>
            {
                flyout.Hide();
                var document = Active;
                var original = document.Selected;
                var draft = original?.Clone();
                string? value;
                try
                {
                    value = await Colour(this, selected, draft == null ? null : next =>
                    {
                        change(draft, next);
                        scene.PreviewMark(document, draft, original);
                    });
                }
                finally { if (draft != null) scene.ClearMarkPreview(draft); }
                if (value != null && Active == document && document.Selected == original)
                    Change(m => change(m, value));
            }));
            palette.HorizontalAlignment = HorizontalAlignment.Stretch;
            if (allowNoBackground)
            {
                noBackground = Command("No background", "No background", () =>
                {
                    if (RenderEngine.Color(selected).Alpha > 0) Pick("#00000000");
                });
                noBackground.Classes.Set("selected", RenderEngine.Color(initial).Alpha == 0);
                var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 6 };
                Grid.SetColumn(palette, 1);
                actions.Children.Add(noBackground);
                actions.Children.Add(palette);
                group.Children.Add(actions);
            }
            else group.Children.Add(palette);
            panel.Children.Add(group);
        }
        string inkLabel = mark.Tool switch { Tool.Text => "Text colour", Tool.Step => "Number colour", Tool.ProcessConnector => "Arrow colour", _ => "Colour" };
        Add(inkLabel, mark.Color, (m, c) => { m.Color = c; if (m.Tool == Tool.Step) m.StepColorsSeparated = true; });
        if (mark.Tool is Tool.Rectangle or Tool.Ellipse or Tool.Text or Tool.ProcessBlock or Tool.Step)
        {
            string fillLabel = mark.Tool switch { Tool.Text => "Background colour", Tool.Step => "Circle colour", _ => "Fill" };
            Add(fillLabel, mark.Fill, (m, c) => { m.Fill = c; if (m.Tool == Tool.Step) m.StepColorsSeparated = true; }, mark.Tool == Tool.Text);
        }
        if (mark.Tool == Tool.ProcessBlock) Add("Arrow colour", mark.ConnectorColor ?? mark.Color, (m, c) => m.ConnectorColor = c);
        if (mark.Tool == Tool.Highlight)
            panel.Children.Add(Command("Outline and shadow", "Outline and shadow", () =>
            {
                flyout.Hide();
                ShowMarkerOutline(anchor);
            }));
        return flyout = Options(anchor, "Colour", panel);
    }
    private void ShowMarkerOutline(Button anchor)
    {
        var document = Active;
        var original = document.Selected;
        var draft = (original ?? preferences.For(Tool.Highlight)).Clone();
        var toggle = new CheckBox { Content = Words.T("Outline"), IsChecked = draft.HighlightOutline };
        var (control, width) = NumberSlider("Outline width", draft.TextOutlineWidth, .25, 12, .25);
        var colourButton = Command("Outline colour", "Outline colour", () => Run(async () =>
        {
            string initial = draft.TextOutlineColor;
            string? result = await PickOptionColour(anchor, initial, value =>
            {
                draft.TextOutlineColor = value;
                if (original != null) scene.PreviewMark(document, draft, original);
            }, allowOpacity: true);
            draft.TextOutlineColor = result ?? initial;
            if (original != null) scene.PreviewMark(document, draft, original);
        }));
        var error = InlineError();
        var panel = new StackPanel { Width = 304, Spacing = 8, Children = { toggle, control, colourButton, error } };
        void Update()
        {
            draft.HighlightOutline = toggle.IsChecked == true;
            control.IsVisible = colourButton.IsVisible = draft.HighlightOutline;
            if (draft.HighlightOutline && TryRead(width, .25, 12, out var value)) draft.TextOutlineWidth = value;
            if (original != null) scene.PreviewMark(document, draft, original);
        }
        toggle.IsCheckedChanged += (_, _) => Update();
        width.TextChanged += (_, _) => Update();
        Update();
        AppearanceOptions(anchor, "Outline and shadow", panel, document, original, draft, error,
            () =>
            {
                draft.HighlightOutline = toggle.IsChecked == true;
                if (draft.HighlightOutline) draft.TextOutlineWidth = Read(width, .25, 12);
            },
            target => Appearance.Apply(draft, target));
    }

    private Flyout ShapeOptions(Button anchor)
    {
        scene.FinishText(true);
        var document = Active;
        var original = document.Selected;
        var draft = (original ?? preferences.For(scene.Tool)).Clone();
        var panel = new StackPanel { Width = ShadowSettings.Supports(draft.Tool) ? 304 : 260, Spacing = 8 };
        var error = InlineError();
        var fields = new List<Action>();

        void Preview()
        {
            if (original != null) scene.PreviewMark(document, draft, original);
        }

        TextBox Add(string caption, double initial, double min, double max, Action<Mark, double> apply, double step = 1)
        {
            var (control, input) = NumberSlider(caption, initial, min, max, step,
                labelWidth: ShadowSettings.Supports(draft.Tool) ? 106 : null);
            double lastValue = initial;
            void Update(double value)
            {
                if (value == lastValue) return;
                lastValue = value;
                apply(draft, value);
            }
            fields.Add(() => Update(Read(input, min, max)));
            panel.Children.Add(control);
            input.TextChanged += (_, _) =>
            {
                if (!TryRead(input, min, max, out double value)) return;
                error.IsVisible = false;
                Update(value);
                Preview();
            };
            return input;
        }

        bool effect = draft.Tool is Tool.Pixelate or Tool.Blur or Tool.Magnify;
        if (effect)
        {
            switch (draft.Tool)
            {
                case Tool.Pixelate: Add("Strength", draft.PixelSize, 2, 200, (m, value) => m.PixelSize = value); break;
                case Tool.Blur: Add("Strength", draft.BlurRadius, 1, 100, (m, value) => m.BlurRadius = value); break;
                case Tool.Magnify: Add("Magnification", draft.Magnification, 1, 8, (m, value) => m.Magnification = value, .1); break;
            }
        }
        else
        {
            Add("Thickness", draft.Thickness, 1, 80, (m, value) => m.Thickness = value);
            if (draft is { Tool: Tool.Arrow, SourceBlockId: null })
            {
                var bend = Add("Bend", draft.ArrowCurve, -1, 1, (m, value) =>
                {
                    m.ArrowCurve = value; m.ArrowControl1 = m.ArrowControl2 = null;
                }, .01);
                Add("Roundness", draft.ArrowRoundness, 0, 1, (m, value) => m.ArrowRoundness = value, .01);
                panel.Children.Add(Command("Straighten", "Straighten", () =>
                {
                    bend.Text = "0";
                    draft.ArrowCurve = 0;
                    draft.ArrowControl1 = draft.ArrowControl2 = null;
                    Preview();
                }));
            }
        }
        panel.Children.Add(error);
        return AppearanceOptions(anchor, effect ? "Strength" : "Shape", panel, document, original, draft, error, () =>
        {
            foreach (var commit in fields) commit();
        }, next =>
        {
            Appearance.Apply(draft, next);
            next.ArrowCurve = draft.ArrowCurve;
            next.ArrowControl1 = draft.ArrowControl1;
            next.ArrowControl2 = draft.ArrowControl2;
        });
    }

    private Flyout ShowTextOptions(Button anchor)
    {
        scene.FinishText(true);
        var document = Active;
        var original = document.Selected;
        var draft = (original ?? preferences.For(scene.Tool)).Clone();
        var panel = new StackPanel { Width = 318, Spacing = 8 };
        var family = new AutoCompleteBox
        {
            Text = draft.FontFamily,
            ItemsSource = FontManager.Current.SystemFonts.Select(f => f.Name).Distinct().Order().ToArray(),
            FilterMode = AutoCompleteFilterMode.Contains,
            MinimumPrefixLength = 1
        };
        var (sizeControl, size) = NumberSlider("Font size", draft.FontSize, 6, 600, usualMaximum: 120, labelWidth: 124);
        var (softnessControl, softness) = NumberSlider("Text softness", draft.TextBlurRadius, 0, 4, .1, labelWidth: 124);
        var autoFit = new CheckBox { Content = Words.T("Auto-fit text"), IsChecked = draft.AutoFitText };
        var bold = new CheckBox { Content = Words.T("Bold"), IsChecked = draft.Bold, Margin = new Thickness(0, 0, 8, 0) };
        var italic = new CheckBox { Content = Words.T("Italic"), IsChecked = draft.Italic, Margin = new Thickness(0, 0, 8, 0) };
        var outline = new CheckBox { Content = Words.T("Outline"), IsChecked = draft.TextOutline };
        panel.Children.Add(FormField("Font", family));
        if (draft.Tool == Tool.ProcessBlock) panel.Children.Add(autoFit);
        sizeControl.IsVisible = !draft.AutoFitText;
        panel.Children.Add(sizeControl);
        if (draft.Tool != Tool.Step) panel.Children.Add(softnessControl);
        panel.Children.Add(new WrapPanel { Children = { bold, italic, outline } });
        var error = InlineError();
        panel.Children.Add(error);

        void UpdateDraft()
        {
            if (!string.IsNullOrWhiteSpace(family.Text)) draft.FontFamily = family.Text.Trim();
            if (TryRead(size, 6, 600, out double fontSize)) draft.FontSize = fontSize;
            if (TryRead(softness, 0, 4, out double radius)) draft.TextBlurRadius = radius;
            draft.AutoFitText = draft.Tool == Tool.ProcessBlock && autoFit.IsChecked == true;
            sizeControl.IsVisible = !draft.AutoFitText;
            draft.Bold = bold.IsChecked == true;
            draft.Italic = italic.IsChecked == true;
            draft.TextOutline = outline.IsChecked == true;
            if (original != null) scene.PreviewMark(document, draft, original);
        }

        family.TextChanged += (_, _) => UpdateDraft();
        size.TextChanged += (_, _) => { error.IsVisible = false; UpdateDraft(); };
        softness.TextChanged += (_, _) => { error.IsVisible = false; UpdateDraft(); };
        foreach (var toggle in new[] { autoFit, bold, italic }) toggle.IsCheckedChanged += (_, _) => UpdateDraft();
        outline.IsCheckedChanged += (_, _) =>
        {
            if (draft.Tool == Tool.Step) draft.StepOutlineEnabled = outline.IsChecked == true;
            UpdateDraft();
        };
        return AppearanceOptions(anchor, "Text options", panel, document, original, draft, error, () =>
        {
            if (!draft.AutoFitText) Read(size, 6, 600);
            if (draft.Tool != Tool.Step) Read(softness, 0, 4);
            UpdateDraft();
        }, next => Appearance.Apply(draft, next));
    }

    private Flyout AppearanceOptions(Button anchor, string title, StackPanel panel, Document document, Mark? original, Mark draft,
        TextBlock error, Action validate, Action<Mark> changes)
    {
        if (ShadowSettings.Supports(draft.Tool))
        {
            double scale = ShadowSettings.DisplayScale(draft);
            var shadow = new ShadowEditor((initial, preview) => PickOptionColour(anchor, initial, preview, allowOpacity: false))
                { Settings = draft.Shadow?.Scale(scale) };
            shadow.Changed += () =>
            {
                draft.Shadow = shadow.Settings?.Scale(1 / scale);
                if (original != null) scene.PreviewMark(document, draft, original);
            };
            panel.Children.Add(shadow);
        }
        Flyout? flyout = null;
        var apply = Button("Apply", () =>
        {
            if (Active != document || document.Selected != original || original == null && scene.Tool != draft.Tool)
            {
                flyout?.Hide();
                return;
            }
            try { validate(); }
            catch (ArgumentException e) { ShowError(error, e.Message); return; }
            scene.ClearMarkPreview(draft);
            Change(changes);
            flyout?.Hide();
        });
        var actions = Row(Button("Cancel", () => flyout?.Hide()), apply);
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        flyout = Options(anchor, title, panel, actions);
        // Returning from the colour dialog also restores the preview if its colour stayed the same.
        flyout.Opened += (_, _) =>
        {
            if (original != null) scene.PreviewMark(document, draft, original);
        };
        flyout.Closed += (_, _) => scene.ClearMarkPreview(draft);
        return flyout;
    }
}
