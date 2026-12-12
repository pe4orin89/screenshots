using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using SkiaSharp;

namespace Screenshots.Mac;

internal static class Dialogs
{
    internal static Button Button(string text, Action action)
    {
        var button = new Button { Content = Words.T(text), MinHeight = 32, Padding = new Thickness(12, 5) };
        if (text is "Apply" or "Save" or "Copy" or "Close") button.Classes.Add("primary");
        if (text == "Cancel") { button.Classes.Add("secondary"); button.IsCancel = true; }
        button.Click += async (_, _) =>
        {
            try { action(); }
            catch (Exception e) { if (TopLevel.GetTopLevel(button) is Window owner) await Message(owner, "Error", e.Message); }
        };
        return button;
    }
    internal static TextBlock Hint(string text) => new()
    {
        Text = Words.T(text), Foreground = EditorStyles.Current["Muted"],
        FontSize = 12, LineHeight = 17, TextWrapping = TextWrapping.Wrap
    };

    internal static Grid EmptyNotice(string icon, string caption)
    {
        var glyph = new EditorIcon(icon, 22);
        glyph.SetValue(EditorIcon.ForegroundProperty, EditorStyles.Current["Accent"]);
        var badge = new Border
        {
            Child = glyph, Background = EditorStyles.Current["CaptureButton"],
            Width = 40, Height = 40, CornerRadius = new CornerRadius(12)
        };
        var text = Hint(caption);
        text.VerticalAlignment = VerticalAlignment.Center;
        text.Foreground = EditorStyles.Current["Text"];
        text.FontSize = 13;
        Grid.SetColumn(text, 1);
        return new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 12, Children = { badge, text } };
    }

    internal static TextBlock InlineError() => new()
    {
        Foreground = EditorStyles.Current["Danger"], TextWrapping = TextWrapping.Wrap, IsVisible = false
    };

    internal static void ShowError(TextBlock error, string message)
    {
        error.Text = Words.T(message);
        error.IsVisible = true;
    }

    internal static TextBlock Label(string text) => new() { Text = Words.T(text), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 5, 0, 3), FontWeight = FontWeight.Medium };
    internal static Window Window(Window owner, string title, double width, double height)
    {
        var screen = owner.Screens.ScreenFromWindow(owner);
        double maxHeight = screen == null ? 720 : screen.WorkingArea.Height / screen.Scaling - 64;
        double maxWidth = screen == null ? 1000 : screen.WorkingArea.Width / screen.Scaling - 48;
        var dialog = new Window { Title = Words.T(title), Width = Math.Min(width, maxWidth), SizeToContent = SizeToContent.Height,
            MinWidth = Math.Min(width, maxWidth), MinHeight = 0, MaxWidth = maxWidth, MaxHeight = Math.Max(240, maxHeight),
            WindowStartupLocation = WindowStartupLocation.CenterOwner, RequestedThemeVariant = owner.RequestedThemeVariant,
            Background = EditorStyles.Current["PropertiesSurface"], ShowInTaskbar = false, UseLayoutRounding = true };
        dialog.Classes.Add("editor-dialog");
        return dialog;
    }
    internal static double BodyHeight(Window window, double reserve = 100) => Math.Max(100, window.MaxHeight - reserve);
    internal static StackPanel Row(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        foreach (var control in controls) row.Children.Add(control); return row;
    }
    internal static Grid FormField(string caption, Control input)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,180"), ColumnSpacing = 14 };
        var label = Label(caption);
        label.TextWrapping = TextWrapping.Wrap;
        row.Children.Add(label);
        Grid.SetColumn(input, 1);
        input.HorizontalAlignment = HorizontalAlignment.Stretch;
        row.Children.Add(input);
        Avalonia.Automation.AutomationProperties.SetName(input, Words.T(caption));
        return row;
    }

    internal static Border Preview(Control content) => new()
    {
        Child = content, CornerRadius = new CornerRadius(12), ClipToBounds = true,
        Background = EditorStyles.Current["Input"], BorderBrush = EditorStyles.Current["Divider"],
        BorderThickness = new Thickness(1)
    };

    internal static void SetContent(Window window, Control body, Control actions, Control? fixedHeader = null)
    {
        var palette = EditorStyles.Current;
        var root = new DockPanel();
        root.Classes.Add("dialog-body");
        var footer = new Border
        {
            Background = palette["PropertiesSurface"], BorderBrush = palette["Divider"],
            BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(20, 14),
            Child = actions
        };
        if (actions is StackPanel { Orientation: Orientation.Horizontal })
            actions.HorizontalAlignment = HorizontalAlignment.Right;
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        if (fixedHeader != null)
        {
            var header = new Border { Child = fixedHeader, Padding = new Thickness(20, 16, 20, 0) };
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);
        }
        root.Children.Add(new ScrollViewer
        {
            Content = new Border { Child = body, Padding = new Thickness(20, 16) },
            MaxHeight = fixedHeader == null ? BodyHeight(window, 118) : double.PositiveInfinity,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        });
        window.Content = root;
    }

    internal static TextBox Number(double value, double width = 76) => new() { Text = value.ToString("0.##", CultureInfo.InvariantCulture), Width = width, MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center };
    internal static bool TryRead(TextBox input, double min, double max, out double value)
    {
        bool parsed = double.TryParse(input.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)
            || double.TryParse(input.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return parsed && double.IsFinite(value) && value >= min && value <= max;
    }

    internal static double Read(TextBox input, double min, double max) => TryRead(input, min, max, out double value)
        ? value
        : throw new ArgumentException(string.Format(Words.T("Enter a number from {0} to {1}."), min, max));

    internal static (Grid Control, TextBox Input) NumberSlider(
        string caption, double value, double min, double max, double step = 1, double? usualMaximum = null, double? labelWidth = null)
    {
        double sliderMax = Math.Clamp(Math.Max(value, usualMaximum ?? max), min, max);
        var prefix = Label(caption);
        prefix.Margin = default;
        prefix.TextWrapping = TextWrapping.Wrap;
        var input = Number(value, 64);
        input.TextAlignment = TextAlignment.Center;
        var slider = new Slider
        {
            Minimum = min, Maximum = sliderMax, Value = Math.Clamp(value, min, sliderMax),
            TickFrequency = step, IsSnapToTickEnabled = true,
            SmallChange = step, LargeChange = step * 5, VerticalAlignment = VerticalAlignment.Center
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 12 };
        if (labelWidth is double width)
        {
            row.ColumnDefinitions.Insert(0, new ColumnDefinition(width, GridUnitType.Pixel));
            Grid.SetColumn(slider, 1);
        }
        else
        {
            row.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetRow(slider, 1);
            Grid.SetColumnSpan(slider, 2);
        }
        Grid.SetColumn(input, row.ColumnDefinitions.Count - 1);
        row.Children.Add(prefix);
        row.Children.Add(slider);
        row.Children.Add(input);
        AutomationProperties.SetName(input, Words.T(caption));
        AutomationProperties.SetName(slider, Words.T(caption));
        bool synchronizing = false;
        slider.PropertyChanged += (_, e) =>
        {
            if (e.Property == Slider.ValueProperty && !synchronizing)
                input.Text = slider.Value.ToString("0.##", CultureInfo.CurrentCulture);
        };
        input.TextChanged += (_, _) =>
        {
            if (!TryRead(input, min, max, out double exact) || Math.Abs(exact - slider.Value) < .000001) return;
            synchronizing = true;
            slider.Maximum = Math.Max(usualMaximum ?? max, exact);
            slider.Value = exact;
            synchronizing = false;
        };
        return (row, input);
    }

    internal static async Task Message(Window owner, string title, string message)
    {
        var window = Window(owner, title, 540, 260);
        var close = Button("Close", () => window.Close());
        close.IsCancel = true;
        var content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, LineHeight = 19 };
        SetContent(window, content, Row(close));
        await window.ShowDialog(owner);
    }
    internal static async Task<string?> Text(Window owner, string title, string initial, bool readOnly = false)
    {
        var window = Window(owner, title, 560, 380); var input = new TextBox { Text = initial, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, IsReadOnly = readOnly, MinHeight = 140, MaxHeight = BodyHeight(window), VerticalContentAlignment = VerticalAlignment.Top };
        var buttons = Row(Button("Cancel", () => window.Close((string?)null)), Button(readOnly ? "Copy" : "Apply", () =>
        {
            if (readOnly) Native.ss_clipboard_text(input.Text ?? "");
            window.Close(input.Text ?? "");
        }));
        SetContent(window, input, buttons);
        window.Opened += (_, _) => input.Focus();
        return await window.ShowDialog<string?>(owner);
    }
    internal static async Task<string?> Colour(Window owner, string initial, Action<string>? previewChanged = null,
        Screenshots.Mac.Core.Preferences? preferences = null, bool allowOpacity = true)
    {
        var window = Window(owner, allowOpacity ? "Colour" : "Shadow colour", 400, 600);
        var panel = new StackPanel { Spacing = 9 };
        var square = new ColourSquare();
        var hue = new Slider { Minimum = 0, Maximum = 359.9 };
        var alpha = new Slider { Minimum = 0, Maximum = 255, Value = 255 };
        var hex = new TextBox { Text = initial, MinHeight = 34 };
        var preview = new Border { Height = 28, CornerRadius = new CornerRadius(6) };
        string? displayedColour = null;
        bool syncing = false;
        void UpdatePreview(string value, bool writeHex = true)
        {
            bool changed = displayedColour != value;
            displayedColour = value;
            string displayHex = allowOpacity ? value : "#" + value[^6..];
            if (writeHex && hex.Text != displayHex) hex.Text = displayHex;
            if (!changed) return;
            preview.Background = new SolidColorBrush(Avalonia.Media.Color.Parse(value));
            previewChanged?.Invoke(value);
        }
        void ReadSliders(bool updateSquare = false)
        {
            if (syncing) return;
            square.Alpha = (byte)alpha.Value;
            square.Hue = hue.Value;
            if (updateSquare) square.Refresh();
            UpdatePreview(square.Hex);
        }
        string SelectedColour(string value) => allowOpacity ? Normalize(value) : "#FF" + Normalize(value)[^6..];
        void Set(string value, bool writeHex = true)
        {
            if (!ValidColour(value)) return;
            value = SelectedColour(value);
            if (value != displayedColour)
            {
                var colour = RenderEngine.Color(value);
                colour.ToHsv(out float h, out float s, out float v);
                syncing = true;
                hue.Value = h;
                alpha.Value = colour.Alpha;
                square.Hue = hue.Value;
                square.Saturation = s / 100;
                square.Brightness = v / 100;
                square.Alpha = colour.Alpha;
                syncing = false;
                square.Refresh();
            }
            UpdatePreview(value, writeHex);
        }
        hue.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) ReadSliders(true); };
        alpha.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) ReadSliders(); };
        square.Changed = () => ReadSliders();
        hex.LostFocus += (_, _) => Set(hex.Text ?? "");
        panel.Children.Add(Preview(square));
        AutomationProperties.SetName(hue, Words.T("Hue"));
        var hueRamp = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, .5, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, .5, RelativeUnit.Relative)
        };
        Color[] stops = [Colors.Red, Colors.Yellow, Colors.Lime, Colors.Cyan, Colors.Blue, Colors.Magenta, Colors.Red];
        for (int i = 0; i < stops.Length; i++)
            hueRamp.GradientStops.Add(new GradientStop(stops[i], i / (double)(stops.Length - 1)));
        foreach (string key in new[] { "SliderTrackFill", "SliderTrackFillPointerOver", "SliderTrackFillPressed",
            "SliderTrackValueFill", "SliderTrackValueFillPointerOver", "SliderTrackValueFillPressed" })
            hue.Resources[key] = Brushes.Transparent;
        panel.Children.Add(new Grid
        {
            Children =
            {
                new Border { Height = 6, CornerRadius = new CornerRadius(3), Background = hueRamp,
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0), IsHitTestVisible = false },
                hue
            }
        });
        var swatches = new WrapPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < SavedPalette.Colours.Length; i++)
        {
            int index = i;
            string value = SavedPalette.At(preferences, index);
            var button = new Button
            {
                Width = 27, Height = 27, Margin = new Thickness(2), BorderThickness = new Thickness(1),
                BorderBrush = Brushes.Gray, CornerRadius = new CornerRadius(15)
            };
            void UpdateSwatch()
            {
                button.Background = new SolidColorBrush(Color.Parse(value));
                ToolTip.SetTip(button, preferences == null ? value : value + " · " + Words.T("Right-click to edit swatch"));
            }
            UpdateSwatch();
            button.Click += (_, _) => Set(value);
            if (preferences != null)
            {
                var replace = new MenuItem { Header = Words.T("Save current colour here") };
                var reset = new MenuItem { Header = Words.T("Reset swatch") };
                async void Store(string? next)
                {
                    try
                    {
                        SavedPalette.Replace(preferences, index, next);
                        value = SavedPalette.At(preferences, index);
                        UpdateSwatch();
                    }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                    {
                        await Message(window, "Error", error.Message);
                    }
                }
                replace.Click += (_, _) => Store(displayedColour);
                reset.Click += (_, _) => Store(null);
                button.ContextMenu = new ContextMenu { Items = { replace, reset } };
            }
            swatches.Children.Add(button);
        }
        var clear = new Button
        {
            Width = 27, Height = 27, Margin = new Thickness(2), BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(15),
            Content = new EditorIcon("close", 14)
        };
        ToolTip.SetTip(clear, Words.T("Transparent"));
        clear.Click += (_, _) => Set("#00000000");
        if (allowOpacity) swatches.Children.Add(clear);
        panel.Children.Add(swatches);
        var valueRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,42"), ColumnSpacing = 8 };
        valueRow.Children.Add(hex);
        Grid.SetColumn(preview, 1);
        valueRow.Children.Add(preview);
        panel.Children.Add(valueRow);
        var opacityAmount = new TextBlock { Text = "100%", MinWidth = 36, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Right };
        alpha.Width = 134;
        alpha.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) opacityAmount.Text = $"{alpha.Value / 255:P0}"; };
        AutomationProperties.SetName(alpha, Words.T("Opacity"));
        if (allowOpacity) panel.Children.Add(FormField("Opacity", Row(alpha, opacityAmount)));
        var sample = Button("Eyedropper", async () =>
        {
            window.Opacity = 0;
            try { string? value = await Native.SampleColor(); if (value != null) Set(value); }
            finally { window.Opacity = 1; window.Activate(); }
        });
        sample.HorizontalAlignment = HorizontalAlignment.Left;
        panel.Children.Add(sample);
        var error = InlineError();
        panel.Children.Add(error);
        AutomationProperties.SetName(hex, "HEX");
        hex.TextChanged += (_, _) =>
        {
            error.IsVisible = false;
            Set(hex.Text ?? "", writeHex: false);
        };
        var actions = Row(Button("Cancel", () => window.Close((string?)null)), Button("Apply", () =>
        {
            if (ValidColour(hex.Text)) window.Close(SelectedColour(hex.Text!));
            else
            {
                ShowError(error, "Enter a colour in #RRGGBB or #AARRGGBB format.");
                hex.Focus();
            }
        }));
        SetContent(window, panel, actions);
        Set(initial);
        return await window.ShowDialog<string?>(owner);
    }
    internal static bool ValidColour(string? s) => s != null && (s.Length == 7 || s.Length == 9) && s[0] == '#' && s.Skip(1).All(Uri.IsHexDigit);
    internal static string Normalize(string s) => (s.Length == 7 ? "#FF" + s[1..] : s).ToUpperInvariant();
}

