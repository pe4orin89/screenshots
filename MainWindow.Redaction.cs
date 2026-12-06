using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using Screenshots.Models;

namespace Screenshots;

public partial class MainWindow
{
    private bool _syncRedaction, _redactionDragging;
    private void InitializeRedactionControls()
    {
        RedactionStrengthSlider.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (_optionPreviewActive) return;
            Surface.BeginPropertyEdit(); _redactionDragging = true;
        };
        RedactionStrengthSlider.PreviewMouseLeftButtonUp += (_, _) => EndRedactionDrag();
        RedactionStrengthSlider.LostMouseCapture += (_, _) => EndRedactionDrag();
    }
    private void EndRedactionDrag()
    {
        if (!_redactionDragging) return; _redactionDragging = false; Surface.EndPropertyEdit();
    }
    private void RefreshRedactionControls(EditorTool context)
    {
        bool enabled = Surface.Image != null && Surface.SelectionCount <= 1 && context is EditorTool.Pixelate or EditorTool.Blur;
        RedactionOptions.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        ShapePopupTitle.Text = enabled ? L.T(context == EditorTool.Blur ? "Размытие" : "Пикселизация") : L.Key("N112");
        if (!enabled) return;
        bool blur = context == EditorTool.Blur; var a = Surface.Selected ?? Surface.CurrentStyle;
        _syncRedaction = true;
        try
        {
            RedactionCaption.Text = L.T(blur ? "Радиус размытия" : "Размер блока");
            RedactionHint.Text = L.T(blur ? "Больше радиус — сильнее размытие. Настройку можно менять после рисования." : "Больше размер — крупнее пиксели и меньше деталей. Настройку можно менять после рисования.");
            RedactionStrengthSlider.Minimum = blur ? 1 : 2; RedactionStrengthSlider.Maximum = blur ? 100 : 200;
            double value = blur ? a.BlurRadius : a.PixelSize; if (!double.IsFinite(value)) value = blur ? 16 : 14;
            RedactionStrengthSlider.Value = Math.Clamp(value, RedactionStrengthSlider.Minimum, RedactionStrengthSlider.Maximum);
            RedactionStrengthInput.Text = RedactionStrengthSlider.Value.ToString("0", CultureInfo.InvariantCulture);
            RedactionStrengthInput.ToolTip = L.F("От {0} до {1} px", RedactionStrengthSlider.Minimum, RedactionStrengthSlider.Maximum);
        }
        finally { _syncRedaction = false; }
    }
    private void SetRedactionStrength(double value)
    {
        var tool = Surface.Selected?.Tool ?? Surface.Tool; if (tool is not (EditorTool.Pixelate or EditorTool.Blur)) return;
        value = Math.Clamp(Math.Round(value), tool == EditorTool.Blur ? 1 : 2, tool == EditorTool.Blur ? 100 : 200);
        var current = Surface.Selected ?? Surface.CurrentStyle;
        if ((tool == EditorTool.Blur ? current.BlurRadius : current.PixelSize) == value) return;
        Surface.UpdateSelected(a => { if (tool == EditorTool.Blur) a.BlurRadius = value; else a.PixelSize = value; });
        if (Surface.SelectionCount == 0) RefreshRedactionControls(tool);
    }
    private void RedactionStrengthChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_sync || _syncRedaction || Surface == null) return; SetRedactionStrength(e.NewValue);
    }
    private void RedactionStrengthCommit(object sender, KeyboardFocusChangedEventArgs e) => CommitRedactionStrength();
    private void RedactionStrengthKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { CommitRedactionStrength(); e.Handled = true; } }
    private void CommitRedactionStrength()
    {
        if (_sync || _syncRedaction) return;
        if (double.TryParse(RedactionStrengthInput.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value)) SetRedactionStrength(value);
        RefreshRedactionControls(Surface.Selected?.Tool ?? Surface.Tool);
    }
}
