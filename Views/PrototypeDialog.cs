using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed class PrototypeDialog : Window
{
    private enum ColorPart { Background, Ink, Outline }
    private readonly PrototypeInput _input;
    private readonly PrototypeEdit? _edit;
    private readonly bool _replace;
    private readonly CancellationTokenSource _cancel = new();
    private readonly Image _preview = new() { Stretch = Stretch.Fill };
    private readonly Border _previewBacking = new();
    private readonly TextBlock _backgroundHint = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 6) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
    private readonly TextBox _text = new() { Name = "PrototypeTextInput", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 84, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly ComboBox _matches = new() { Name = "PrototypeMatches" }, _family = new() { IsEditable = true };
    private readonly TextBox _size = new() { Name = "PrototypeSizeInput", Text = "24", Width = 64, MinHeight = 30, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 8, 0), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly CheckBox _bold = new(), _italic = new(), _original = new();
    private readonly CheckBox _outline = new() { Name = "PrototypeTextOutline", Margin = new Thickness(8, 0, 0, 0) };
    private readonly StackPanel _outlineOptions = new() { Visibility = Visibility.Collapsed };
    private readonly TextBox _outlineSize = new() { Name = "PrototypeOutlineWidthInput", Text = "1", Width = 54, MinHeight = 30, Padding = new Thickness(7, 5, 7, 5), Margin = new Thickness(0, 0, 8, 0) };
    private readonly Slider _outlineSlider = new() { Name = "PrototypeOutlineWidthSlider", Minimum = .25, Maximum = 12, Value = 1, TickFrequency = .25, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center };
    private readonly CheckBox _soften = new() { Name = "PrototypeSoftenText" };
    private readonly Slider _softness = new() { Name = "PrototypeSoftnessSlider", Minimum = .2, Maximum = 4, Value = .3, TickFrequency = .1, IsSnapToTickEnabled = true, IsEnabled = false, Margin = new Thickness(0, 4, 0, 2) };
    private readonly TextBlock _softnessLabel = new() { Margin = new Thickness(0, 3, 0, 3) };
    private readonly Border _backgroundSwatch = new() { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 7, 0) };
    private readonly Border _inkSwatch = new() { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 7, 0) };
    private readonly Border _outlineSwatch = new() { Width = 18, Height = 18, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 7, 0) };
    private readonly Button _apply;
    private readonly Color _sourceBackground;
    private Color _background, _ink = Colors.Black, _outlineColor = Colors.Black;
    private Color _patchColor;
    private BitmapSource? _changedPatch;
    private Rect _inkBounds;
    private string _reference = " ";
    private bool _sync = true, _busy, _closed, _syncOutline, _userTextEdited, _settingOcrText, _userInkEdited;
    public PrototypeChange? Result { get; private set; }
    public PrototypeDialog(PrototypeInput input, bool replace) : this(input, replace, null) { }
    internal PrototypeDialog(PrototypeEdit edit) : this(edit.Input, true, edit) { }
    private PrototypeDialog(PrototypeInput input, bool replace, PrototypeEdit? edit)
    {
        _input = input; _replace = replace; _edit = edit;
        DialogUi.Configure(this, L.T(replace ? "Заменить текст" : "Очистить до фона"), 790, replace ? 740 : 650); MinWidth = 620; MinHeight = 410; MaxHeight = Math.Max(420, SystemParameters.WorkArea.Height - 48);
        var root = new Grid { Margin = new Thickness(16) }; root.RowDefinitions.Add(new RowDefinition()); root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Content = DialogUi.Container(root);
        var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition()); body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(265) }); root.Children.Add(body);
        var previewPanel = new DockPanel { Margin = new Thickness(0, 0, 16, 0) };
        _original.Content = L.T("Показать оригинал"); _original.Margin = new Thickness(0, 0, 0, 8); DockPanel.SetDock(_original, Dock.Top); previewPanel.Children.Add(_original);
        _previewBacking.Child = _preview; _previewBacking.SetResourceReference(Border.BackgroundProperty, "TransparencyGridBrush");
        var previewFrame = new Border { Child = new Viewbox { Child = _previewBacking, Stretch = Stretch.Uniform, Margin = new Thickness(12) }, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1) }; previewFrame.SetResourceReference(Border.BackgroundProperty, "WorkspaceBrush"); previewFrame.SetResourceReference(Border.BorderBrushProperty, "BorderBrush"); previewPanel.Children.Add(previewFrame); body.Children.Add(previewPanel);
        var options = new StackPanel(); var scroll = new ScrollViewer { Content = options, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled }; Grid.SetColumn(scroll, 1); body.Children.Add(scroll);
        _status.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); options.Children.Add(_status);
        options.Children.Add(ColorButton(_backgroundSwatch, L.T("Цвет фона"), ColorPart.Background));
        _backgroundHint.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); options.Children.Add(_backgroundHint);
        var estimate = PrototypeService.EstimateBackground(input.Image, input.Area);
        _sourceBackground = estimate.Color;
        _background = edit?.Background ?? _sourceBackground;
        _inkBounds = new Rect(0, 0, input.Area.Width, Math.Min(30, input.Area.Height));
        if (replace)
        {
            options.Children.Add(DialogUi.Label(L.T("Новый текст"))); options.Children.Add(_text);
            options.Children.Add(DialogUi.Label(L.T("Похожие шрифты"))); options.Children.Add(_matches);
            options.Children.Add(DialogUi.Label(L.T("Шрифт"))); _family.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(x => x).ToArray(); _family.Text = "Segoe UI"; options.Children.Add(_family);
            var sizes = new Grid { Margin = new Thickness(0, 5, 0, 5) }; sizes.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); sizes.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); sizes.Children.Add(_size);
            var fit = DialogUi.Button(L.T("Уместить"), FitText); fit.Name = "PrototypeFitButton"; fit.MinWidth = 0; fit.MinHeight = 30; fit.Padding = new Thickness(8, 5, 8, 5); fit.Margin = new Thickness(0); Grid.SetColumn(fit, 1); sizes.Children.Add(fit); options.Children.Add(sizes);
            var styles = new WrapPanel { Orientation = Orientation.Horizontal }; _bold.Content = L.T("Жирный"); _italic.Content = L.T("Курсив"); _bold.Margin = new Thickness(0, 0, 12, 0); _outline.Content = L.T("Обводка"); styles.Children.Add(_bold); styles.Children.Add(_italic); styles.Children.Add(_outline); options.Children.Add(styles);
            options.Children.Add(ColorButton(_inkSwatch, L.T("Цвет текста"), ColorPart.Ink));
            _outlineOptions.Children.Add(ColorButton(_outlineSwatch, L.T("Цвет обводки"), ColorPart.Outline));
            _outlineOptions.Children.Add(DialogUi.Label(L.T("Толщина обводки, px")));
            var outlineWidth = new Grid { Margin = new Thickness(0, 0, 0, 6) }; outlineWidth.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); outlineWidth.ColumnDefinitions.Add(new ColumnDefinition()); outlineWidth.Children.Add(_outlineSize); Grid.SetColumn(_outlineSlider, 1); outlineWidth.Children.Add(_outlineSlider); _outlineOptions.Children.Add(outlineWidth); options.Children.Add(_outlineOptions);
            _outlineSize.ToolTip = _outlineSlider.ToolTip = L.T("Толщина обводки: от 0,25 до 12 px");
            _soften.Content = L.T("Смягчить текст"); _soften.IsChecked = edit == null; _soften.Margin = new Thickness(0, 8, 0, 0); options.Children.Add(_soften);
            _softnessLabel.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush"); options.Children.Add(_softnessLabel); options.Children.Add(_softness);
            _softness.ToolTip = L.T("Размывает только новую надпись. Значение в пикселях исходного снимка.");
        }
        if (edit != null)
        {
            var saved = edit.Text;
            _text.Text = saved.Text;
            _family.Text = saved.FontFamily;
            _size.Text = saved.FontSize.ToString("R", CultureInfo.InvariantCulture);
            _bold.IsChecked = saved.Bold;
            _italic.IsChecked = saved.Italic;
            _ink = Colour(saved.Color);
            _outline.IsChecked = saved.TextOutline;
            _outlineColor = Colour(saved.TextOutlineColor);
            double width = saved.TextOutlineWidth > 0 ? Math.Clamp(saved.TextOutlineWidth, .25, 12) : 1;
            _outlineSize.Text = width.ToString("R", CultureInfo.InvariantCulture);
            _outlineSlider.Value = width;
            _soften.IsChecked = saved.TextBlurRadius > 0;
            if (saved.TextBlurRadius > 0) _softness.Value = saved.TextBlurRadius;
        }
        if (estimate.Uniformity < .8) options.Children.Add(DialogUi.Label(L.T("Фон неоднородный. Проверьте заплатку в предпросмотре или выберите цвет вручную.")));
        options.Children.Add(DialogUi.Label(L.T("Исходник остаётся под заплаткой. Применение отменяется одним Ctrl+Z.")));
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) }; Grid.SetRow(footer, 1); root.Children.Add(footer);
        var cancel = DialogUi.Button(L.T("Отмена"), () => DialogResult = false); cancel.IsCancel = true; footer.Children.Add(cancel);
        _apply = DialogUi.Button(L.T("Применить"), Apply, true); _apply.Name = "PrototypeApplyButton"; _apply.IsDefault = true; footer.Children.Add(_apply);
        _text.TextChanged += (_, _) => { if (!_settingOcrText) _userTextEdited = true; Refresh(); }; _size.TextChanged += (_, _) => Refresh(); _family.SelectionChanged += (_, _) => Refresh(); _family.LostKeyboardFocus += (_, _) => Refresh();
        _bold.Checked += (_, _) => Refresh(); _bold.Unchecked += (_, _) => Refresh(); _italic.Checked += (_, _) => Refresh(); _italic.Unchecked += (_, _) => Refresh();
        _outline.Checked += (_, _) => Refresh(); _outline.Unchecked += (_, _) => Refresh();
        _outlineSize.TextChanged += (_, _) =>
        {
            if (_syncOutline) return;
            if (OutlineSize(out double width)) { _syncOutline = true; _outlineSlider.Value = width; _syncOutline = false; }
            Refresh();
        };
        _outlineSlider.ValueChanged += (_, _) => { if (_syncOutline) return; _syncOutline = true; _outlineSize.Text = _outlineSlider.Value.ToString("0.##", CultureInfo.InvariantCulture); _syncOutline = false; Refresh(); };
        _original.Checked += (_, _) => Refresh(); _original.Unchecked += (_, _) => Refresh();
        _soften.Checked += (_, _) => Refresh(); _soften.Unchecked += (_, _) => Refresh(); _softness.ValueChanged += (_, _) => Refresh();
        _matches.SelectionChanged += (_, _) =>
        {
            if (_matches.SelectedItem is not FontSuggestion match) return; _sync = true;
            _family.Text = match.Family; _size.Text = match.Size.ToString("0.#", CultureInfo.InvariantCulture); _bold.IsChecked = match.Bold; _italic.IsChecked = match.Italic; _sync = false; Refresh();
        };
        _sync = false; _busy = replace && edit == null;
        _status.Text = replace ? L.T("Распознаю текст и подбираю похожие шрифты…") : L.T("Проверьте восстановленный фон перед применением."); Refresh();
        Loaded += async (_, _) => { if (replace) await AnalyzeAsync(); };
        Closing += (_, _) => { _closed = true; _cancel.Cancel(); };
    }
    private static Color Colour(string value) => (Color)ColorConverter.ConvertFromString(value);
    private Button ColorButton(Border swatch, string label, ColorPart part)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(swatch); row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = row, Margin = new Thickness(0, 7, 0, 5), Padding = new Thickness(8, 6, 8, 6) };
        button.Click += (_, _) =>
        {
            var picker = new ColorPickerDialog(part == ColorPart.Background ? _background : part == ColorPart.Outline ? _outlineColor : _ink) { Owner = this };
            if (picker.ShowDialog() != true) return;
            if (part == ColorPart.Background) _background = picker.SelectedColor;
            else if (part == ColorPart.Outline) _outlineColor = picker.SelectedColor;
            else { _ink = picker.SelectedColor; _userInkEdited = true; }
            Refresh();
        }; return button;
    }
    internal async Task AnalyzeAsync()
    {
        try
        {
            var cropped = new CroppedBitmap(_input.Image, _input.Area); cropped.Freeze();
            var ocr = await OcrService.RecognizeSelectionAsync(cropped, _cancel.Token); if (_closed) return;
            if (!ocr.Bounds.IsEmpty) _inkBounds = ocr.Bounds;
            var ink = PrototypeService.EstimateInk(cropped, ocr.Bounds, _sourceBackground, ocr.WordBounds);
            if (_edit == null && !_userInkEdited) _ink = ink;
            var families = (string[])_family.ItemsSource!;
            var (recognized, matches) = await FontMatchService.MatchSelectionAsync(cropped, ocr, _sourceBackground, ink, families, _cancel.Token);
            if (_closed) return;
            _reference = string.IsNullOrWhiteSpace(recognized) ? " " : recognized;
            if (_edit == null && !_userTextEdited) { _settingOcrText = true; try { _text.Text = recognized; } finally { _settingOcrText = false; } }
            _matches.ItemsSource = matches; if (_edit == null && matches.Count > 0) _matches.SelectedIndex = 0;
            _status.Text = string.IsNullOrWhiteSpace(recognized) ? L.T("Текст не найден. Введите надпись и выберите шрифт вручную.") : L.T("Это подбор похожего шрифта. При необходимости поправьте размер и начертание.");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!_closed) _status.Text = L.T("Автоматический подбор недоступен. Можно настроить текст вручную: ") + ex.Message; }
        finally { _busy = false; if (!_closed) Refresh(); }
    }
    private bool Size(out double size) => double.TryParse(_size.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out size) &&
        double.IsFinite(size) && size >= Math.Min(6, _edit?.Text.FontSize ?? 6) && size <= Math.Max(600, _edit?.Text.FontSize ?? 600);
    private bool OutlineSize(out double size) => double.TryParse(_outlineSize.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out size) && double.IsFinite(size) && size >= .25 && size <= 12;
    private Annotation? TextObject()
    {
        if (!_replace || string.IsNullOrWhiteSpace(_text.Text) || !Size(out double size)) return null;
        string family = string.IsNullOrWhiteSpace(_family.Text) ? "Segoe UI" : _family.Text;
        var text = _edit?.Text.Clone() ?? PrototypeService.TextAnnotation(_text.Text, _reference, _inkBounds,
            family, size, _bold.IsChecked == true, _italic.IsChecked == true, _ink);
        text.Text = _text.Text;
        text.FontFamily = family;
        text.FontSize = size;
        text.Bold = _bold.IsChecked == true;
        text.Italic = _italic.IsChecked == true;
        text.Color = _ink.ToString();
        text.TextOutline = _outline.IsChecked == true; text.TextOutlineColor = _outlineColor.ToString(); text.TextOutlineWidth = OutlineSize(out double width) ? width : 1;
        text.TextBlurRadius = _soften.IsChecked == true ? _softness.Value : 0; return text;
    }
    private void FitText()
    {
        if (!Size(out double size)) return;
        double width = PrototypeService.Measure(_text.Text, _family.Text, size, _bold.IsChecked == true, _italic.IsChecked == true).WidthIncludingTrailingWhitespace;
        _size.Text = Math.Clamp(size * _input.Area.Width / Math.Max(1, width), 6, 600).ToString("0.#", CultureInfo.InvariantCulture);
    }
    private void Refresh()
    {
        if (_sync || _closed) return;
        _outlineOptions.Visibility = _outline.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        _outlineSwatch.Background = new SolidColorBrush(_outlineColor);
        _softness.IsEnabled = _soften.IsChecked == true; _softnessLabel.Text = L.F("Размытие: {0} px", _softness.Value.ToString("0.#", L.Culture)); _softnessLabel.Opacity = _softness.IsEnabled ? 1 : .5;
        _backgroundSwatch.Background = new SolidColorBrush(_background); _inkSwatch.Background = new SolidColorBrush(_ink);
        _apply.IsEnabled = !_busy && (!_replace || !string.IsNullOrWhiteSpace(_text.Text) && Size(out _) && (_outline.IsChecked != true || OutlineSize(out _)));
        _backgroundHint.Visibility = _background.A < 255 ? Visibility.Visible : Visibility.Collapsed;
        _backgroundHint.Text = L.T(_background.A == 0 ? "Прозрачность сохранится. Старый текст внутри выделения будет убран." : "Непрозрачность фона сохранится. Старый текст внутри выделения будет убран.");
        try
        {
            var image = _original.IsChecked == true ? _input.Image :
                _edit?.Preview(BuildChange()) ?? PrototypeService.Preview(_input, _background, TextObject());
            _preview.Source = image; _previewBacking.Width = image.PixelWidth; _previewBacking.Height = image.PixelHeight;
        }
        catch (Exception ex) { _status.Text = ex.Message; _apply.IsEnabled = false; }
    }
    private void Apply()
    {
        if (!_apply.IsEnabled) return;
        Result = BuildChange(); DialogResult = true;
    }
    internal PrototypeChange BuildChange()
    {
        var text = TextObject();
        if (_edit == null) return PrototypeService.Change(_input, _background, text);
        if (_background == _edit.Background) return new PrototypeChange(_input.DocumentArea, _edit.Patch, text);
        if (_changedPatch == null || _patchColor != _background)
        {
            _changedPatch = PrototypeService.BackgroundPatch(_edit.Patch.PixelWidth, _edit.Patch.PixelHeight, _background);
            _patchColor = _background;
        }
        return new PrototypeChange(_input.DocumentArea, _changedPatch, text);
    }
}
