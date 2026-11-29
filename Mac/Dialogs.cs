using System.Globalization;
using Avalonia;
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
        var button = new Button { Content = Words.T(text), MinHeight = 32, Padding = new Thickness(12, 5), VerticalContentAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center };
        button.Click += async (_, _) =>
        {
            try { action(); }
            catch (Exception e) { if (TopLevel.GetTopLevel(button) is Window owner) await Message(owner, "Error", e.Message); }
        };
        return button;
    }
    internal static TextBlock Label(string text) => new() { Text = Words.T(text), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 0, 4) };
    internal static Window Window(Window owner, string title, double width, double height)
    {
        var screen = owner.Screens.ScreenFromWindow(owner);
        double maxHeight = screen == null ? 720 : screen.WorkingArea.Height / screen.Scaling - 64;
        double maxWidth = screen == null ? 1000 : screen.WorkingArea.Width / screen.Scaling - 48;
        return new Window { Title = Words.T(title), Width = Math.Min(width, maxWidth), SizeToContent = SizeToContent.Height,
            MinWidth = Math.Min(width, maxWidth), MinHeight = 0, MaxWidth = maxWidth, MaxHeight = Math.Max(240, maxHeight),
            WindowStartupLocation = WindowStartupLocation.CenterOwner, RequestedThemeVariant = owner.RequestedThemeVariant,
            Background = EditorStyles.Current["PropertiesSurface"], ShowInTaskbar = false };
    }
    internal static double BodyHeight(Window window, double reserve = 100) => Math.Max(100, window.MaxHeight - reserve);
    internal static StackPanel Row(params Control[] controls)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        foreach (var control in controls) row.Children.Add(control); return row;
    }
    internal static TextBox Number(double value, double width = 76) => new() { Text = value.ToString("0.##", CultureInfo.InvariantCulture), Width = width, MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center };
    internal static double Read(TextBox text, double min, double max) => double.TryParse(text.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) && value >= min && value <= max ? value : throw new ArgumentException($"Enter a number from {min} to {max}.");
    internal static async Task Message(Window owner, string title, string message)
    {
        var window = Window(owner, title, 540, 260);
        var panel = new DockPanel { Margin = new Thickness(20) };
        var close = Button("Close", () => window.Close()); close.HorizontalAlignment = HorizontalAlignment.Right; DockPanel.SetDock(close, Dock.Bottom); panel.Children.Add(close);
        panel.Children.Add(new ScrollViewer { MaxHeight = BodyHeight(window), Content = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap } }); window.Content = panel;
        await window.ShowDialog(owner);
    }
    internal static async Task<string?> Text(Window owner, string title, string initial, bool readOnly = false)
    {
        var window = Window(owner, title, 560, 380); var input = new TextBox { Text = initial, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, IsReadOnly = readOnly, MinHeight = 140, MaxHeight = BodyHeight(window), VerticalContentAlignment = VerticalAlignment.Top };
        var panel = new DockPanel { Margin = new Thickness(16) }; var buttons = Row(Button("Cancel", () => window.Close((string?)null)), Button(readOnly ? "Copy" : "Apply", () => { if (readOnly) Native.ss_clipboard_text(input.Text ?? ""); window.Close(input.Text ?? ""); }));
        buttons.HorizontalAlignment = HorizontalAlignment.Right; buttons.Margin = new Thickness(0, 14, 0, 0); DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons); panel.Children.Add(input); window.Content = panel;
        window.Opened += (_, _) => input.Focus();
        return await window.ShowDialog<string?>(owner);
    }
    internal static async Task<string?> Colour(Window owner, string initial)
    {
        var window = Window(owner, "Colour", 400, 600);
        var layout = new DockPanel { Margin = new Thickness(18) }; var panel = new StackPanel { Spacing = 10 };
        var square = new ColourSquare(); var hue = new Slider { Minimum = 0, Maximum = 359.9, Value = 0 }; var alpha = new Slider { Minimum = 0, Maximum = 255, Value = 255 };
        var hex = new TextBox { Text = initial, MinHeight = 34 }; var preview = new Border { Height = 28, CornerRadius = new CornerRadius(6) }; bool syncing = false;
        void Refresh(bool updateSquare = true)
        {
            if (syncing) return; syncing = true; square.Alpha = (byte)alpha.Value; square.Hue = hue.Value;
            string value = square.Hex; hex.Text = value; preview.Background = new SolidColorBrush(Avalonia.Media.Color.Parse(value));
            if (updateSquare) square.Refresh(); syncing = false;
        }
        void Set(string value)
        {
            if (!ValidColour(value)) return; var c = RenderEngine.Color(value); c.ToHsv(out float h, out float s, out float v);
            syncing = true; hue.Value = h; alpha.Value = c.Alpha; square.Hue = h; square.Saturation = s / 100; square.Brightness = v / 100; square.Alpha = c.Alpha; syncing = false; Refresh();
        }
        hue.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) Refresh(); }; alpha.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) Refresh(); };
        square.Changed = () => Refresh(false); hex.LostFocus += (_, _) => Set(hex.Text ?? "");
        panel.Children.Add(square); panel.Children.Add(hue);
        var swatches = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (string value in new[] { "#FFFFFFFF", "#FFE5E7EB", "#FF111827", "#FF000000", "#FFEA6474", "#FFFFD166", "#FF57D5C9", "#FF5AA5FF", "#FFA88CFF", "#FF4DBF8D", "#00000000" })
        {
            string colour = value; var b = new Button { Width = 30, Height = 30, Margin = new Thickness(3), Background = new SolidColorBrush(Avalonia.Media.Color.Parse(value)), BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, CornerRadius = new CornerRadius(15) }; ToolTip.SetTip(b, value); b.Click += (_, _) => Set(colour); swatches.Children.Add(b);
        }
        panel.Children.Add(swatches); panel.Children.Add(hex); panel.Children.Add(Label("Transparent")); panel.Children.Add(alpha); panel.Children.Add(preview);
        var sample = Button("Eyedropper", async () => { window.Opacity = 0; try { string? value = await Native.SampleColor(); if (value != null) Set(value); } finally { window.Opacity = 1; window.Activate(); } }); panel.Children.Add(sample);
        var actions = Row(Button("Cancel", () => window.Close((string?)null)), Button("Apply", () => { if (ValidColour(hex.Text)) window.Close(Normalize(hex.Text!)); })); actions.HorizontalAlignment = HorizontalAlignment.Right; actions.Margin = new Thickness(0, 16, 0, 0); DockPanel.SetDock(actions, Dock.Bottom); layout.Children.Add(actions); layout.Children.Add(new ScrollViewer { Content = panel, MaxHeight = BodyHeight(window, 110) }); window.Content = layout; Set(initial);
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
