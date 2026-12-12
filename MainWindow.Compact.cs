using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots;

public partial class MainWindow
{
    private static readonly EditorTool[] PrimaryTools =
        [EditorTool.Select, EditorTool.RegionSelect, EditorTool.Arrow, EditorTool.Rectangle,
            EditorTool.Text, EditorTool.Step, EditorTool.ProcessBlock];

    private bool _focusMode;
    private int _captureDelaySeconds;

    private void InitializeTools()
    {
        foreach (var tool in PrimaryTools)
        {
            var item = Tools.Single(item => item.Tool == tool);
            var icon = ToolIcon.Create(item.Tool);
            icon.Width = icon.Height = 18;
            var button = new ToggleButton
            {
                Content = icon, Width = 30, Height = 30, Padding = new Thickness(4), Margin = new Thickness(1, 0, 1, 0),
                ToolTip = item.Label + (item.Key == "" ? "" : " · " + item.Key), Tag = item.Tool
            };
            System.Windows.Automation.AutomationProperties.SetName(button, item.Label);
            button.Click += (_, _) => SetTool(item.Tool);
            ToolsPanel.Children.Add(button);
            _toolButtons[item.Tool] = button;
        }
        foreach (var item in Tools.Where(item => !PrimaryTools.Contains(item.Tool) && item.Tool != EditorTool.CanvasResize))
        {
            var icon = ToolIcon.Create(item.Tool);
            icon.Width = icon.Height = 16;
            var choice = new MenuItem { Header = item.Label, Icon = icon, Tag = item.Tool, InputGestureText = item.Key };
            choice.Click += (_, _) => SetTool(item.Tool);
            MoreToolsButton.ContextMenu.Items.Add(choice);
        }
    }

    private void UpdateActiveTool()
    {
        foreach (var pair in _toolButtons) pair.Value.IsChecked = pair.Key == Surface.Tool;
        var menu = MoreToolsButton.ContextMenu;
        foreach (var item in menu.Items.OfType<MenuItem>()) item.IsChecked = Equals(item.Tag, Surface.Tool);
        var current = menu.Items.OfType<MenuItem>().FirstOrDefault(item => item.IsChecked);
        MoreToolsButton.IsChecked = current != null;
        var caption = L.Key("N145") + (current == null ? "" : " · " + current.Header);
        MoreToolsButton.ToolTip = caption;
        System.Windows.Automation.AutomationProperties.SetName(MoreToolsButton, caption);
    }

    private void MoreToolsClick(object sender, RoutedEventArgs e)
    {
        UpdateActiveTool();
        OpenMenu(MoreToolsButton);
    }

    private void UpdateCommandDensity()
    {
        CopyCaption.Visibility = SaveCaption.Visibility = CommandsBar.ActualWidth < 780 ? Visibility.Collapsed : Visibility.Visible;
    }
    private void PropertiesClick(object sender, RoutedEventArgs e)
    {
        ToggleOptions(LayersPopup);
    }
    private void ToggleFocus()
    {
        Surface.FinishInlineText(true); CloseOptions(); EndPanning(); Surface.CancelGesture();
        _focusMode = !_focusMode;
        CommandsBar.Visibility = ToolIslandRow.Visibility = FooterBar.Visibility = StatusBar.Visibility = _focusMode ? Visibility.Collapsed : Visibility.Visible;
        FocusExit.Visibility = _focusMode ? Visibility.Visible : Visibility.Collapsed;
    }
    private void FocusClick(object sender, RoutedEventArgs e) => ToggleFocus();
    private void FitClick(object sender, RoutedEventArgs e) { _fit = true; FitImage(); }
    private void DelayChanged(object sender, SelectionChangedEventArgs e)
    {
        if (((ComboBox)sender).SelectedItem is ComboBoxItem item) int.TryParse(item.Tag?.ToString(), out _captureDelaySeconds);
        if (CaptureCaption != null)
            CaptureCaption.Text = L.Key("N141") + (_captureDelaySeconds == 0 ? "" : " · " + ((ComboBoxItem)DelayCombo.SelectedItem).Content);
    }
    private static void OpenMenu(FrameworkElement anchor, bool alignRight = false)
    {
        var menu = anchor.ContextMenu;
        menu.PlacementTarget = anchor;
        var room = PopupSizing.AvailableRoom(anchor) ?? new PopupSizing.Room(0, double.PositiveInfinity);
        double gap = alignRight ? 2 : 0;
        menu.MaxHeight = Math.Max(1, room.Height - gap);
        menu.Placement = PlacementMode.Custom;
        menu.CustomPopupPlacementCallback = (popup, target, _) => room.Place(popup, target, alignRight: alignRight, gap: gap);
        menu.IsOpen = true;
    }
    private void MoreMenuClick(object sender, RoutedEventArgs e) => OpenMenu(MoreMenuButton, alignRight: true);
    private void ImageMenuClick(object sender, RoutedEventArgs e) => OpenMenu(ImageMenuButton);
    private void ScreenshotTransformClick(object sender, RoutedEventArgs e)
    {
        try
        {
            SetTool(EditorTool.Select);
            if (!Surface.SelectScreenshotLayer()) return;
            Surface.Focus();
            SetStatus(L.Key("N152"));
        }
        catch (Exception ex) { ReportError(ex); }
    }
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
        foreach (var item in CaptureMenuButton.ContextMenu.Items.OfType<MenuItem>().Where(item => item.Tag is string))
            item.InputGestureText = App.Settings.Hotkeys.GetValueOrDefault((string)item.Tag) ?? "";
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
