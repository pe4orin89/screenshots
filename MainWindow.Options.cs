using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots;

public partial class MainWindow
{
    private Popup[] OptionPopups => new[] { ColorPopup, ShapePopup, StylesPopup, TransformPopup, LayersPopup, CanvasPopup, TextOptionsPopup };
    private ShadowEditor[] ShadowEditors => [TextShadowOptions, ShapeShadowOptions, MarkerShadowOptions];
    private ColorChoice[] ColorPickers => [ColorInput, FillInput, CanvasColourInput, ConnectorColorInput, OutlineColorInput, HighlightOutlineColorInput,
        TextShadowOptions.ColorPicker, ShapeShadowOptions.ColorPicker, MarkerShadowOptions.ColorPicker];
    private readonly List<(string Label, Popup Popup)> _toolOptions = new();
    private Point? _canvasViewAnchor;
    private (double Above, double Below) _textOptionsRoom;
    private bool _optionPreviewActive;
    private void InitializeOptions()
    {
        InitializeRedactionControls();
        RefreshCanvasPalette(); ColorPalette.Changed += RefreshCanvasPalette;
        foreach (var editor in ShadowEditors)
            editor.SettingsChanged += (_, _) =>
            {
                if (!_sync) Surface.SetSelectedShadow(editor.Settings);
            };
        foreach (var popup in OptionPopups)
        {
            popup.Closed += (_, _) => PropertiesButton.IsChecked = LayersPopup.IsOpen;
            if (popup.Child is FrameworkElement child) child.PreviewKeyDown += (_, args) =>
            {
                if (args.Key == Key.Escape) { CloseOptions(commit: false); Surface.Focus(); args.Handled = true; }
            };
            if (popup != TextOptionsPopup && popup.Child is Border { Child: ScrollViewer scroll })
                popup.Opened += (_, _) => scroll.MaxHeight = Math.Max(100, Math.Min(540, SystemParameters.WorkArea.Height - 112));
        }
        EditorRoot.LayoutUpdated += (_, _) => { if (TextOptionsPopup.IsOpen) RefreshTextOptionsPopupHeight(); };
        LocationChanged += (_, _) => { if (TextOptionsPopup.IsOpen) RefreshTextOptionsPopupHeight(); };
        PreviewMouseDown += (_, args) =>
        {
            if (!OptionPopups.Any(p => p.IsOpen)) return;
            if (OptionPopups.Any(p => p.IsOpen && (p.Child.IsMouseOver || p.PlacementTarget.IsMouseOver))) return;
            CloseOptions();
        };
        Deactivated += (_, _) =>
        {
            if (!ColorPickers.Any(choice => choice.IsPickingColor))
                CloseOptions();
        };
        Surface.CanvasResizeStarting += () => { _canvasViewAnchor = ImageViewport.Center; _fit = false; };
        Surface.CanvasResized += offset =>
        {
            if (_canvasViewAnchor is Point point) ZoomAround(_zoom, point + offset, new Point(ImageViewport.Viewport.ActualWidth / 2, ImageViewport.Viewport.ActualHeight / 2));
            _canvasViewAnchor = null;
        };
    }
    private void RefreshCanvasPalette()
    {
        foreach (var picker in ColorPickers)
        { picker.PickerOwner = this; picker.ReloadPalette(); }
        ConnectorColorInput.Caption = L.T("Цвет стрелок");
    }
    private void RefreshTextOptionsPopupHeight()
    {
        var anchor = ToolOptionsButton;
        if (PresentationSource.FromVisual(anchor) == null) return;
        var anchorTop = anchor.PointToScreen(new Point());
        var anchorBottom = anchor.PointToScreen(new Point(0, anchor.ActualHeight));
        var anchorCenter = anchor.PointToScreen(new Point(anchor.ActualWidth / 2, anchor.ActualHeight / 2));
        var screenPoint = new System.Drawing.Point((int)anchorCenter.X, (int)anchorCenter.Y);
        var workArea = System.Windows.Forms.Screen.FromPoint(screenPoint).WorkingArea;
        double top = Math.Max(workArea.Top, EditorRoot.PointToScreen(new Point()).Y);
        double bottom = Math.Min(workArea.Bottom, EditorRoot.PointToScreen(new Point(0, EditorRoot.ActualHeight)).Y);
        double dpi = VisualTreeHelper.GetDpi(anchor).DpiScaleY;
        var room = (Above: Math.Floor(Math.Max(0, anchorTop.Y - top) / dpi), Below: Math.Floor(Math.Max(0, bottom - anchorBottom.Y) / dpi));
        if (room == _textOptionsRoom) return;
        _textOptionsRoom = room;
        FitTextOptionsPopup(TextOptionsPopup, room.Above, room.Below);
    }
    internal static void FitTextOptionsPopup(Popup popup, double above, double below)
    {
        var card = (FrameworkElement)popup.Child;
        card.MaxHeight = Math.Max(1, Math.Max(above, below) - card.Margin.Top - card.Margin.Bottom);
        popup.CustomPopupPlacementCallback = (size, target, _) =>
        {
            double y = size.Height <= below || below >= above ? target.Height : -size.Height;
            return [new CustomPopupPlacement(new Point(0, y), PopupPrimaryAxis.Horizontal)];
        };
    }
    private void PrimaryColorSelected(object sender, RoutedEventArgs e) { if (!_sync) ApplyColor(ColorInput.ColorHex, false); }
    private void FillColorSelected(object sender, RoutedEventArgs e) { if (!_sync) ApplyColor(FillInput.ColorHex, true); }
    private void ConnectorColorSelected(object sender, RoutedEventArgs e)
    {
        if (_sync) return; Surface.SetConnectorColor(ConnectorColorInput.ColorHex); SyncProperties(); QueueWorkspaceSave();
    }
    private void CloseOptions(bool commit = true)
    {
        EndRedactionDrag();
        if (_optionPreviewActive)
        {
            _optionPreviewActive = false;
            Surface.EndPropertyEdit(commit);
        }
        if (CanvasPopup?.IsOpen == true) Surface.PreviewCanvasBackground(null);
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
            if (popup == ShapePopup || popup == TextOptionsPopup || popup == ColorPopup && HighlightOptions.Visibility == Visibility.Visible)
            {
                Surface.BeginPropertyEdit(previewDefaults: true);
                _optionPreviewActive = true;
            }
            if (popup == TextOptionsPopup) RefreshTextOptionsPopupHeight();
            popup.IsOpen = true;
        }
        PropertiesButton.IsChecked = LayersPopup.IsOpen;
    }
    private void ToolOptionsClick(object sender, RoutedEventArgs e)
    {
        if (_toolOptions.Count == 1) { ToggleOptions(_toolOptions[0].Popup); return; }
        if (_toolOptions.Count == 0) return;
        if (_toolOptions.Exists(option => option.Popup.IsOpen)) { CloseOptions(); return; }
        var menu = ToolOptionsButton.ContextMenu;
        menu.Items.Clear();
        foreach (var (label, popup) in _toolOptions)
        {
            var item = new MenuItem
            {
                Header = label,
                Icon = new ActionIcon
                {
                    Kind = popup == ColorPopup ? "theme" : popup == TextOptionsPopup ? "ocr" : popup == TransformPopup ? "fit" : "styles",
                    Width = 16, Height = 16
                }
            };
            item.Click += (_, _) => Dispatcher.InvokeAsync(() => ToggleOptions(popup), DispatcherPriority.Loaded);
            menu.Items.Add(item);
        }
        OpenMenu(ToolOptionsButton);
    }
    private void StylesClick(object sender, RoutedEventArgs e) => ToggleOptions(StylesPopup);
    private void CanvasSettingsClick(object sender, RoutedEventArgs e) => Dispatcher.InvokeAsync(() => ToggleOptions(CanvasPopup), DispatcherPriority.Loaded);
    private void CloseOptionsClick(object sender, RoutedEventArgs e) => CloseOptions();
    private void CancelOptionsClick(object sender, RoutedEventArgs e) { CloseOptions(commit: false); Surface.Focus(); }
    private void UpdateTopOptions(EditorTool context)
    {
        RefreshRedactionControls(context); RefreshEditingScope();
        bool loaded = Surface.Image != null, single = Surface.SelectionCount <= 1;
        bool text = loaded && single && context is EditorTool.Text or EditorTool.ProcessBlock or EditorTool.Step;
        FontInput.IsEnabled = FontSizeInput.IsEnabled = BoldInput.IsEnabled = ItalicInput.IsEnabled = OutlineInput.IsEnabled = text;
        var annotation = Surface.Selected ?? Surface.CurrentStyle;
        double fontSize = Math.Clamp(annotation.FontSize * AnnotationTransforms.FontScale(annotation), 6, 600);
        FontSizeSlider.Value = Math.Log(fontSize / 6) / Math.Log(100);
        if (!text) { FontInput.SelectedItem = null; FontInput.Text = ""; FontSizeInput.Text = ""; }
        AutoFitTextInput.Visibility = text && context == EditorTool.ProcessBlock ? Visibility.Visible : Visibility.Collapsed;
        TextEmphasisOptions.Visibility = text && context != EditorTool.Step ? Visibility.Visible : Visibility.Collapsed;
        FontSizeControls.Visibility = context == EditorTool.ProcessBlock && annotation.AutoFitText ? Visibility.Collapsed : Visibility.Visible;
        OutlineControls.Visibility = OutlineInput.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        OutlineColorInput.ColorHex = annotation.TextOutlineColor;
        double outlineWidth = Math.Clamp(annotation.TextOutlineWidth > 0 && double.IsFinite(annotation.TextOutlineWidth) ? annotation.TextOutlineWidth : 1, .25, 12);
        OutlineWidthSlider.Value = outlineWidth;
        OutlineWidthValue.Text = outlineWidth.ToString("0.##", CultureInfo.CurrentCulture) + " px";
        bool highlight = loaded && single && context == EditorTool.Highlight;
        HighlightOptions.Visibility = highlight ? Visibility.Visible : Visibility.Collapsed;
        HighlightOutlineInput.IsChecked = highlight && annotation.HighlightOutline;
        HighlightOutlineControls.Visibility = HighlightOutlineInput.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (highlight)
        {
            HighlightOutlineColorInput.ColorHex = annotation.TextOutlineColor;
            HighlightOutlineWidthSlider.Value = outlineWidth;
            HighlightOutlineWidthValue.Text = OutlineWidthValue.Text;
        }
        TextShadowOptions.Visibility = text ? Visibility.Visible : Visibility.Collapsed;
        MarkerShadowOptions.Visibility = highlight ? Visibility.Visible : Visibility.Collapsed;
        ShapeShadowOptions.Visibility = loaded && single && !text && !highlight && ShadowSettings.Supports(context) ? Visibility.Visible : Visibility.Collapsed;
        foreach (var editor in ShadowEditors)
            if (editor.Visibility == Visibility.Visible) editor.Settings = annotation.Shadow;
        TransparentTextButton.Visibility = context == EditorTool.Text ? Visibility.Visible : Visibility.Collapsed;

        _toolOptions.Clear();
        bool colour = loaded && single && ColorCard.Visibility == Visibility.Visible;
        if (colour) _toolOptions.Add((L.Key("X072"), ColorPopup));
        if (loaded && single && (ThicknessOptions.Visibility == Visibility.Visible || MagnificationOptions.Visibility == Visibility.Visible || RedactionOptions.Visibility == Visibility.Visible || ShapeShadowOptions.Visibility == Visibility.Visible))
            _toolOptions.Add((L.T(context is EditorTool.Blur or EditorTool.Pixelate or EditorTool.Magnify ? "Сила" : "Форма"), ShapePopup));
        if (text) _toolOptions.Add((L.Key("N147"), TextOptionsPopup));
        bool drawingHighlight = context == EditorTool.Highlight && Surface.Tool == EditorTool.Highlight && single;
        if (loaded && Surface.SelectionCount > 0 && Surface.Selected?.Tool != EditorTool.ProcessConnector && !drawingHighlight)
            _toolOptions.Add((L.Key("N109"), TransformPopup));
        OptionsBar.Visibility = _toolOptions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ActiveColour.Visibility = colour ? Visibility.Visible : Visibility.Collapsed;
        PropertiesButton.IsEnabled = loaded && Surface.Objects.Count > 0;
        if (colour && ColorPickerDialog.TryParseHex(ToolAppearance.From(annotation).Color, out var ink))
            ActiveColour.Background = new SolidColorBrush(ink);
    }
    private void TransparentTextClick(object sender, RoutedEventArgs e) => FillInput.Choose("#00000000");
    private void AutoFitTextChanged(object sender, RoutedEventArgs e)
    {
        if (!_sync && IsInitialized) Surface.UpdateSelected(a => a.AutoFitText = AutoFitTextInput.IsChecked == true);
    }
    private void OutlineColorSelected(object sender, RoutedEventArgs e)
    {
        if (!_sync && sender is ColorChoice picker) Surface.UpdateSelected(a => a.TextOutlineColor = picker.ColorHex);
    }
    private void HighlightOutlineChanged(object sender, RoutedEventArgs e)
    {
        if (!_sync && IsInitialized)
            Surface.UpdateSelected(a => a.HighlightOutline = HighlightOutlineInput.IsChecked == true);
    }
    private void OutlineWidthChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!_sync && IsInitialized) Surface.UpdateSelected(a => a.TextOutlineWidth = e.NewValue);
    }
    private void CanvasColourSelected(object sender, RoutedEventArgs e) => Surface.PreviewCanvasBackground(CanvasColourInput.ColorHex);
    private void CanvasBackgroundClick(object sender, RoutedEventArgs e) => CanvasColourInput.Choose(((FrameworkElement)sender).Tag?.ToString() ?? "#FFFFFFFF");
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
    private void FontSizeSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_sync || Surface == null) return;
        double size = Math.Clamp(Math.Round(6 * Math.Pow(100, e.NewValue)), 6, 600);
        var current = Surface.Selected ?? Surface.CurrentStyle;
        if (Math.Abs(current.FontSize * Services.AnnotationTransforms.FontScale(current) - size) < .01) return;
        Surface.UpdateSelected(a => a.FontSize = size / Services.AnnotationTransforms.FontScale(a)); SyncProperties();
    }
}
