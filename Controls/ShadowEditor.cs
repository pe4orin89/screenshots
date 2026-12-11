using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Screenshots.Models;
using Screenshots.Views;

namespace Screenshots.Controls;

public sealed class ShadowEditor : StackPanel
{
    private readonly CheckBox _enabled = new() { Content = L.T("Тень") };
    private readonly StackPanel _controls = new() { Margin = new Thickness(0, 3, 0, 0) };
    private readonly ShadowOffsetDial _offset = new();
    private readonly TextBlock _distance = new() { FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly (Slider Slider, TextBlock Value) _blur, _spread, _opacity;
    private bool _loading = true;
    private ShadowSettings? _settings;

    internal ColorChoice ColorPicker { get; } = new(compact: true) { Caption = L.T("Цвет тени"), AllowAlpha = false };
    internal event EventHandler? SettingsChanged;

    internal ShadowSettings? Settings
    {
        get => _settings;
        set
        {
            if (!_loading && _settings == value) return;
            _settings = value;
            var shadow = (value ?? ShadowSettings.Default).Normalized();
            _loading = true;
            try
            {
                _enabled.IsChecked = shadow.Enabled;
                if (!ColorPickerDialog.TryParseHex(shadow.Color ?? "", out var color))
                    ColorPickerDialog.TryParseHex(ShadowSettings.Default.Color, out color);
                _opacity.Slider.Value = color.A * 100 / 255.0;
                color.A = 255;
                ColorPicker.ColorHex = color.ToString();
                _offset.Offset = new Vector(shadow.OffsetX, shadow.OffsetY);
                _blur.Slider.Value = shadow.Blur;
                _spread.Slider.Value = shadow.Spread;
                RefreshControls();
            }
            finally { _loading = false; }
        }
    }

    public ShadowEditor()
    {
        Children.Add(_enabled);
        Children.Add(_controls);
        _controls.Children.Add(ColorPicker);
        var adjustment = new DockPanel { Margin = new Thickness(0, 7, 0, 0) };
        _controls.Children.Add(adjustment);
        var offsetGroup = new StackPanel { Width = 92, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(offsetGroup, Dock.Left);
        adjustment.Children.Add(offsetGroup);
        var offsetLabel = new TextBlock { Text = L.T("Смещение"), FontSize = 11, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetLabeledBy(_offset, offsetLabel);
        _distance.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        offsetGroup.Children.Add(offsetLabel);
        offsetGroup.Children.Add(_offset);
        offsetGroup.Children.Add(_distance);
        _offset.OffsetChanged += Capture;
        var metrics = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        adjustment.Children.Add(metrics);
        _blur = AddMetric(metrics, L.T("Размытие"), 0, ShadowSettings.BlurLimit);
        _spread = AddMetric(metrics, L.T("Расширение"), 0, ShadowSettings.SpreadLimit);
        _opacity = AddMetric(metrics, L.T("Непрозрачность"), 0, 100);
        _enabled.Checked += (_, _) => Capture();
        _enabled.Unchecked += (_, _) => Capture();
        ColorPicker.ColorSelected += (_, _) => Capture();
        Settings = null;
    }

    private (Slider Slider, TextBlock Value) AddMetric(Panel parent, string label, double min, double max)
    {
        var cell = new StackPanel { Margin = new Thickness(0, 0, 0, 3) };
        var header = new DockPanel();
        var value = new TextBlock { Margin = new Thickness(3, 0, 0, 0), FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
        value.SetResourceReference(TextBlock.ForegroundProperty, "MutedBrush");
        DockPanel.SetDock(value, Dock.Right);
        header.Children.Add(value);
        var caption = new TextBlock { Text = label, FontSize = 11, TextWrapping = TextWrapping.Wrap };
        header.Children.Add(caption);
        cell.Children.Add(header);
        var slider = new Slider
        {
            Minimum = min, Maximum = max, TickFrequency = 1, SmallChange = 1, LargeChange = 4,
            IsSnapToTickEnabled = true, Margin = new Thickness(0, 2, 0, 2)
        };
        AutomationProperties.SetLabeledBy(slider, caption);
        slider.ValueChanged += (_, _) => Capture();
        cell.Children.Add(slider);
        parent.Children.Add(cell);
        return (slider, value);
    }

    private void RefreshControls()
    {
        _controls.Visibility = _enabled.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        _distance.Text = _offset.Offset.Length.ToString("0.#", L.Culture) + " px";
        AutomationProperties.SetItemStatus(_offset, _distance.Text);
        _blur.Value.Text = _blur.Slider.Value.ToString("0.#", L.Culture) + " px";
        _spread.Value.Text = _spread.Slider.Value.ToString("0.#", L.Culture) + " px";
        _opacity.Value.Text = _opacity.Slider.Value.ToString("0", L.Culture) + "%";
    }

    private void Capture()
    {
        if (_loading) return;
        RefreshControls();
        if (!ColorPickerDialog.TryParseHex(ColorPicker.ColorHex, out var color)) return;
        color.A = (byte)Math.Round(_opacity.Slider.Value * 255 / 100);
        var shadow = new ShadowSettings
        {
            Enabled = _enabled.IsChecked == true, Color = color.ToString(),
            OffsetX = _offset.Offset.X, OffsetY = _offset.Offset.Y, Blur = _blur.Slider.Value, Spread = _spread.Slider.Value
        };
        var settings = shadow == ShadowSettings.Default ? null : shadow;
        if (settings == _settings) return;
        _settings = settings;
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }
}
