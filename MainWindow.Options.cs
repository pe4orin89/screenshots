using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots;

public partial class MainWindow
{
    private Popup[] OptionPopups => new[] { ColorPopup, ShapePopup, StylesPopup, TransformPopup, LayersPopup, CanvasPopup, FontSizePopup };
    private Point? _canvasViewAnchor;
    private bool _fontSizeDragging;
    private void InitializeOptions()
    {
        InitializeRedactionControls();
        RefreshCanvasPalette(); ColorPalette.Changed += RefreshCanvasPalette;
        FontSizeSlider.PreviewMouseLeftButtonDown += (_, _) => { Surface.BeginPropertyEdit(); _fontSizeDragging = true; };
        FontSizeSlider.PreviewMouseLeftButtonUp += (_, _) => EndFontSizeDrag();
        FontSizeSlider.LostMouseCapture += (_, _) => { if (!FontSizeSlider.IsMouseCaptureWithin) EndFontSizeDrag(); };
        foreach (var popup in OptionPopups)
        {
            popup.Closed += (_, _) => PropertiesButton.IsChecked = LayersPopup.IsOpen;
            if (popup.Child is FrameworkElement child) child.PreviewKeyDown += (_, args) =>
            {
                if (args.Key == Key.Escape) { CloseOptions(); Surface.Focus(); args.Handled = true; }
            };
        }
        PreviewMouseDown += (_, args) =>
        {
            if (!OptionPopups.Any(p => p.IsOpen)) return;
            if (OptionPopups.Any(p => p.IsOpen && (p.Child.IsMouseOver || p.PlacementTarget.IsMouseOver))) return;
            CloseOptions();
        };
        Deactivated += (_, _) => CloseOptions();
        Surface.CanvasResizeStarting += () => { _canvasViewAnchor = ImageViewport.Center; _fit = false; };
        Surface.CanvasResized += offset =>
        {
            if (_canvasViewAnchor is Point point) ZoomAround(_zoom, point + offset, new Point(ImageViewport.Viewport.ActualWidth / 2, ImageViewport.Viewport.ActualHeight / 2));
            _canvasViewAnchor = null;
        };
    }
    private void RefreshCanvasPalette()
    {
        foreach (var picker in new[] { ColorInput, FillInput, CanvasColourInput, ConnectorColorInput })
        { picker.PickerOwner = this; picker.ReloadPalette(); }
        ConnectorColorInput.Caption = L.T("Цвет стрелок");
    }
    private void PrimaryColorSelected(object sender, RoutedEventArgs e) { if (!_sync) ApplyColor(ColorInput.ColorHex, false); }
    private void FillColorSelected(object sender, RoutedEventArgs e) { if (!_sync) ApplyColor(FillInput.ColorHex, true); }
    private void ConnectorColorSelected(object sender, RoutedEventArgs e)
    {
        if (_sync) return; Surface.SetConnectorColor(ConnectorColorInput.ColorHex); SyncProperties(); QueueWorkspaceSave();
    }
    private void CloseOptions()
    {
        EndRedactionDrag();
        EndFontSizeDrag();
        foreach (var popup in OptionPopups) if (popup != null) popup.IsOpen = false;
        if (PropertiesButton != null) PropertiesButton.IsChecked = false;
    }
    private void ToggleOptions(Popup popup)
    {
        Surface.FinishInlineText(true);
        bool open = !popup.IsOpen; CloseOptions();
        if (open)
        {
            if (popup == CanvasPopup && Surface.Image != null)
            {
                CanvasWidthInput.Text = Surface.Image.PixelWidth.ToString(CultureInfo.InvariantCulture);
                CanvasHeightInput.Text = Surface.Image.PixelHeight.ToString(CultureInfo.InvariantCulture);
                CanvasColourInput.ColorHex = Surface.CanvasColor ?? "#00000000";
            }
            popup.IsOpen = true;
        }
        PropertiesButton.IsChecked = LayersPopup.IsOpen;
    }
    private void OptionPopupClick(object sender, RoutedEventArgs e)
    {
        var popup = ((FrameworkElement)sender).Tag?.ToString() switch
        { "Color" => ColorPopup, "Shape" => ShapePopup, "Styles" => StylesPopup, "Transform" => TransformPopup, "FontSize" => FontSizePopup, _ => CanvasPopup };
        ToggleOptions(popup);
    }
    private void CloseOptionsClick(object sender, RoutedEventArgs e) => CloseOptions();
    private void UpdateTopOptions(EditorTool context)
    {
        RefreshRedactionControls(context); RefreshEditingScope();
        bool loaded = Surface.Image != null, single = Surface.SelectionCount <= 1;
        bool text = loaded && single && context is EditorTool.Text or EditorTool.ProcessBlock or EditorTool.Step;
        FontInput.IsEnabled = FontSizeInput.IsEnabled = BoldInput.IsEnabled = ItalicInput.IsEnabled = OutlineInput.IsEnabled = text;
        FontSizeMenuButton.IsEnabled = text;
        double fontSize = Math.Clamp((Surface.Selected ?? Surface.CurrentStyle).FontSize * Services.AnnotationTransforms.FontScale(Surface.Selected ?? Surface.CurrentStyle), 6, 600);
        FontSizeSlider.Value = Math.Log(fontSize / 6) / Math.Log(100); FontSizeValue.Text = fontSize.ToString("0.#", CultureInfo.InvariantCulture) + " px";
        if (!text) { FontInput.SelectedItem = null; FontInput.Text = ""; FontSizeInput.Text = ""; }
        PaletteButton.IsEnabled = loaded && single && ColorCard.Visibility == Visibility.Visible;
        ShapeButton.IsEnabled = loaded && single && (ThicknessOptions.Visibility == Visibility.Visible || MagnificationOptions.Visibility == Visibility.Visible || RedactionOptions.Visibility == Visibility.Visible);
        SelectionSizeButton.IsEnabled = loaded && Surface.SelectionCount > 0 && Surface.Selected?.Tool != EditorTool.ProcessConnector;
        PropertiesButton.IsEnabled = loaded && Surface.Objects.Count > 0;
        CanvasSizeButton.IsEnabled = loaded;
        try { ActiveColour.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(ToolAppearance.From(Surface.Selected ?? Surface.CurrentStyle).Color)); } catch { }
        foreach (var popup in OptionPopups)
            if (popup.PlacementTarget is UIElement target && !target.IsEnabled) popup.IsOpen = false;
    }
    private void CanvasBackgroundClick(object sender, RoutedEventArgs e) => CanvasColourInput.ColorHex = ((FrameworkElement)sender).Tag?.ToString() ?? "#FFFFFFFF";
    private void CanvasApplyClick(object sender, RoutedEventArgs e)
    {
        if (Surface.Image == null) return;
        try
        {
            if (!int.TryParse(CanvasWidthInput.Text, out int width) || !int.TryParse(CanvasHeightInput.Text, out int height)) throw new ArgumentException(L.T("Введите целые размеры холста в пикселях."));
            string colour = ((Color)ColorConverter.ConvertFromString(CanvasColourInput.ColorHex)).ToString();
            int dx = 0, dy = 0;
            if (CanvasAnchorInput.SelectedIndex == 1) { dx = (width - Surface.Image.PixelWidth) / 2; dy = (height - Surface.Image.PixelHeight) / 2; }
            Surface.ResizeCanvas(width, height, dx, dy, colour); CloseOptions(); Surface.Focus();
            SetStatus(L.T("Размер холста изменён без масштабирования содержимого"));
        }
        catch (Exception ex) { ReportError(ex); }
    }
    private void CanvasBoundsClick(object sender, RoutedEventArgs e)
    {
        CloseOptions(); SetTool(EditorTool.CanvasResize); Surface.Select(null); _fit = false; Surface.Focus();
        SetStatus(L.T("Тяните маркеры на границах холста · Esc — выйти · содержимое сохраняет размер"));
    }
    private void EndFontSizeDrag()
    {
        if (!_fontSizeDragging) return;
        _fontSizeDragging = false; Surface.EndPropertyEdit();
    }
    private void FontSizeSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_sync || Surface == null) return;
        double size = Math.Clamp(Math.Round(6 * Math.Pow(100, e.NewValue)), 6, 600);
        var current = Surface.Selected ?? Surface.CurrentStyle;
        if (Math.Abs(current.FontSize * Services.AnnotationTransforms.FontScale(current) - size) < .01) return;
        Surface.UpdateSelected(a => a.FontSize = size / Services.AnnotationTransforms.FontScale(a)); SyncProperties();
    }
}
