using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed partial class StyleEditorDialog : Window
{
    private readonly Guid? _id;
    private readonly TextBox _name = new() { Name = "StyleNameInput" }, _size = Number("StyleFontSizeInput"), _outlineWidth = Number("StyleOutlineWidthInput"), _softness = Number("StyleSoftnessInput");
    private readonly ComboBox _font = new() { Name = "StyleFontInput", IsEditable = true };
    private readonly CheckBox _bold = new(), _italic = new(), _outline = new();
    private readonly Dictionary<EditorTool, TextBox> _widths = new();
    private readonly Image _preview = new() { Name = "StylePreview", Stretch = Stretch.Uniform, Height = 108 };
    private readonly TextBlock _error = new() { Name = "StyleValidationText", TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _save;
    private string _color, _fill, _outlineColor, _connectorColor;
    private bool _initializing = true;
    public SavedTextStyle? SavedStyle { get; private set; }
    public SavedTextStyle? DeletedStyle { get; private set; }
    private static TextBox Number(string name) => new() { Name = name, Width = 84, MinHeight = 32, Padding = new Thickness(8, 5, 8, 5), VerticalContentAlignment = VerticalAlignment.Center };
    public StyleEditorDialog(SavedTextStyle style, bool createNew)
    {
        _id = createNew ? null : style.Id; var draft = TextStyleService.Copy(style); _toolSettings = TextStyleService.SettingsFor(style); draft.ToolThickness = ToolStyleDefaults.StrokeTools.ToDictionary(t => t, t => _toolSettings.For(t, false).Thickness); _color = draft.Color; _fill = draft.Fill; _outlineColor = draft.OutlineColor; _connectorColor = draft.ConnectorColor ?? draft.Color;
        DialogUi.Configure(this, L.T("Карточка стиля"), 670, 690); MinWidth = 540; MinHeight = 400; MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 40);
        var layout = new Grid { Margin = new Thickness(18) }; layout.RowDefinitions.Add(new RowDefinition()); layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); Content = DialogUi.Container(layout);
        var body = new StackPanel { Margin = new Thickness(0, 0, 9, 0) }; layout.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        body.Children.Add(DialogUi.Label(L.T("Название стиля"))); _name.Text = draft.Name; body.Children.Add(_name);
        InitializeToolEditor(body);
        body.Children.Add(DialogUi.Label(L.T("Предпросмотр"))); var previewBorder = new Border { Child = _preview, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 10) }; previewBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush"); body.Children.Add(previewBorder);
        var tabs = new TabControl(); body.Children.Add(tabs); var text = new StackPanel { Margin = new Thickness(10) }; var lines = new Grid { Margin = new Thickness(10) }; tabs.Items.Add(new TabItem { Header = L.T("Оформление"), Content = text }); tabs.Items.Add(new TabItem { Header = L.T("Толщина"), Content = lines });
        text.Children.Add(DialogUi.Label(L.T("Шрифт"))); _font.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(f => f).ToArray(); _font.Text = draft.FontFamily; text.Children.Add(_font);
        var metrics = new Grid(); metrics.ColumnDefinitions.Add(new ColumnDefinition()); metrics.ColumnDefinitions.Add(new ColumnDefinition()); text.Children.Add(metrics);
        var size = new StackPanel(); size.Children.Add(DialogUi.Label(L.T("Размер шрифта, px"))); _size.Text = Format(draft.FontSize); _size.HorizontalAlignment = HorizontalAlignment.Left; size.Children.Add(_size); metrics.Children.Add(size);
        var softness = new StackPanel(); softness.Children.Add(DialogUi.Label(L.T("Мягкость текста, px"))); _softness.Text = Format(draft.TextBlurRadius); _softness.HorizontalAlignment = HorizontalAlignment.Left; softness.Children.Add(_softness); Grid.SetColumn(softness, 1); metrics.Children.Add(softness);
        var flags = new WrapPanel { Margin = new Thickness(0, 9, 0, 3) }; _bold.Content = L.T("Жирный"); _italic.Content = L.T("Курсив"); _outline.Content = L.T("Обводка"); _bold.IsChecked = draft.Bold; _italic.IsChecked = draft.Italic; _outline.IsChecked = draft.Outline;
        foreach (var flag in new[] { _bold, _italic, _outline }) { flag.Margin = new Thickness(0, 0, 14, 0); flags.Children.Add(flag); flag.Checked += (_, _) => Refresh(); flag.Unchecked += (_, _) => Refresh(); } text.Children.Add(flags);
        var colors = new WrapPanel(); _colorsPanel = colors; colors.Children.Add(ColorButton(L.T("Цвет текста и линий"), () => _color, value => _color = value)); colors.Children.Add(ColorButton(L.T("Цвет заливки"), () => _fill, value => _fill = value)); colors.Children.Add(ColorButton(L.T("Цвет обводки"), () => _outlineColor, value => _outlineColor = value)); colors.Children.Add(ColorButton(L.T("Цвет стрелок"), () => _connectorColor, value => _connectorColor = value)); text.Children.Add(colors);
        var outline = new DockPanel(); var label = DialogUi.Label(L.T("Толщина обводки, px")); label.VerticalAlignment = VerticalAlignment.Center; label.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(label, Dock.Left); outline.Children.Add(label); _outlineWidth.Text = Format(draft.OutlineWidth > 0 ? draft.OutlineWidth : Math.Clamp(draft.FontSize / 16, 1.5, 12)); _outlineWidth.HorizontalAlignment = HorizontalAlignment.Left; outline.Children.Add(_outlineWidth); text.Children.Add(outline);
        lines.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) }); lines.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(96) }); lines.ColumnDefinitions.Add(new ColumnDefinition());
        int row = 0; foreach (var tool in ToolStyleDefaults.StrokeTools)
        {
            lines.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var caption = new TextBlock { Text = ToolName(tool), VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 8, 0) }; Grid.SetRow(caption, row); lines.Children.Add(caption);
            var input = Number("StyleWidth" + tool); input.Text = Format(draft.ToolThickness[tool]); input.Margin = new Thickness(0, 4, 8, 4); _widths[tool] = input; Grid.SetColumn(input, 1); Grid.SetRow(input, row); lines.Children.Add(input);
            var slider = new Slider { Minimum = 1, Maximum = 80, Value = draft.ToolThickness[tool], TickFrequency = .5, IsSnapToTickEnabled = true, VerticalAlignment = VerticalAlignment.Center, ToolTip = L.T("Толщина, px") }; Grid.SetColumn(slider, 2); Grid.SetRow(slider, row++); lines.Children.Add(slider);
            bool syncing = false; input.TextChanged += (_, _) => { if (!syncing && Parse(input, 1, 80, out double width)) { syncing = true; slider.Value = width; syncing = false; } Refresh(); };
            slider.ValueChanged += (_, _) => { if (syncing) return; syncing = true; input.Text = Format(slider.Value); syncing = false; Refresh(); };
        }
        InitializeToolEffectEditor(text);
        body.Children.Add(new TextBlock { Text = L.T("Правка стиля не меняет уже нарисованные объекты. Примените стиль к выделению, чтобы обновить его оформление."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        _error.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush"); Grid.SetRow(_error, 1); layout.Children.Add(_error);
        var footerRow = new Grid { Margin = new Thickness(0, 12, 0, 0) }; footerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); footerRow.ColumnDefinitions.Add(new ColumnDefinition()); footerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Grid.SetRow(footerRow, 2); layout.Children.Add(footerRow);
        var delete = DialogUi.Button(L.T("Удалить стиль"), () => { if (TryDelete()) DialogResult = true; }); delete.Name = "StyleDeleteButton"; delete.Style = (Style)Application.Current.FindResource("DangerButton"); delete.Visibility = createNew ? Visibility.Collapsed : Visibility.Visible; delete.ToolTip = L.T("Удалить сохранённый стиль. Объекты на снимках останутся без изменений."); footerRow.Children.Add(delete);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; Grid.SetColumn(footer, 2); footerRow.Children.Add(footer);
        var cancel = DialogUi.Button(L.T("Отмена"), () => DialogResult = false); cancel.IsCancel = true; footer.Children.Add(cancel);
        _save = DialogUi.Button(L.T("Сохранить"), () => { if (TrySave()) DialogResult = true; }, true); _save.Name = "StyleSaveButton"; _save.IsDefault = true; footer.Children.Add(_save);
        foreach (var input in new[] { _name, _size, _outlineWidth, _softness }) input.TextChanged += (_, _) => Refresh(); _font.SelectionChanged += (_, _) => Refresh(); _font.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Refresh()));
        LoadEditingTool(); _initializing = false; Refresh(); Loaded += (_, _) => _name.Focus();
    }
    private static string ToolName(EditorTool tool) => L.T(tool switch { EditorTool.Arrow => "Стрелка", EditorTool.Line => "Линия", EditorTool.Rectangle => "Прямоугольник", EditorTool.Ellipse => "Эллипс", EditorTool.Pen => "Перо", EditorTool.ProcessBlock => "Блок процесса", EditorTool.ProcessConnector => "Связь блоков", EditorTool.Magnify => "Лупа", EditorTool.Text => "Текст", EditorTool.Highlight => "Маркер", EditorTool.Step => "Номера шагов", EditorTool.Blur => "Размытие", EditorTool.Pixelate => "Пикселизация", _ => "Затемнение" });
    private Button ColorButton(string caption, Func<string> get, Action<string> set)
    {
        var swatch = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, Margin = new Thickness(0, 0, 7, 0), Background = ColorBrush(get()) }; var content = new StackPanel { Orientation = Orientation.Horizontal }; content.Children.Add(swatch); content.Children.Add(new TextBlock { Text = caption, VerticalAlignment = VerticalAlignment.Center });
        _colorIndicators.Add((swatch, get));
        var button = new Button { Content = content, Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 3, 7, 8) }; _colorButtons.Add((button, caption)); button.Click += (_, _) => { ColorPickerDialog.TryParseHex(get(), out var color); var picker = new ColorPickerDialog(color) { Owner = this }; if (picker.ShowDialog() == true) { set(picker.SelectedColor.ToString()); swatch.Background = ColorBrush(get()); Refresh(); } }; return button;
    }
    private static Brush ColorBrush(string value) => ColorPickerDialog.TryParseHex(value, out var color) ? new SolidColorBrush(color) : Brushes.Transparent;
    private static string Format(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    private static bool Parse(TextBox input, double min, double max, out double value) => double.TryParse(input.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value) && value >= min && value <= max;
    private SavedTextStyle? ReadDraft(out string? error)
    {
        error = TextStyleService.ValidateName(_name.Text, _id); if (error != null) return null;
        if (!CaptureEditingTool(out error)) return null;
        var appearance = new Annotation { Tool = EditorTool.Text }; _toolSettings.For(EditorTool.Text).Apply(appearance);
        var result = TextStyleService.Draft(_name.Text, appearance, _widths.ToDictionary(p => p.Key, p => { Parse(p.Value, 1, 80, out double value); return value; }));
        result.Id = _id ?? Guid.NewGuid(); result.ToolSettings = _toolSettings.Clone(); return result;
    }
    private void ShowError(string? error) { _error.Text = error ?? ""; _error.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible; _save.IsEnabled = error == null; }
    private void Refresh()
    {
        if (_initializing) return; foreach (var item in _colorIndicators) item.Swatch.Background = ColorBrush(item.Get()); var draft = ReadDraft(out string? error); ShowError(error); if (draft == null) return;
        RefreshToolPreview(draft);
    }
    internal bool TrySave()
    {
        var draft = ReadDraft(out string? error); ShowError(error); if (draft == null) return false;
        try { SavedStyle = TextStyleService.SaveEdited(_id, draft, true); return true; }
        catch (Exception ex) { ShowError(ex.Message); return false; }
    }
    internal bool TryDelete()
    {
        if (!_id.HasValue) return false;
        try { DeletedStyle = TextStyleService.Delete(_id.Value); SavedStyle = null; return true; }
        catch (Exception ex) { ShowError(ex.Message); return false; }
    }
}
