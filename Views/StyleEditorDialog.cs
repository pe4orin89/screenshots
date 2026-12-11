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
    private readonly CheckBox _bold = new(), _italic = new(), _outline = new() { Name = "StyleOutlineToggle" }, _autoFit = new();
    private readonly WrapPanel _flags = new() { Margin = new Thickness(0, 9, 0, 3) };
    private readonly TextBox _thickness = Number("StyleThicknessInput"), _bend = Number("StyleArrowBendInput");
    private readonly Button _transparentFill = new() { Content = L.Key("N149"), Margin = new Thickness(0, 3, 7, 8), MinHeight = 32 };
    private Grid _sizeRow = null!, _softnessRow = null!, _outlineRow = null!, _strokeRow = null!, _bendRow = null!;
    private readonly Image _preview = new() { Name = "StylePreview", Stretch = Stretch.Uniform, Height = 136 };
    private readonly TextBlock _error = new() { Name = "StyleValidationText", TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed, Margin = new Thickness(0, 8, 0, 0) };
    private readonly Button _save;
    private string _color, _fill, _outlineColor, _connectorColor;
    private bool _initializing = true;
    public SavedTextStyle? SavedStyle { get; private set; }
    public SavedTextStyle? DeletedStyle { get; private set; }
    private static TextBox Number(string name) => new() { Name = name, Width = 84, MinHeight = 32, Padding = new Thickness(8, 5, 8, 5), VerticalContentAlignment = VerticalAlignment.Center };
    public StyleEditorDialog(SavedTextStyle style, bool createNew)
    {
        _id = createNew ? null : style.Id; var draft = TextStyleService.Copy(style); _toolSettings = TextStyleService.SettingsFor(style); _color = draft.Color; _fill = draft.Fill; _outlineColor = draft.OutlineColor; _connectorColor = draft.ConnectorColor ?? draft.Color;
        DialogUi.Configure(this, L.T("Карточка стиля"), 670, 690); MinWidth = 540; MinHeight = 400; MaxHeight = Math.Max(400, SystemParameters.WorkArea.Height - 40);
        var layout = new Grid { Margin = new Thickness(16) };
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition());
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Content = DialogUi.Container(layout);
        var fields = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        fields.ColumnDefinitions.Add(new ColumnDefinition());
        fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var nameLabel = DialogUi.Label(L.T("Название стиля"));
        var toolLabel = DialogUi.Label(L.T("Инструмент"));
        Grid.SetColumn(toolLabel, 2);
        fields.Children.Add(nameLabel); fields.Children.Add(toolLabel);
        _name.Text = draft.Name;
        _name.VerticalContentAlignment = _toolPicker.VerticalContentAlignment = VerticalAlignment.Center;
        _name.Height = _toolPicker.Height = 28;
        _toolPicker.MinHeight = 0;
        _name.Padding = new Thickness(9, 3, 9, 3);
        _toolPicker.Margin = new Thickness(0);
        Grid.SetRow(_name, 1);
        Grid.SetRow(_toolPicker, 1); Grid.SetColumn(_toolPicker, 2);
        System.Windows.Automation.AutomationProperties.SetLabeledBy(_name, nameLabel);
        System.Windows.Automation.AutomationProperties.SetLabeledBy(_toolPicker, toolLabel);
        fields.Children.Add(_name); fields.Children.Add(_toolPicker);
        layout.Children.Add(fields);

        var previewBorder = new Border { Child = _preview, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), ClipToBounds = true, Margin = new Thickness(0, 0, 0, 8) };
        previewBorder.SetResourceReference(Border.BorderBrushProperty, "BorderBrush");
        Grid.SetRow(previewBorder, 1); layout.Children.Add(previewBorder);

        var body = new StackPanel { Margin = new Thickness(0, 0, 9, 0) };
        var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 2); layout.Children.Add(scroll);
        InitializeToolEditor(body);
        var text = new StackPanel { Margin = new Thickness(0, 2, 0, 0) };
        body.Children.Add(text);
        text.Children.Add(DialogUi.Label(L.T("Шрифт")));
        _font.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(f => f).ToArray();
        text.Children.Add(_font);
        _autoFit.Content = L.Key("N148"); text.Children.Add(_autoFit);
        _autoFit.Checked += (_, _) => Refresh(); _autoFit.Unchecked += (_, _) => Refresh();
        _sizeRow = NumberRow(MetricLabel(L.T("Размер шрифта, px")), _size, MetricSlider(6, 600, 1));
        text.Children.Add(_sizeRow);
        _softnessRow = NumberRow(MetricLabel(L.T("Мягкость текста, px")), _softness, MetricSlider(0, 4, .1));
        text.Children.Add(_softnessRow);
        _bold.Content = L.T("Жирный"); _italic.Content = L.T("Курсив"); _outline.Content = L.T("Обводка");
        foreach (var flag in new[] { _bold, _italic, _outline })
        { flag.Margin = new Thickness(0, 0, 14, 0); _flags.Children.Add(flag); flag.Checked += (_, _) => Refresh(); flag.Unchecked += (_, _) => Refresh(); }
        text.Children.Add(_flags);
        _outlineRow = NumberRow(MetricLabel(L.T("Толщина обводки, px")), _outlineWidth, MetricSlider(.25, 12, .25));
        text.Children.Add(_outlineRow);
        var colors = new WrapPanel();
        _colorsPanel = colors;
        colors.Children.Add(ColorButton(StyleColor.Ink, () => _color, value => _color = value));
        colors.Children.Add(ColorButton(StyleColor.Fill, () => _fill, value => _fill = value));
        _transparentFill.Click += (_, _) => { _fill = "#00000000"; Refresh(); };
        colors.Children.Add(_transparentFill);
        colors.Children.Add(ColorButton(StyleColor.Outline, () => _outlineColor, value => _outlineColor = value));
        colors.Children.Add(ColorButton(StyleColor.Connector, () => _connectorColor, value => _connectorColor = value));
        text.Children.Add(colors);
        InitializeToolEffectEditor(text);
        _shadow.ColorPicker.PickerOwner = this;
        _shadow.SettingsChanged += (_, _) => Refresh();
        body.Children.Add(_shadow);
        body.Children.Add(new TextBlock { Text = L.T("Правка стиля не меняет уже нарисованные объекты. Примените стиль к выделению, чтобы обновить его оформление."), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 0) });
        _error.SetResourceReference(TextBlock.ForegroundProperty, "WarningBrush"); Grid.SetRow(_error, 3); layout.Children.Add(_error);
        var footerRow = new Grid { Margin = new Thickness(0, 12, 0, 0) }; footerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); footerRow.ColumnDefinitions.Add(new ColumnDefinition()); footerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); Grid.SetRow(footerRow, 4); layout.Children.Add(footerRow);
        var delete = DialogUi.Button(L.T("Удалить стиль"), () => { if (TryDelete()) DialogResult = true; }); delete.Name = "StyleDeleteButton"; delete.Style = (Style)Application.Current.FindResource("DangerButton"); delete.Visibility = createNew ? Visibility.Collapsed : Visibility.Visible; delete.ToolTip = L.T("Удалить сохранённый стиль. Объекты на снимках останутся без изменений."); footerRow.Children.Add(delete);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; Grid.SetColumn(footer, 2); footerRow.Children.Add(footer);
        var cancel = DialogUi.Button(L.T("Отмена"), () => DialogResult = false); cancel.IsCancel = true; footer.Children.Add(cancel);
        _save = DialogUi.Button(L.T("Сохранить"), () => { if (TrySave()) DialogResult = true; }, true); _save.Name = "StyleSaveButton"; _save.IsDefault = true; footer.Children.Add(_save);
        foreach (var input in new[] { _name, _size, _outlineWidth, _softness, _thickness, _bend }) input.TextChanged += (_, _) => Refresh(); _font.SelectionChanged += (_, _) => Refresh(); _font.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => Refresh()));
        LoadEditingTool(); _initializing = false; Refresh(); Loaded += (_, _) => _name.Focus();
    }
    private static TextBlock MetricLabel(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    private static Slider MetricSlider(double min, double max, double step) => new()
    {
        Minimum = min, Maximum = max, TickFrequency = step, IsSnapToTickEnabled = true,
        SmallChange = step, LargeChange = 10 * step
    };
    private static Grid NumberRow(TextBlock label, TextBox input, Slider slider)
    {
        var row = new Grid { MinHeight = 38 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(152) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        input.Margin = new Thickness(10, 3, 0, 3);
        System.Windows.Automation.AutomationProperties.SetLabeledBy(input, label);
        System.Windows.Automation.AutomationProperties.SetLabeledBy(slider, label);
        Grid.SetColumn(slider, 1); Grid.SetColumn(input, 2);
        row.Children.Add(label); row.Children.Add(slider); row.Children.Add(input);
        bool syncing = false;
        input.TextChanged += (_, _) =>
        {
            if (syncing || !Parse(input, slider.Minimum, slider.Maximum, out double value)) return;
            syncing = true; slider.Value = value; syncing = false;
        };
        slider.ValueChanged += (_, _) =>
        {
            if (syncing) return;
            syncing = true; input.Text = Format(slider.Value); syncing = false;
        };
        return row;
    }

    private static string ToolName(EditorTool tool) => L.T(tool switch { EditorTool.Arrow => "Стрелка", EditorTool.Line => "Линия", EditorTool.Rectangle => "Прямоугольник", EditorTool.Ellipse => "Эллипс", EditorTool.Pen => "Перо", EditorTool.ProcessBlock => "Блок процесса", EditorTool.ProcessConnector => "Связь блоков", EditorTool.Magnify => "Лупа", EditorTool.Text => "Текст", EditorTool.Highlight => "Маркер", EditorTool.Step => "Номера шагов", EditorTool.Blur => "Размытие", EditorTool.Pixelate => "Пикселизация", _ => "Затемнение" });
    private Button ColorButton(StyleColor role, Func<string> get, Action<string> set)
    {
        var swatch = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(1), BorderBrush = Brushes.Gray, Margin = new Thickness(0, 0, 7, 0), Background = ColorBrush(get()) };
        var caption = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(swatch); content.Children.Add(caption);
        var button = new Button { Name = "Style" + role + "ColorButton", Content = content, Padding = new Thickness(9, 6, 9, 6), Margin = new Thickness(0, 3, 7, 8) };
        _colorButtons.Add(role, (button, caption, swatch, get));
        button.Click += (_, _) =>
        {
            ColorPickerDialog.TryParseHex(get(), out var color);
            var picker = new ColorPickerDialog(color) { Owner = this };
            if (picker.ShowDialog() == true) { set(picker.SelectedColor.ToString()); Refresh(); }
        };
        return button;
    }
    private static Brush ColorBrush(string value) => ColorPickerDialog.TryParseHex(value, out var color) ? new SolidColorBrush(color) : Brushes.Transparent;
    private static string Format(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
    private static bool Parse(TextBox input, double min, double max, out double value) => double.TryParse(input.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value) && value >= min && value <= max;
    private SavedTextStyle? ReadDraft(out string? error)
    {
        error = TextStyleService.ValidateName(_name.Text, _id); if (error != null) return null;
        if (!CaptureEditingTool(out error)) return null;
        var appearance = new Annotation { Tool = EditorTool.Text }; _toolSettings.For(EditorTool.Text).Apply(appearance);
        var result = TextStyleService.Draft(_name.Text, appearance, ToolStyleDefaults.StrokeTools.ToDictionary(tool => tool, tool => _toolSettings.For(tool, false).Thickness));
        result.Id = _id ?? Guid.NewGuid(); result.ToolSettings = _toolSettings.Clone(); return result;
    }
    private void ShowError(string? error) { _error.Text = error ?? ""; _error.Visibility = error == null ? Visibility.Collapsed : Visibility.Visible; _save.IsEnabled = error == null; }
    private void Refresh()
    {
        if (_initializing) return;
        UpdateStyleControls();
        CaptureEditingTool(out string? error);
        ShowError(error ?? TextStyleService.ValidateName(_name.Text, _id));
        RefreshToolPreview();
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
