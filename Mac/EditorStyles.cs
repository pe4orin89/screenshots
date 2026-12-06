using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Screenshots.Mac;

internal static class EditorStyles
{
    internal const double ButtonTextOffset = 1;
    private static Styles? installed;
    internal static EditorPalette Current { get; private set; } = new("Blue");
    internal static void Apply(string theme)
    {
        var app = Application.Current!;
        // Keep the templates and brush identities stable when the theme changes.
        // Replacing the button styles can leave a control-valued Content on the
        // old presenter while the new template tries to parent the same icon.
        Current.UpdateFrom(new EditorPalette(theme));
        if (installed != null) return;
        var p = Current;
        installed = new Styles();
        void Add(Style style) => installed!.Add(style);
        Add(new Style(x => x.OfType<Window>()) { Setters = {
            new Setter(TemplatedControl.FontSizeProperty, 13d),
            new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(Window.BackgroundProperty, p["Background"]) } });
        var template = new FuncControlTemplate<Button>((button, scope) =>
        {
            var content = new ContentPresenter { Name = "PART_ContentPresenter", Background = Brushes.Transparent, TextAlignment = TextAlignment.Center };
            scope.Register(content.Name, content);
            content.PropertyChanged += (_, change) =>
            {
                if (change.Property != ContentPresenter.ChildProperty || content.Child == null) return;
                // Align the visible letters with the button centre while keeping icons in place.
                foreach (var label in content.Child.GetSelfAndVisualDescendants().OfType<TextBlock>())
                    label.RenderTransform = new TranslateTransform(0, ButtonTextOffset);
            };
            content.Bind(ContentPresenter.ContentProperty, new TemplateBinding(ContentControl.ContentProperty), BindingPriority.Template);
            content.Bind(ContentPresenter.ContentTemplateProperty, new TemplateBinding(ContentControl.ContentTemplateProperty), BindingPriority.Template);
            content.Bind(ContentPresenter.HorizontalContentAlignmentProperty, new TemplateBinding(ContentControl.HorizontalContentAlignmentProperty), BindingPriority.Template);
            content.Bind(ContentPresenter.VerticalContentAlignmentProperty, new TemplateBinding(ContentControl.VerticalContentAlignmentProperty), BindingPriority.Template);
            content.Bind(TextElement.ForegroundProperty, new TemplateBinding(TemplatedControl.ForegroundProperty), BindingPriority.Template);
            var border = new Border { Child = content };
            border.Bind(Border.BackgroundProperty, new TemplateBinding(TemplatedControl.BackgroundProperty), BindingPriority.Template);
            border.Bind(Border.BorderBrushProperty, new TemplateBinding(TemplatedControl.BorderBrushProperty), BindingPriority.Template);
            border.Bind(Border.BorderThicknessProperty, new TemplateBinding(TemplatedControl.BorderThicknessProperty), BindingPriority.Template);
            border.Bind(Border.CornerRadiusProperty, new TemplateBinding(TemplatedControl.CornerRadiusProperty), BindingPriority.Template);
            border.Bind(Border.PaddingProperty, new TemplateBinding(TemplatedControl.PaddingProperty), BindingPriority.Template);
            return border;
        });
        Add(new Style(x => x.OfType<Button>()) { Setters = {
            new Setter(TemplatedControl.TemplateProperty, template),
            new Setter(TemplatedControl.BackgroundProperty, p["Raised"]),
            new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]),
            new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
            new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(10)),
            new Setter(TemplatedControl.FontSizeProperty, 12d),
            new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Center),
            new Setter(ContentControl.VerticalContentAlignmentProperty, VerticalAlignment.Center),
            new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 4)) } });
        foreach (var (name, background, foreground) in new[] {
            ("primary", "SaveButton", "SaveButtonText"), ("capture", "CaptureButton", "CaptureButtonText"), ("open", "OpenButton", "OpenButtonText"),
            ("paste", "PasteButton", "PasteButtonText"), ("copy", "CopyButton", "CopyButtonText"), ("save", "SaveButton", "SaveButtonText") })
        {
            Add(new Style(x => x.OfType<Button>().Class(name)) { Setters = {
                new Setter(TemplatedControl.BackgroundProperty, p[background]),
                new Setter(TemplatedControl.ForegroundProperty, p[foreground]),
                new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent) } });
            Add(new Style(x => x.OfType<Button>().Class(name).Class(":pointerover")) { Setters = {
                new Setter(TemplatedControl.BackgroundProperty, p[background]),
                new Setter(TemplatedControl.ForegroundProperty, p[foreground]),
                new Setter(Visual.OpacityProperty, .9d) } });
            Add(new Style(x => x.OfType<Button>().Class(name).Class(":pressed")) { Setters = { new Setter(Visual.OpacityProperty, .7d) } });
        }
        Add(new Style(x => x.OfType<Button>().Class("secondary")) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]) } });
        Add(new Style(x => x.OfType<Button>().Class("icon")) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent),
            new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent),
            new Setter(TemplatedControl.ForegroundProperty, p["Muted"]) } });
        Add(new Style(x => x.OfType<Button>().Class(":pointerover")) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Hover"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["SelectedBorder"]) } });
        Add(new Style(x => x.OfType<Button>().Class("selected")) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Selected"]),
            new Setter(TemplatedControl.ForegroundProperty, p["Accent"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["SelectedBorder"]) } });
        Add(new Style(x => x.OfType<Button>().Class("close").Class(":pointerover")) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, new SolidColorBrush(Color.Parse("#40EA6474"))),
            new Setter(TemplatedControl.ForegroundProperty, p["Danger"]),
            new Setter(TemplatedControl.BorderBrushProperty, Brushes.Transparent) } });
        Add(new Style(x => x.OfType<Button>().Class(":focus-visible")) { Setters = {
            new Setter(TemplatedControl.BorderBrushProperty, p["Accent"]),
            new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(2)) } });
        Add(new Style(x => x.OfType<Button>().Class(":pressed")) { Setters = { new Setter(Visual.OpacityProperty, .82d) } });
        Add(new Style(x => x.OfType<Button>().Class(":disabled")) { Setters = { new Setter(Visual.OpacityProperty, .35d) } });
        Add(new Style(x => x.OfType<TextBox>()) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Input"]), new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]), new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
            new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 6)), new Setter(TemplatedControl.FontSizeProperty, 13d) } });
        Add(new Style(x => x.OfType<ComboBox>()) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Input"]), new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]), new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(8)),
            new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 4)), new Setter(TemplatedControl.FontSizeProperty, 13d) } });
        Add(new Style(x => x.OfType<TabControl>().Class("settings-tabs").Descendant().OfType<TabItem>()) { Setters = {
            new Setter(TemplatedControl.ForegroundProperty, p["Muted"]),
            new Setter(TemplatedControl.FontSizeProperty, 13d),
            new Setter(TemplatedControl.PaddingProperty, new Thickness(12, 7)) } });
        Add(new Style(x => x.OfType<TabControl>().Class("settings-tabs").Descendant().OfType<TabItem>().Class(":selected")) { Setters = {
            new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.FontWeightProperty, FontWeight.SemiBold) } });
        Add(new Style(x => x.OfType<ContextMenu>()) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Card"]), new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]), new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(12)) } });
        Add(new Style(x => x.OfType<MenuItem>()) { Setters = { new Setter(TemplatedControl.FontSizeProperty, 12d), new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 7)) } });
        Add(new Style(x => x.OfType<MenuItem>().Class("active-tool")) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Selected"]),
            new Setter(TemplatedControl.ForegroundProperty, p["Accent"]),
            new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(6)) } });
        Add(new Style(x => x.OfType<FlyoutPresenter>()) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Card"]), new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]), new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
            new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(12)), new Setter(TemplatedControl.PaddingProperty, new Thickness(14)) } });
        // Keep Fluent inputs, menu highlights and flyouts in the same palette.
        foreach (string key in new[] { "ButtonBackgroundPointerOver", "ComboBoxBackgroundPointerOver", "MenuFlyoutItemBackgroundPointerOver" }) app.Resources[key] = p["Hover"];
        foreach (string key in new[] { "ComboBoxDropDownBackground", "MenuFlyoutPresenterBackground", "FlyoutPresenterBackground" }) app.Resources[key] = p["Card"];
        foreach (string key in new[] { "ComboBoxBorderBrushPointerOver", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused" }) app.Resources[key] = p["SelectedBorder"];
        foreach (string key in new[] { "TextControlBackgroundDisabled", "TextControlBackgroundFocused", "TextControlBackgroundPointerOver", "TextControlBackground", "ComboBoxBackgroundDisabled" }) app.Resources[key] = p["Input"];
        foreach (string key in new[] { "TextControlBorderBrushDisabled", "ComboBoxBorderBrushDisabled" }) app.Resources[key] = p["Border"];
        app.Resources["TabItemHeaderSelectedPipeFill"] = p["Accent"];
        app.Resources["TabItemHeaderForegroundSelected"] = p["Text"];
        app.Resources["TabItemHeaderForegroundUnselected"] = p["Muted"];
        app.Resources["TextControlForegroundFocused"] = p["Text"];
        app.Resources["TextControlForegroundPointerOver"] = p["Text"];
        app.Resources["SliderTrackThemeHeight"] = 6d;
        app.Resources["SliderPreContentMargin"] = new GridLength(6);
        app.Resources["SliderPostContentMargin"] = new GridLength(6);
        app.Resources["SliderHorizontalThumbWidth"] = 18d;
        app.Resources["SliderHorizontalThumbHeight"] = 18d;
        app.Resources["SliderThumbCornerRadius"] = new CornerRadius(9);
        foreach (string key in new[] { "SliderTrackFill", "SliderTrackFillPointerOver", "SliderTrackFillPressed" })
            app.Resources[key] = p["Thumb"];
        foreach (string key in new[] { "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed" })
            app.Resources[key] = p["Accent"];
        foreach (string key in new[] { "SliderThumbBackground", "SliderThumbBackgroundPointerOver", "SliderThumbBackgroundPressed" })
            app.Resources[key] = p["SaveButton"];
        Add(new Style(x => x.OfType<Slider>().Template().OfType<Thumb>()) { Setters = {
            new Setter(TemplatedControl.BorderBrushProperty, p["Card"]),
            new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(2)) } });
        app.Styles.Add(installed);
    }
}