internal sealed class ColourSquare : Control
{
    internal double Hue, Saturation = 1, Brightness = 1;
    internal byte Alpha = 255;
    internal Action? Changed;
    private readonly WriteableBitmap image = new(new PixelSize(320, 180), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
    internal string Hex { get { var c = SKColor.FromHsv((float)Hue, (float)(Saturation * 100), (float)(Brightness * 100), Alpha); return $"#{c.Alpha:X2}{c.Red:X2}{c.Green:X2}{c.Blue:X2}"; } }
    internal ColourSquare() { Height = 180; MinWidth = 280; ClipToBounds = true; Refresh(); }
    internal void Refresh()
    {
        using var pixels = image.Lock(); using var bitmap = new SKBitmap(); bitmap.InstallPixels(new SKImageInfo(320, 180, SKColorType.Bgra8888, SKAlphaType.Premul), pixels.Address, pixels.RowBytes);
        for (int y = 0; y < 180; y++) for (int x = 0; x < 320; x++) bitmap.SetPixel(x, y, SKColor.FromHsv((float)Hue, x / 319f * 100, (1 - y / 179f) * 100)); InvalidateVisual();
    }
    public override void Render(DrawingContext context) { context.DrawImage(image, new Rect(0, 0, 320, 180), new Rect(0, 0, Bounds.Width, Bounds.Height)); context.DrawEllipse(null, new Pen(Brushes.White, 2), new Point(Saturation * Bounds.Width, (1 - Brightness) * Bounds.Height), 5, 5); }
    private void Pick(Point p) { Saturation = Math.Clamp(p.X / Math.Max(1, Bounds.Width), 0, 1); Brightness = 1 - Math.Clamp(p.Y / Math.Max(1, Bounds.Height), 0, 1); InvalidateVisual(); Changed?.Invoke(); }
    protected override void OnPointerPressed(PointerPressedEventArgs e) { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { e.Pointer.Capture(this); Pick(e.GetPosition(this)); } }
    protected override void OnPointerMoved(PointerEventArgs e) { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) Pick(e.GetPosition(this)); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { e.Pointer.Capture(null); }
}
