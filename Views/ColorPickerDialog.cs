using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Screenshots.Controls;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed class ColorPickerDialog : Window
{
    public static readonly string[] Presets = { "#FFFFFFFF", "#FFF0F0F0", "#FFD4D7DC", "#FF6B7280", "#FF24262B", "#FF000000", "#FFFF647C", "#FFFFC857", "#FFFDECC8", "#FFDCEFE2", "#FF4BBF85", "#FF26D3C5", "#FFDCEBFA", "#FF58A6FF", "#FFA78BFA", "#FFF1DCEF" };
    private readonly HsvColorSelector _selector;
    private readonly TextBox _hex;
    private readonly Slider _alpha;
    private readonly TextBlock _alphaLabel, _error;
    private readonly Border _newPreview;
    private readonly Button _apply;
    private readonly bool _allowAlpha;
    private readonly UniformGrid _presets = new() { Columns = 8, Margin = new Thickness(0, 0, 0, 3) };
    private bool _sync, _sampling, _closed;
    public Color SelectedColor { get; private set; }
    public ColorPickerDialog(Color initial, bool allowAlpha = true)
    {
        _allowAlpha = allowAlpha;
        if (!allowAlpha) initial.A = 255;
        DialogUi.Configure(this, L.T("Выбор цвета"), 410, 650); MinWidth = 360; MinHeight = 360; MaxHeight = Math.Max(360, SystemParameters.WorkArea.Height - 48); ResizeMode = ResizeMode.CanResize;
        var layout = new Grid { Margin = new Thickness(16) }; layout.RowDefinitions.Add(new RowDefinition()); layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Content = DialogUi.Container(layout);
        var body = new StackPanel(); layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var eyedropper = new Button { Name = "ScreenEyedropperButton", Content = L.T("Пипетка"), Padding = new Thickness(10, 5, 10, 5), MinHeight = 30, ToolTip = L.T("Взять цвет с экрана. Модалки временно скроются; Esc — отмена.") };
        DockPanel.SetDock(eyedropper, Dock.Right); heading.Children.Add(eyedropper);
        heading.Children.Add(new TextBlock { Text = L.T("Выберите цвет"), FontSize = 19, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); body.Children.Add(heading);
        _selector = new HsvColorSelector { Height = 182, Margin = new Thickness(0, 0, 0, 6) }; body.Children.Add(_selector);
        body.Children.Add(DialogUi.Label(L.T("Моя палитра"))); body.Children.Add(_presets); RefreshPalette();
        var paletteHint = new TextBlock { Text = L.T("Правый щелчок по кругу — заменить его цвет"), TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 0, 0, 3) }; paletteHint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); body.Children.Add(paletteHint);
        var previewRow = new DockPanel { Margin = new Thickness(0, 8, 0, 6) };
        var transparent = new Button { Content = L.T("Прозрачный"), Height = 30, Padding = new Thickness(10, 4, 10, 4), MinHeight = 0, HorizontalAlignment = HorizontalAlignment.Right }; transparent.Click += (_, _) => SetColor(Color.FromArgb(0, SelectedColor.R, SelectedColor.G, SelectedColor.B)); DockPanel.SetDock(transparent, Dock.Right); previewRow.Children.Add(transparent);
        var previews = new StackPanel { Orientation = Orientation.Horizontal };
        previews.Children.Add(Preview(initial, L.T("Исходный цвет"))); var current = Preview(initial, L.T("Новый цвет")); _newPreview = (Border)current.Child; previews.Children.Add(current); previewRow.Children.Add(previews); body.Children.Add(previewRow);
        var hexRow = new Grid(); hexRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(42) }); hexRow.ColumnDefinitions.Add(new ColumnDefinition());
        hexRow.Children.Add(new TextBlock { Text = "HEX", VerticalAlignment = VerticalAlignment.Center });
        _hex = new TextBox { Name = "HexInput", FontFamily = new FontFamily("Consolas"), Margin = new Thickness(0, 3, 0, 3), ToolTip = "#RRGGBB / #AARRGGBB" }; Grid.SetColumn(_hex, 1); hexRow.Children.Add(_hex); body.Children.Add(hexRow);
        _alphaLabel = DialogUi.Label(""); body.Children.Add(_alphaLabel);
        _alpha = new Slider { Name = "AlphaInput", Minimum = 0, Maximum = 255, TickFrequency = 1, IsSnapToTickEnabled = true, Margin = new Thickness(0) }; body.Children.Add(_alpha);
        if (!allowAlpha) transparent.Visibility = _alphaLabel.Visibility = _alpha.Visibility = Visibility.Collapsed;
        _error = new TextBlock { Text = L.T("Введите HEX: #RRGGBB или #AARRGGBB"), Visibility = Visibility.Collapsed, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) }; _error.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush"); body.Children.Add(_error);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; Grid.SetRow(footer, 1); layout.Children.Add(footer);
        var cancel = DialogUi.Button(L.T("Отмена"), () => DialogResult = false); cancel.Name = "ColorCancelButton"; cancel.IsCancel = true; footer.Children.Add(cancel);
        _apply = DialogUi.Button(L.T("Применить"), () =>
        {
            if (!TryParseHex(_hex.Text, out var color)) return;
            if (!_allowAlpha) color.A = 255;
            SelectedColor = color;
            DialogResult = true;
        }, true);
        _apply.Name = "ColorApplyButton"; _apply.IsDefault = true; footer.Children.Add(_apply);
        _selector.ColorChanged += color => { if (!_sync) SetColor(color); };
        _alpha.ValueChanged += (_, _) => { if (!_sync) SetColor(Color.FromArgb((byte)_alpha.Value, SelectedColor.R, SelectedColor.G, SelectedColor.B)); };
        _hex.TextChanged += (_, _) =>
        {
            if (_sync) return;
            bool valid = TryParseHex(_hex.Text, out var color); _apply.IsEnabled = valid; _error.Text = L.T("Введите HEX: #RRGGBB или #AARRGGBB"); _error.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
            if (valid) SetColor(color, false);
        };
        SetColor(initial);
        ColorPalette.Changed += RefreshPalette;
        Closed += (_, _) => { _closed = true; ColorPalette.Changed -= RefreshPalette; };
        eyedropper.Click += async (_, _) =>
        {
            if (_sampling) return; _sampling = true; eyedropper.IsEnabled = false;
            try { var color = await ScreenColorSampler.PickAsync(this); if (!_closed) { if (color.HasValue) SetColor(color.Value); Activate(); _selector.Focus(); } }
            catch (Exception ex) { if (!_closed) { _error.Text = L.T("Не удалось взять цвет с экрана: ") + ex.Message; _error.Visibility = Visibility.Visible; } }
            finally { _sampling = false; if (!_closed) eyedropper.IsEnabled = true; }
        };
        Loaded += (_, _) => _selector.Focus();
    }
    private void RefreshPalette()
    {
        _presets.Children.Clear(); var colors = ColorPalette.Colors;
        for (int i = 0; i < colors.Length; i++)
        {
            int index = i; string hex = colors[i]; var button = Swatch(hex); button.Name = "PaletteSlot" + index;
            button.Click += (_, _) => SetColor((Color)ColorConverter.ConvertFromString(hex));
            var menu = new ContextMenu(); var replace = new MenuItem { Header = L.T("Заменить текущим цветом") }; var reset = new MenuItem { Header = L.T("Вернуть стандартный цвет") };
            replace.Click += (_, _) => SavePaletteSlot(index, false); reset.Click += (_, _) => SavePaletteSlot(index, true);
            menu.Items.Add(replace); menu.Items.Add(reset); button.ContextMenu = menu; _presets.Children.Add(button);
        }
    }
    private void SavePaletteSlot(int index, bool reset)
    {
        try { if (reset) ColorPalette.Reset(index); else ColorPalette.Replace(index, SelectedColor); }
        catch (Exception ex) { _error.Text = L.T("Не удалось сохранить палитру: ") + ex.Message; _error.Visibility = Visibility.Visible; }
    }
    internal void SetColor(Color color, bool updateHex = true)
    {
        if (!_allowAlpha) color.A = 255;
        _sync = true;
        try
        {
            SelectedColor = color; _selector.SelectedColor = color; _alpha.Value = color.A;
            _alphaLabel.Text = L.F("Непрозрачность: {0}%", (int)Math.Round(color.A * 100 / 255.0)); _newPreview.Background = new SolidColorBrush(color);
            if (updateHex) _hex.Text = color.ToString(); _apply.IsEnabled = true; _error.Visibility = Visibility.Collapsed;
        }
        finally { _sync = false; }
    }
    internal static bool TryParseHex(string text, out Color color)
    {
        color = default; text = text.Trim();
        if (text.Length is not (7 or 9) || text[0] != '#' || text.Skip(1).Any(c => !Uri.IsHexDigit(c))) return false;
        if (!uint.TryParse(text[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint number)) return false;
        color = Color.FromArgb(text.Length == 7 ? (byte)255 : (byte)(number >> 24), (byte)(number >> 16), (byte)(number >> 8), (byte)number); return true;
    }
    public static Button Swatch(string hex)
    {
        var button = new Button { Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)), Width = 24, Height = 24, MinHeight = 0, Padding = new Thickness(0), Margin = new Thickness(0, 0, 5, 5), ToolTip = hex, FocusVisualStyle = null };
        button.SetResourceReference(BorderBrushProperty, "MutedBrush"); System.Windows.Automation.AutomationProperties.SetName(button, L.F("Цвет {0}", hex)); return button;
    }
    private static Border Preview(Color color, string label)
    {
        var drawing = new DrawingGroup(); using (var dc = drawing.Open()) { dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 12, 12)); dc.DrawRectangle(Brushes.LightGray, null, new Rect(0, 0, 6, 6)); dc.DrawRectangle(Brushes.LightGray, null, new Rect(6, 6, 6, 6)); }
        var checker = new DrawingBrush(drawing) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 12, 12), Stretch = Stretch.None };
        var preview = new Border { Width = 48, Height = 30, Margin = new Thickness(0, 0, 7, 0), BorderThickness = new Thickness(1), Background = checker, Child = new Border { Background = new SolidColorBrush(color) }, ToolTip = label };
        preview.SetResourceReference(Border.BorderBrushProperty, "BorderBrush"); return preview;
    }
}
