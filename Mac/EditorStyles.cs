using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Screenshots.Mac;

internal static class EditorStyles
{
    private static Styles? installed;
    internal static EditorPalette Current { get; private set; } = new("Blue");
    internal static void Apply(string theme)
    {
        var app = Application.Current!;
        Current = new EditorPalette(theme);
        if (installed != null) app.Styles.Remove(installed);
        var p = Current;
        installed = new Styles();
        void Add(Style style) => installed!.Add(style);
        Add(new Style(x => x.OfType<Window>()) { Setters = {
            new Setter(TemplatedControl.FontSizeProperty, 12d),
            new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(Window.BackgroundProperty, p["Background"]) } });
        var template = new FuncControlTemplate<Button>((button, scope) =>
        {
            var content = new ContentPresenter { Name = "PART_ContentPresenter", HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            scope.Register(content.Name, content);
            content.Bind(ContentPresenter.ContentProperty, button.GetObservable(ContentControl.ContentProperty));
            content.Bind(ContentPresenter.ContentTemplateProperty, button.GetObservable(ContentControl.ContentTemplateProperty));
            content.Bind(TextElement.ForegroundProperty, button.GetObservable(TemplatedControl.ForegroundProperty));
            var border = new Border { Child = content };
            border.Bind(Border.BackgroundProperty, button.GetObservable(TemplatedControl.BackgroundProperty));
            border.Bind(Border.BorderBrushProperty, button.GetObservable(TemplatedControl.BorderBrushProperty));
            border.Bind(Border.BorderThicknessProperty, button.GetObservable(TemplatedControl.BorderThicknessProperty));
            border.Bind(Border.CornerRadiusProperty, button.GetObservable(TemplatedControl.CornerRadiusProperty));
            border.Bind(Border.PaddingProperty, button.GetObservable(TemplatedControl.PaddingProperty));
            return border;
        });
        Add(new Style(x => x.OfType<Button>()) { Setters = {
            new Setter(TemplatedControl.TemplateProperty, template),
            new Setter(TemplatedControl.BackgroundProperty, p["Raised"]),
            new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]),
            new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
            new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(7)),
            new Setter(TemplatedControl.FontSizeProperty, 12d),
            new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 4)) } });
        foreach (var (name, background, foreground) in new[] {
            ("capture", "CaptureButton", "CaptureButtonText"), ("open", "OpenButton", "OpenButtonText"),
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
        Add(new Style(x => x.OfType<Button>().Class(":pressed")) { Setters = { new Setter(Visual.OpacityProperty, .7d) } });
        Add(new Style(x => x.OfType<Button>().Class(":disabled")) { Setters = { new Setter(Visual.OpacityProperty, .35d) } });
        Add(new Style(x => x.OfType<TextBox>()) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Input"]), new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]), new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(6)),
            new Setter(TemplatedControl.PaddingProperty, new Thickness(8, 4)), new Setter(TemplatedControl.FontSizeProperty, 12d) } });
        Add(new Style(x => x.OfType<ComboBox>()) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Input"]), new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]), new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(6)),
            new Setter(TemplatedControl.PaddingProperty, new Thickness(8, 2)), new Setter(TemplatedControl.FontSizeProperty, 12d) } });
        Add(new Style(x => x.OfType<ContextMenu>()) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Card"]), new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]), new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(9)) } });
        Add(new Style(x => x.OfType<MenuItem>()) { Setters = { new Setter(TemplatedControl.FontSizeProperty, 12d), new Setter(TemplatedControl.PaddingProperty, new Thickness(10, 7)) } });
        Add(new Style(x => x.OfType<FlyoutPresenter>()) { Setters = {
            new Setter(TemplatedControl.BackgroundProperty, p["Card"]), new Setter(TemplatedControl.ForegroundProperty, p["Text"]),
            new Setter(TemplatedControl.BorderBrushProperty, p["Border"]), new Setter(TemplatedControl.BorderThicknessProperty, new Thickness(1)),
            new Setter(TemplatedControl.CornerRadiusProperty, new CornerRadius(9)), new Setter(TemplatedControl.PaddingProperty, new Thickness(14)) } });
        // Keep Fluent inputs, menu highlights and flyouts in the same palette.
        foreach (string key in new[] { "ButtonBackgroundPointerOver", "ComboBoxBackgroundPointerOver", "MenuFlyoutItemBackgroundPointerOver" }) app.Resources[key] = p["Hover"];
        foreach (string key in new[] { "ComboBoxDropDownBackground", "MenuFlyoutPresenterBackground", "FlyoutPresenterBackground" }) app.Resources[key] = p["Card"];
        foreach (string key in new[] { "ComboBoxBorderBrushPointerOver", "TextControlBorderBrushPointerOver", "TextControlBorderBrushFocused" }) app.Resources[key] = p["SelectedBorder"];
        app.Styles.Add(installed);
    }
}
