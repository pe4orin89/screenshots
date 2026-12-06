using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed partial class StyleEditorDialog
{
    private readonly DrawingDefaults _toolSettings;
    private EditorTool _editingTool = EditorTool.Text;
    private readonly ComboBox _toolPicker = new() { Name = "StyleToolInput", SelectedValuePath = "Tool", DisplayMemberPath = "Name" };
    private readonly CheckBox _sharedColors = new() { Name = "StyleSharedColorsInput", Margin = new Thickness(0, 8, 0, 2) };
    private readonly List<(Border Swatch, Func<string> Get)> _colorIndicators = new();
    private readonly List<(Button Button, string Caption)> _colorButtons = new();
    private readonly List<FrameworkElement> _fontControls = new();
    private WrapPanel _colorsPanel = null!;
    private Grid _effectRow = null!;
    private readonly TextBlock _effectCaption = MetricLabel("");
    private readonly Slider _effectSlider = MetricSlider(0, 200, 1);
    private readonly TextBox _effectValue = Number("StyleEffectInput");
    private sealed record ToolChoice(EditorTool Tool, string Name) { public override string ToString() => Name; }
    private void InitializeToolEditor(Panel body)
    {
        _sharedColors.Content = L.T("Общие цвета инструментов"); _sharedColors.ToolTip = L.T("Общие цвет и заливка для новых объектов. Индивидуальные цвета сохраняются отдельно."); _sharedColors.IsChecked = _toolSettings.SharedColors;
        body.Children.Add(_sharedColors); body.Children.Add(DialogUi.Label(L.T("Инструмент")));
        _toolPicker.ItemsSource = DrawingDefaults.EditableTools.Select(t => new ToolChoice(t, ToolName(t))).ToArray(); _toolPicker.SelectedValue = _editingTool; body.Children.Add(_toolPicker);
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
        _fontControls.AddRange(body.Children.OfType<FrameworkElement>().Where(c => c != _colorsPanel));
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
            _outline.IsChecked = _editingTool == EditorTool.Step ? value.StepOutlineEnabled == true : value.Outline;
            _autoFit.IsChecked = value.AutoFitText;
            _outlineWidth.Text = Format(value.OutlineWidth > 0 ? value.OutlineWidth : 1); _softness.Text = Format(value.TextBlurRadius);
            foreach (var item in _colorIndicators) item.Swatch.Background = ColorBrush(item.Get());
            bool textTool = _editingTool is EditorTool.Text or EditorTool.ProcessBlock or EditorTool.Step;
            foreach (var control in _fontControls) control.Visibility = textTool ? Visibility.Visible : Visibility.Collapsed;
            _autoFit.Visibility = _editingTool == EditorTool.ProcessBlock ? Visibility.Visible : Visibility.Collapsed;
            _transparentFill.Visibility = _editingTool == EditorTool.Text ? Visibility.Visible : Visibility.Collapsed;
            _strokeRow.Visibility = ToolStyleDefaults.StrokeTools.Contains(_editingTool) ? Visibility.Visible : Visibility.Collapsed;
            _thickness.Text = Format(value.Thickness);
            _bendRow.Visibility = _editingTool == EditorTool.Arrow ? Visibility.Visible : Visibility.Collapsed;
            _bend.Text = Format(value.ArrowCurve ?? 0);
            foreach (var item in _colorButtons)
            {
                bool visible = item.Caption == L.T("Цвет текста и линий")
                    || item.Caption == L.T("Цвет заливки") && (_toolSettings.SharedColors || _editingTool is EditorTool.Text or EditorTool.Rectangle or EditorTool.Ellipse or EditorTool.ProcessBlock or EditorTool.Step)
                    || item.Caption == L.T("Цвет обводки") && textTool
                    || item.Caption == L.T("Цвет стрелок") && _editingTool == EditorTool.ProcessBlock;
                item.Button.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (item.Button.Content is Panel content && content.Children.OfType<TextBlock>().LastOrDefault() is { } caption)
                    caption.Text = _editingTool == EditorTool.Step && item.Caption == L.T("Цвет текста и линий") ? L.T("Цвет номера")
                        : _editingTool == EditorTool.Step && item.Caption == L.T("Цвет заливки") ? L.T("Цвет круга") : item.Caption;
            }
            _effectRow.Visibility = _editingTool is EditorTool.Pixelate or EditorTool.Blur or EditorTool.Magnify or EditorTool.Arrow ? Visibility.Visible : Visibility.Collapsed;
            var (minimum, maximum, step) = _editingTool switch { EditorTool.Pixelate => (2, 200, 1d), EditorTool.Blur => (1, 100, 1d), EditorTool.Magnify => (1, 8, .1), _ => (0, 100, 1d) };
            _effectSlider.Minimum = minimum; _effectSlider.Maximum = maximum; _effectSlider.TickFrequency = step;
            _effectCaption.Text = _editingTool switch { EditorTool.Pixelate => L.T("Размер блока"), EditorTool.Blur => L.T("Радиус размытия"), EditorTool.Magnify => L.T("Масштаб лупы"), _ => L.T("Скругление") + ", %" };
            _effectValue.Text = Format(_editingTool switch { EditorTool.Pixelate => value.PixelSize, EditorTool.Blur => value.BlurRadius, EditorTool.Magnify => value.Magnification, _ => value.ArrowRoundness * 100 });
        }
        finally { _initializing = wasInitializing; }
    }
    private bool CaptureEditingTool(out string? error)
    {
        error = null;
        if (!Parse(_size, 6, 600, out double size) || !Parse(_outlineWidth, .25, 12, out double outline) || !Parse(_softness, 0, 4, out double softness))
        { error = L.T("Проверьте значения: шрифт 6–600 px, обводка 0,25–12 px, мягкость 0–4 px, линии 1–80 px."); return false; }
        double effect = 0;
        if (_effectRow.Visibility == Visibility.Visible)
        {
            (double min, double max) = _editingTool switch { EditorTool.Pixelate => (2, 200), EditorTool.Blur => (1, 100), EditorTool.Magnify => (1, 8), _ => (0, 100) };
            if (!Parse(_effectValue, min, max, out effect)) { error = L.F("Допустимое значение: {0}–{1}", min, max); return false; }
        }
        var value = _toolSettings.For(_editingTool, false);
        if (_strokeRow.Visibility == Visibility.Visible)
        {
            if (!Parse(_thickness, 1, 80, out double width)) { error = L.F("Допустимое значение: {0}–{1}", 1, 80); return false; }
            value.Thickness = width;
        }
        if (_editingTool == EditorTool.Arrow)
        {
            if (!Parse(_bend, -1, 1, out double bend)) { error = L.F("Допустимое значение: {0}–{1}", -1, 1); return false; }
            value.ArrowCurve = bend;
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
        value.FontFamily = string.IsNullOrWhiteSpace(_font.Text) ? "Segoe UI" : _font.Text; value.FontSize = size; value.Bold = _bold.IsChecked == true; value.Italic = _italic.IsChecked == true;
        bool outlined = _outline.IsChecked == true;
        if (_editingTool == EditorTool.Step)
        {
            if (outlined != (value.StepOutlineEnabled == true))
            {
                value.StepOutlineEnabled = outlined;
                value.Outline = outlined;
            }
        }
        else value.Outline = outlined;
        value.AutoFitText = _editingTool == EditorTool.ProcessBlock && _autoFit.IsChecked == true;
        value.OutlineColor = _outlineColor; value.OutlineWidth = outline; value.TextBlurRadius = softness;
        if (_editingTool == EditorTool.Pixelate) value.PixelSize = effect;
        if (_editingTool == EditorTool.Blur) value.BlurRadius = effect;
        if (_editingTool == EditorTool.Magnify) value.Magnification = effect;
        if (_editingTool == EditorTool.Arrow) value.ArrowRoundness = effect / 100;
        _toolSettings.Tools[_editingTool] = value;
        return true;
    }
}
