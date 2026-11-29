using System;
using System.Windows;
using System.Windows.Threading;
using Screenshots.Models;

namespace Screenshots;

public partial class MainWindow
{
    private readonly DispatcherTimer _toolDefaultsTimer = new() { Interval = TimeSpan.FromMilliseconds(650) };
    private bool _toolDefaultsPending;
    private DrawingDefaults? _latestDrawingDefaults;
    private void InitializeDrawingDefaults()
    {
        ApplyTextStyleButton.Content = L.T("Применить к выделению");
        SharedColorsInput.Content = L.T("Общие цвета инструментов");
        SharedColorsInput.ToolTip = L.T("Общие цвет и заливка для новых объектов. Индивидуальные цвета сохраняются отдельно.");
        RememberToolStyleButton.Content = L.T("Запомнить для инструмента");
        RememberToolStyleButton.ToolTip = L.T("Запомнить оформление выделенного объекта для его инструмента");
        _toolDefaultsTimer.Tick += (_, _) => SaveDrawingDefaultsNow();
        _latestDrawingDefaults = Surface.ExportDrawingDefaults();
        Surface.DrawingDefaultsChanged += () =>
        {
            _latestDrawingDefaults = Surface.ExportDrawingDefaults();
            if (_renderPreview || _changingTab) return;
            _toolDefaultsPending = true; _toolDefaultsTimer.Stop(); _toolDefaultsTimer.Start(); QueueWorkspaceSave();
        };
    }
    private void SaveDrawingDefaultsNow()
    {
        _toolDefaultsTimer.Stop();
        if (!_toolDefaultsPending || _renderPreview) return;
        try { App.Settings.DrawingDefaults = (_latestDrawingDefaults ?? Surface.ExportDrawingDefaults()).Clone(); App.Store.SaveSettings(App.Settings); _toolDefaultsPending = false; }
        catch (Exception ex) { App.Store.Log(ex); SetStatus(L.T("Не удалось сохранить настройки инструментов: ") + ex.Message); }
    }
    private void SharedColorsChanged(object sender, RoutedEventArgs e)
    {
        if (_sync || Surface == null || Surface.SelectionCount > 0) return;
        Surface.SetSharedToolColors(SharedColorsInput.IsChecked == true); SyncProperties();
    }
    private void RememberToolStyleClick(object sender, RoutedEventArgs e)
    {
        Surface.FinishInlineText(true); Surface.RememberSelectedAppearance(); SyncProperties();
        SetStatus(L.T("Оформление запомнено для новых объектов этого инструмента"));
    }
    private void RefreshEditingScope()
    {
        bool selected = Surface.SelectionCount > 0;
        EditingScopeText.Text = selected ? L.T("Выбранный объект") : L.T("Настройки инструмента");
        SharedColorsInput.IsChecked = Surface.SharedToolColors; SharedColorsInput.IsEnabled = !selected;
        RememberToolStyleButton.IsEnabled = Surface.SelectionCount == 1;
        RefreshTextStyleActions();
    }
}
