using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

internal sealed class ShadowEditor : StackPanel
{
    private readonly CheckBox enabled = new() { Content = Words.T("Shadow") };
    private readonly Border swatch = new() { Width = 15, Height = 15, CornerRadius = new CornerRadius(4),
        BorderThickness = new Thickness(1), BorderBrush = EditorStyles.Current["Thumb"] };
    private readonly ShadowOffsetDial dial = new();
    private readonly TextBlock distance = new() { FontSize = 11, Foreground = EditorStyles.Current["Muted"],
        HorizontalAlignment = HorizontalAlignment.Center };
    private readonly Slider blur, spread, opacity;
    private readonly Button colour;
    private readonly Grid controls;
    private string rgb = "#000000";
    private bool loading;
    private ShadowSettings? settings;
    internal event Action? Changed;

    internal ShadowSettings? Settings
    {
        get => settings;
        set
        {
            settings = value?.Normalized();
            var shadow = settings ?? ShadowSettings.Default;
            loading = true;
            enabled.IsChecked = shadow.Enabled;
            rgb = "#" + shadow.Color[^6..];
            dial.Offset = new Vector(shadow.OffsetX, shadow.OffsetY);
            opacity.Value = RenderEngine.Color(shadow.Color).Alpha * 100d / 255;
            blur.Value = shadow.Blur;
            spread.Value = shadow.Spread;
            Refresh();
            loading = false;
        }
    }

    internal ShadowEditor(Func<string, Action<string>, Task<string?>> pickColour)
    {
        Spacing = 6;
        Children.Add(new Border { Height = 1, Background = EditorStyles.Current["Divider"] });
        colour = Dialogs.Button("Shadow colour", async () =>
        {
            string original = rgb;
            void Preview(string value)
            {
                rgb = "#" + value[^6..];
                Capture();
            }
            var result = await pickColour(rgb, Preview);
            Preview(result ?? original);
        });
        colour.MinHeight = 28;
        colour.Padding = new Thickness(9, 3);
        colour.Content = Dialogs.Row(swatch, new TextBlock { Text = Words.T("Shadow colour") });
        AutomationProperties.SetName(colour, Words.T("Shadow colour"));
        var header = new DockPanel { LastChildFill = false };
        DockPanel.SetDock(colour, Dock.Right);
        header.Children.Add(colour);
        header.Children.Add(enabled);
        Children.Add(header);
        var metrics = new StackPanel { Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        blur = AddMetric(metrics, "Blur", ShadowSettings.BlurLimit, " px");
        spread = AddMetric(metrics, "Spread", ShadowSettings.SpreadLimit, " px");
        opacity = AddMetric(metrics, "Opacity", 100, "%");
        var position = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { dial, distance } };
        controls = new Grid { ColumnDefinitions = new ColumnDefinitions("94,*"), ColumnSpacing = 14 };
        Grid.SetColumn(metrics, 1);
        controls.Children.Add(position);
        controls.Children.Add(metrics);
        Children.Add(controls);
        enabled.IsCheckedChanged += (_, _) => Capture();
        dial.Changed += Capture;
        Settings = null;
    }

    private Slider AddMetric(StackPanel parent, string label, double maximum, string suffix)
    {
        var header = new DockPanel();
        var value = new TextBlock { FontSize = 11, Foreground = EditorStyles.Current["Muted"], Text = "0" + suffix };
        DockPanel.SetDock(value, Dock.Right);
        header.Children.Add(value);
        header.Children.Add(new TextBlock { Text = Words.T(label), FontSize = 12, TextWrapping = TextWrapping.Wrap });
        var slider = new Slider
        {
            Maximum = maximum, SmallChange = 1, LargeChange = 5, TickFrequency = 1, IsSnapToTickEnabled = true,
            Height = 22, MinHeight = 0
        };
        AutomationProperties.SetName(slider, Words.T(label));
        slider.ValueChanged += (_, _) =>
        {
            value.Text = slider.Value.ToString("0") + suffix;
            Capture();
        };
        parent.Children.Add(new StackPanel { Children = { header, slider } });
        return slider;
    }

    private void Refresh()
    {
        colour.IsVisible = controls.IsVisible = enabled.IsChecked == true;
        swatch.Background = new SolidColorBrush(Color.Parse(rgb));
        distance.Text = $"{dial.Offset.Length:0.#} px";
        AutomationProperties.SetItemStatus(dial, $"X {dial.Offset.X:0.#}, Y {dial.Offset.Y:0.#}");
    }

    private void Capture()
    {
        if (loading) return;
        Refresh();
        var alpha = (byte)Math.Round(opacity.Value * 255 / 100);
        var next = new ShadowSettings
        {
            Enabled = enabled.IsChecked == true, Color = $"#{alpha:X2}{rgb[1..]}",
            OffsetX = dial.Offset.X, OffsetY = dial.Offset.Y, Blur = blur.Value, Spread = spread.Value
        };
        if (next == settings) return;
        settings = next == ShadowSettings.Default ? null : next;
        Changed?.Invoke();
    }
}
