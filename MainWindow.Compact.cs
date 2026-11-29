using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots;

public partial class MainWindow
{
    private bool _focusMode;
    private int _captureDelaySeconds;
    private void UpdateInspector()
    {
        if (!IsInitialized) return;
        PropertiesPane.Visibility = Visibility.Collapsed;
        PropertiesColumn.Width = new GridLength(0);
    }
    private void PropertiesClick(object sender, RoutedEventArgs e)
    {
        ToggleOptions(LayersPopup);
    }
    private void ToggleFocus()
    {
        Surface.FinishInlineText(true); CloseOptions(); EndPanning(); Surface.CancelGesture();
        _focusMode = !_focusMode;
        CommandsBar.Visibility = AnnotationBar.Visibility = OptionsBar.Visibility = StatusBar.Visibility = _focusMode ? Visibility.Collapsed : Visibility.Visible;
        FocusExit.Visibility = _focusMode ? Visibility.Visible : Visibility.Collapsed;
        RenderTabs(); UpdateInspector();
    }
    private void FocusClick(object sender, RoutedEventArgs e) => ToggleFocus();
    private void FitClick(object sender, RoutedEventArgs e) { _fit = true; FitImage(); }
    private void ToolsMouseWheel(object sender, MouseWheelEventArgs e) { ToolsScroll.ScrollToHorizontalOffset(ToolsScroll.HorizontalOffset - e.Delta); e.Handled = true; }
    private void DelayChanged(object sender, SelectionChangedEventArgs e)
    {
        if (((ComboBox)sender).SelectedItem is ComboBoxItem item) int.TryParse(item.Tag?.ToString(), out _captureDelaySeconds);
        if (CaptureActionButton != null) CaptureActionButton.Content = _captureDelaySeconds == 0 ? L.T("＋ Снимок") : L.F("＋ Снимок · {0} с", _captureDelaySeconds);
    }
    private void MoreMenuClick(object sender, RoutedEventArgs e) { MoreMenuButton.ContextMenu.PlacementTarget = MoreMenuButton; MoreMenuButton.ContextMenu.IsOpen = true; }
    private void ImageMenuClick(object sender, RoutedEventArgs e) { ImageMenuButton.ContextMenu.PlacementTarget = ImageMenuButton; ImageMenuButton.ContextMenu.IsOpen = true; }
    private void SaveAsClick(object sender, RoutedEventArgs e) => SaveImage(true);
    private void PasteNewTabClick(object sender, RoutedEventArgs e) => PasteImage(true);
    private void RotateObjectClick(object sender, RoutedEventArgs e) => Surface.RotateSelected();
    private void ResizeObjectClick(object sender, RoutedEventArgs e)
    {
        bool Number(string text, out double number) => double.TryParse(text.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out number);
        if (Number(ObjectWidthInput.Text, out double width) && Number(ObjectHeightInput.Text, out double height) && Number(ObjectAngleInput.Text, out double angle))
        { try { Surface.TransformSelection(width, height, angle); } catch (Exception ex) { ReportError(ex); } }
    }
    private void ObjectTransformKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { ResizeObjectClick(sender, e); Surface.Focus(); e.Handled = true; } }
    private void UpdateCaptureMenu()
    {
        bool available = App.Settings.LastRegion is Rect region && !region.IsEmpty && region.Width >= 2 && region.Height >= 2;
        RepeatRegionMenuItem.IsEnabled = available;
        RepeatRegionMenuItem.ToolTip = available
            ? L.F("Новый снимок того же прямоугольника экрана: {0} × {1} px. Повторно выделять область не нужно.", (int)App.Settings.LastRegion!.Value.Width, (int)App.Settings.LastRegion.Value.Height)
            : L.T("Сначала сделайте снимок с выделением области. Затем её можно будет снять снова без выделения.");
    }
    // Render the real editor in diagnostics without global keys, tray or profile writes.
    internal void PrepareRenderPreview(BitmapSource image, EditorTool tool)
    {
        if (!_renderPreview) throw new InvalidOperationException();
        AddDocument(image, L.T("Пример снимка"), null, false, null, false); SetTool(tool);
    }
    internal void DisposeRenderPreview()
    {
        if (!_renderPreview) throw new InvalidOperationException();
        if (_isDetached && !_windowSession.Exiting) _windowSession.Return(this);
        else if (!_isDetached) _windowSession.CloseChildren();
        _windowSession.Remove(this); DisposeUnusedWindow(); Close();
    }
}
