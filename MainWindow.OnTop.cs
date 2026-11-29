using System;
using System.Windows;
using System.Windows.Interop;
using Screenshots.Services;

namespace Screenshots;

public partial class MainWindow
{
    private void InitializeOnTop()
    {
        Topmost = App.Settings.AlwaysOnTop; UpdateOnTopMenu();
        SourceInitialized += (_, _) => Native.SetAlwaysOnTop(new WindowInteropHelper(this).Handle, Topmost);
    }
    internal void SetEditorOnTop(bool enabled)
    {
        bool previous = Topmost; Topmost = enabled;
        IntPtr handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero && (!Native.SetAlwaysOnTop(handle, enabled) || Native.IsAlwaysOnTop(handle) != enabled))
        {
            Topmost = previous; EditorOnTopMenuItem.IsChecked = previous;
            throw new InvalidOperationException(L.T("Windows не разрешила закрепить окно поверх остальных."));
        }
        UpdateOnTopMenu();
        if (!_isDetached) { App.Settings.AlwaysOnTop = enabled; if (!_renderPreview) App.Store.SaveSettings(App.Settings); }
        SetStatus(enabled ? L.T("Редактор закреплён поверх остальных окон") : L.T("Закрепление редактора поверх окон отключено"));
    }
    private void UpdateOnTopMenu()
    {
        EditorOnTopMenuItem.IsChecked = Topmost;
        EditorOnTopMenuItem.Header = L.Key("X026") + (Topmost ? "  ✓" : "");
    }
    private void PinClick(object sender, RoutedEventArgs e)
    {
        try { SetEditorOnTop(!Topmost); } catch (Exception ex) { ReportError(ex); }
    }
}
