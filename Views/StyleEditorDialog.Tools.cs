using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed partial class StyleEditorDialog
{
    private readonly DrawingDefaults _toolSettings;
    private EditorTool _editingTool = EditorTool.Text;
    private readonly ComboBox _toolPicker = new() { Name = "StyleToolInput", SelectedValuePath = "Tool", DisplayMemberPath = "Name" };
    private readonly CheckBox _sharedColors = new() { Name = "StyleSharedColorsInput", Margin = new Thickness(0, 8, 0, 2) };
    private enum StyleColor { Ink, Fill, Outline, Connector }
    private readonly Dictionary<StyleColor, (Button Button, TextBlock Label, Border Swatch, Func<string> Get)> _colorButtons = new();
    private readonly List<FrameworkElement> _fontControls = new();
    private WrapPanel _colorsPanel = null!;
    private Grid _effectRow = null!;
    private readonly TextBlock _effectCaption = MetricLabel("");
    private readonly Slider _effectSlider = MetricSlider(0, 200, 1);
    private readonly TextBox _effectValue = Number("StyleEffectInput");
    private readonly ShadowEditor _shadow = new() { Name = "StyleShadowOptions", Margin = new Thickness(0, 8, 0, 0) };
    private sealed record ToolChoice(EditorTool Tool, string Name) { public override string ToString() => Name; }
    private void InitializeToolEditor(Panel body)
    {
        _sharedColors.Content = L.T("Общие цвета инструментов"); _sharedColors.ToolTip = L.T("Общие цвет и заливка для новых объектов. Индивидуальные цвета сохраняются отдельно."); _sharedColors.IsChecked = _toolSettings.SharedColors;
        body.Children.Add(_sharedColors);
        _toolPicker.ItemsSource = DrawingDefaults.EditableTools.Select(t => new ToolChoice(t, ToolName(t))).ToArray(); _toolPicker.SelectedValue = _editingTool;
        _toolPicker.ToolTip = L.T("Параметры каждого инструмента сохраняются отдельно. Общие цвета объединяют только цвет и заливку.");
        _toolPicker.SelectionChanged += (_, _) =>
        {
            if (_initializing || _toolPicker.SelectedValue is not EditorTool tool || tool == _editingTool) return;
            if (!CaptureEditingTool(out string? error))
            { ShowError(error); _initializing = true; _toolPicker.SelectedValue = _editingTool; _initializing = false; return; }
            _editingTool = tool; LoadEditingTool(); Refresh();
        };
        _sharedColors.Checked += (_, _) => ChangeSharedColors(); _sharedColors.Unchecked += (_, _) => ChangeSharedColors();
    }
    private void InitializeToolEffectEditor(Panel body)
    {
        _fontControls.AddRange(body.Children.OfType<FrameworkElement>().Where(c => c != _colorsPanel && c != _flags));
        _strokeRow = NumberRow(MetricLabel(L.T("Толщина, px")), _thickness, MetricSlider(1, 80, .5));
        _bendRow = NumberRow(MetricLabel(L.T("Изгиб")), _bend, MetricSlider(-1, 1, .02));
        _effectRow = NumberRow(_effectCaption, _effectValue, _effectSlider);
        body.Children.Add(_strokeRow); body.Children.Add(_bendRow); body.Children.Add(_effectRow);
        _effectValue.TextChanged += (_, _) => Refresh();
    }
    private void ChangeSharedColors()
    {
        if (_initializing) return;
        if (!CaptureEditingTool(out string? error))
        { ShowError(error); _initializing = true; _sharedColors.IsChecked = _toolSettings.SharedColors; _initializing = false; return; }
        bool enabled = _sharedColors.IsChecked == true;
        if (enabled && !_toolSettings.SharedColors)
        { _toolSettings.CommonColor = _color; _toolSettings.CommonFill = _fill; _toolSettings.CommonConnectorColor = _connectorColor; }
        _toolSettings.SharedColors = enabled; LoadEditingTool(); Refresh();
    }
    private void LoadEditingTool()
    {
        bool wasInitializing = _initializing; _initializing = true;
        try
        {
            var value = _toolSettings.For(_editingTool);
            _color = value.Color; _fill = value.Fill; _connectorColor = value.ConnectorColor ?? _toolSettings.For(EditorTool.ProcessConnector).Color; _outlineColor = value.OutlineColor;
            _font.Text = value.FontFamily; _size.Text = Format(value.FontSize); _bold.IsChecked = value.Bold; _italic.IsChecked = value.Italic;
            _outline.IsChecked = _editingTool switch
            {
                EditorTool.Highlight => value.HighlightOutline,
                EditorTool.Step => value.StepOutlineEnabled == true,
                _ => value.Outline
            };
            _autoFit.IsChecked = value.AutoFitText;
            _shadow.Settings = value.Shadow;
            _shadow.Visibility = ShadowSettings.Supports(_editingTool) ? Visibility.Visible : Visibility.Collapsed;
            _outlineWidth.Text = Format(value.OutlineWidth > 0 ? value.OutlineWidth : 1); _softness.Text = Format(value.TextBlurRadius);
            bool textTool = UsesFont(_editingTool);
            foreach (var control in _fontControls) control.Visibility = textTool ? Visibility.Visible : Visibility.Collapsed;
            _strokeRow.Visibility = ToolStyleDefaults.StrokeTools.Contains(_editingTool) ? Visibility.Visible : Visibility.Collapsed;
            _thickness.Text = Format(value.Thickness);
            _bendRow.Visibility = _editingTool == EditorTool.Arrow ? Visibility.Visible : Visibility.Collapsed;
            _bend.Text = Format(value.ArrowCurve ?? 0);
            _effectRow.Visibility = _editingTool is EditorTool.Pixelate or EditorTool.Blur or EditorTool.Magnify or EditorTool.Arrow ? Visibility.Visible : Visibility.Collapsed;
            var (minimum, maximum, step) = _editingTool switch { EditorTool.Pixelate => (2, 200, 1d), EditorTool.Blur => (1, 100, 1d), EditorTool.Magnify => (1, 8, .1), _ => (0, 100, 1d) };
            _effectSlider.Minimum = minimum; _effectSlider.Maximum = maximum; _effectSlider.TickFrequency = step;
            _effectSlider.SmallChange = step; _effectSlider.LargeChange = 10 * step;
            _effectCaption.Text = _editingTool switch { EditorTool.Pixelate => L.T("Размер блока"), EditorTool.Blur => L.T("Радиус размытия"), EditorTool.Magnify => L.T("Масштаб лупы"), _ => L.T("Скругление") + ", %" };
            _effectValue.Text = Format(_editingTool switch { EditorTool.Pixelate => value.PixelSize, EditorTool.Blur => value.BlurRadius, EditorTool.Magnify => value.Magnification, _ => value.ArrowRoundness * 100 });
        }
        finally { _initializing = wasInitializing; }
    }
    private static bool UsesFont(EditorTool tool) => tool is EditorTool.Text or EditorTool.ProcessBlock or EditorTool.Step;
    private static bool SupportsOutline(EditorTool tool) => UsesFont(tool) || tool == EditorTool.Highlight;

    private void UpdateStyleControls()
    {
        bool text = UsesFont(_editingTool);
        bool supportsOutline = SupportsOutline(_editingTool);
        bool outline = supportsOutline && _outline.IsChecked == true;
        _flags.Visibility = supportsOutline ? Visibility.Visible : Visibility.Collapsed;
        _autoFit.Visibility = _editingTool == EditorTool.ProcessBlock ? Visibility.Visible : Visibility.Collapsed;
        _bold.Visibility = _italic.Visibility = text && _editingTool != EditorTool.Step ? Visibility.Visible : Visibility.Collapsed;
        _sizeRow.Visibility = text && _autoFit.IsChecked != true ? Visibility.Visible : Visibility.Collapsed;
        _softnessRow.Visibility = _editingTool is EditorTool.Text or EditorTool.ProcessBlock ? Visibility.Visible : Visibility.Collapsed;
        _outlineRow.Visibility = outline ? Visibility.Visible : Visibility.Collapsed;
        _transparentFill.Visibility = _editingTool == EditorTool.Text ? Visibility.Visible : Visibility.Collapsed;
        _transparentFill.IsEnabled = !ColorPickerDialog.TryParseHex(_fill, out var fill) || fill.A != 0;

        SetColour(StyleColor.Ink, _editingTool is not (EditorTool.Blur or EditorTool.Pixelate), _editingTool switch
        {
            EditorTool.Step => L.T("Цвет номера"),
            EditorTool.Text or EditorTool.ProcessBlock => L.T("Цвет текста"),
            EditorTool.Arrow or EditorTool.ProcessConnector => L.T("Цвет стрелок"),
            _ => L.Key("X072")
        });
        SetColour(StyleColor.Fill, _editingTool is EditorTool.Text or EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.ProcessBlock or EditorTool.Step,
            _editingTool == EditorTool.Step ? L.T("Цвет круга") : L.Key("X075"));
        SetColour(StyleColor.Outline, outline, L.Key("N150"));
        SetColour(StyleColor.Connector, _editingTool == EditorTool.ProcessBlock, L.T("Цвет стрелок"));
    }

    private void SetColour(StyleColor role, bool visible, string label)
    {
        var (button, caption, swatch, get) = _colorButtons[role];
        button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        caption.Text = label;
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        swatch.Background = ColorBrush(get());
    }

    private bool CaptureEditingTool(out string? error)
    {
        string? invalid = null;
        var value = _toolSettings.For(_editingTool, false);
        void Read(TextBox input, double min, double max, Action<double> write)
        {
            if (Parse(input, min, max, out double number)) write(number);
            else invalid ??= L.F("Допустимое значение: {0}–{1}", min, max);
        }

        if (_strokeRow.Visibility == Visibility.Visible) Read(_thickness, 1, 80, number => value.Thickness = number);
        switch (_editingTool)
        {
            case EditorTool.Arrow:
                Read(_bend, -1, 1, number => value.ArrowCurve = number);
                Read(_effectValue, 0, 100, number => value.ArrowRoundness = number / 100);
                break;
            case EditorTool.Pixelate: Read(_effectValue, 2, 200, number => value.PixelSize = number); break;
            case EditorTool.Blur: Read(_effectValue, 1, 100, number => value.BlurRadius = number); break;
            case EditorTool.Magnify: Read(_effectValue, 1, 8, number => value.Magnification = number); break;
        }

        if (_toolSettings.SharedColors)
        {
            if (_editingTool == EditorTool.ProcessConnector) _toolSettings.CommonConnectorColor = _color; else _toolSettings.CommonColor = _color;
            _toolSettings.CommonFill = _fill;
            if (_editingTool == EditorTool.ProcessBlock) _toolSettings.CommonConnectorColor = _connectorColor;
        }
        else
        {
            value.Color = _color; value.Fill = _fill;
            if (_editingTool == EditorTool.ProcessBlock) { value.ConnectorColor = _connectorColor; _toolSettings.Tools[EditorTool.ProcessConnector].Color = _connectorColor; }
            if (_editingTool == EditorTool.ProcessConnector) _toolSettings.Tools[EditorTool.ProcessBlock].ConnectorColor = _color;
        }

        if (UsesFont(_editingTool))
        {
            value.FontFamily = string.IsNullOrWhiteSpace(_font.Text) ? "Segoe UI" : _font.Text.Trim();
            value.AutoFitText = _editingTool == EditorTool.ProcessBlock && _autoFit.IsChecked == true;
            if (!value.AutoFitText) Read(_size, 6, 600, number => value.FontSize = number);
            if (_editingTool != EditorTool.Step)
            {
                bool bold = _bold.IsChecked == true;
                if (bold != value.Bold) value.FontWeightOverride = null;
                value.Bold = bold;
                value.Italic = _italic.IsChecked == true;
                Read(_softness, 0, 4, number => value.TextBlurRadius = number);
            }
        }
        if (SupportsOutline(_editingTool))
        {
            bool outlined = _outline.IsChecked == true;
            if (outlined)
            {
                Read(_outlineWidth, .25, 12, number => value.OutlineWidth = number);
                value.OutlineColor = _outlineColor;
            }
            if (_editingTool == EditorTool.Highlight) value.HighlightOutline = outlined;
            else if (_editingTool == EditorTool.Step)
            {
                if (outlined != (value.StepOutlineEnabled == true))
                {
                    value.StepOutlineEnabled = outlined;
                    value.Outline = outlined;
                }
            }
            else value.Outline = outlined;
        }
        if (ShadowSettings.Supports(_editingTool)) value.Shadow = _shadow.Settings;
        _toolSettings.Tools[_editingTool] = value;
        error = invalid;
        return error == null;
    }
}
