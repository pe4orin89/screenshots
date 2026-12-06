using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots;

public partial class MainWindow
{
    private readonly WindowSession _windowSession;
    private readonly bool _isDetached;
    internal IReadOnlyList<ScreenshotTab> HostedTabs => _workspace.Tabs;
    internal bool SaveAllWindows() => _windowSession.Save();
    internal bool ReturnToMain() => !_isDetached || _windowSession.Return(this);
    internal sealed class WindowSession
    {
        private readonly List<MainWindow> _windows = new();
        private MainWindow? _lastActive;
        internal MainWindow Root => _windows[0];
        internal bool Exiting { get; private set; }
        internal IReadOnlyList<MainWindow> Windows => _windows;
        internal void Add(MainWindow window) { _windows.Add(window); window.Activated += (_, _) => _lastActive = window; }
        internal void Remove(MainWindow window) { _windows.Remove(window); if (_lastActive == window) _lastActive = null; }
        internal void RequestSave()
        {
            if (_windows.Count == 0 || Root._renderPreview || !Root._workspaceInitialized) return;
            Root._draftTimer.Stop(); Root._draftTimer.Start();
        }
        internal bool Save()
        {
            if (_windows.Count == 0) return true;
            Root._draftTimer.Stop();
            try
            {
                foreach (var window in _windows) window.SaveActiveTabState();
                var tabs = _windows.SelectMany(w => w._workspace.Tabs).ToList();
                if (tabs.Select(t => t.Id).Distinct().Count() != tabs.Count) throw new InvalidOperationException(L.T("Вкладка оказалась открыта в двух редакторах."));
                Guid? active = _lastActive?._workspace.Active?.Id ?? Root._workspace.Active?.Id ?? tabs.FirstOrDefault()?.Id;
                App.Store.Workspace.Save(tabs, active);
                foreach (var window in _windows) window.SetStatus(L.F("Вкладки сохранены: {0}", tabs.Count));
                return true;
            }
            catch (Exception ex) { if (App.Store != null) App.Store.Log(ex); foreach (var window in _windows) window.SetStatus(L.T("Не удалось сохранить вкладки: ") + ex.Message); return false; }
        }
        internal bool Move(MainWindow from, MainWindow to, IEnumerable<Guid> ids, int? insertionIndex = null)
        {
            from.CloseOptions(); to.CloseOptions();
            from.Surface.EndPropertyEdit(); to.Surface.EndPropertyEdit(); from.Surface.FinishInlineText(true); to.Surface.FinishInlineText(true);
            from.EndPanning(); to.EndPanning(); from.Surface.CancelGesture(); to.Surface.CancelGesture();
            from.SaveActiveTabState(); to.SaveActiveTabState();
            var requested = ids.ToHashSet(); var moved = from._workspace.Tabs.Where(t => requested.Contains(t.Id)).ToList();
            if (moved.Count == 0) return true;
            var beforeFrom = from._workspace.Tabs.ToList(); var beforeTo = to._workspace.Tabs.ToList(); Guid? activeFrom = from._workspace.Active?.Id, activeTo = to._workspace.Active?.Id;
            foreach (var tab in moved) from._workspace.Close(tab.Id);
            var ordered = beforeTo.ToList();
            ordered.InsertRange(Math.Clamp(insertionIndex ?? ordered.Count, 0, ordered.Count), moved);
            to._workspace.Restore(ordered, moved.Last().Id);
            from._workspaceInitialized = to._workspaceInitialized = true; from.PresentActiveTab(); to.PresentActiveTab();
            if (Save()) return true;
            from._workspace.Restore(beforeFrom, activeFrom); to._workspace.Restore(beforeTo, activeTo); from.PresentActiveTab(); to.PresentActiveTab(); return false;
        }
        internal bool Return(MainWindow from)
        {
            if (from == Root) return true;
            if (!Move(from, Root, from._workspace.Tabs.Select(t => t.Id).ToArray())) return false;
            foreach (var batch in from._closedTabs) Root.RememberClosed(batch); from._closedTabs.Clear(); Root.RenderTabs();
            return true;
        }
        internal void CloseChildren()
        {
            Exiting = true;
            foreach (var child in _windows.Skip(1).ToArray()) { if (child._renderPreview) child.DisposeRenderPreview(); else child.Close(); }
        }
    }
    private void InitializeWindowSession()
    {
        _windowSession.Add(this);
        ReturnWindowMenuItem.Visibility = _isDetached ? Visibility.Visible : Visibility.Collapsed;
        if (_isDetached) { TrayMenuItem.Header = L.T("Вернуть в основное окно"); HotkeyStatusText.Text = L.T("Дополнительное окно"); }
    }
    internal MainWindow? DetachTab(Guid id, bool show = true)
    {
        if (_windowSession.Exiting || _workspace.Tabs.All(t => t.Id != id)) return null;
        var child = new MainWindow(false, _renderPreview, _windowSession);
        if (!_windowSession.Move(this, child, new[] { id })) { child.DisposeUnusedWindow(); child.Close(); _windowSession.Remove(child); return null; }
        if (show && !_renderPreview)
        {
            child.Show();
            child.FocusActiveTabWindow();
        }
        return child;
    }
    private void FocusActiveTabWindow()
    {
        if (_windowSession.Exiting || !IsVisible) return;
        Activate();
        Surface.Focus();
    }
    private void DetachClick(object sender, RoutedEventArgs e) { if (_workspace.Active != null) DetachTab(_workspace.Active.Id); }
    private void ReturnWindowClick(object sender, RoutedEventArgs e) => Close();
    private void ReturnTab(Guid id)
    {
        if (!_isDetached) return;
        if (_windowSession.Move(this, _windowSession.Root, new[] { id }) && !_renderPreview) _windowSession.Root.RestoreWindow();
    }
    private void CloseEditor(CancelEventArgs args)
    {
        CloseOptions();
        Surface.EndPropertyEdit(); Surface.FinishInlineText(true);
        if (_isDetached)
        {
            var root = _windowSession.Root;
            if (!_windowSession.Exiting && !_windowSession.Return(this)) { args.Cancel = true; return; }
            DisposeUnusedWindow(); _windowSession.Remove(this);
            if (!_windowSession.Exiting && !_renderPreview) root.RestoreWindow();
            return;
        }
        foreach (var window in _windowSession.Windows) { window.Surface.EndPropertyEdit(); window.Surface.FinishInlineText(true); window.Surface.CancelGesture(); }
        if (!SaveWorkspaceNow()) { args.Cancel = true; Views.MessageDialog.Show(this, L.T("Не удалось сохранить вкладки. Окно оставлено открытым, чтобы сохранить вашу работу."), L.T("Сохранение вкладок"), MessageBoxButton.OK, MessageBoxImage.Warning); return; }
        if (!_exiting && App.Settings.CloseToTray && _tray != null) { args.Cancel = true; Hide(); return; }
        _windowSession.CloseChildren(); DisposeUnusedWindow();
        _hotkeys?.Dispose(); _tray?.ContextMenuStrip?.Dispose(); _tray?.Dispose();
        SystemEvents.SessionSwitch -= SessionChanged; SystemEvents.PowerModeChanged -= PowerChanged;
        Application.Current.Shutdown();
    }
    private void DisposeUnusedWindow() { SaveDrawingDefaultsNow(); _toolDefaultsTimer.Stop(); CloseOptions(); ThemeService.Changed -= UpdateAppearance; ColorPalette.Changed -= RefreshCanvasPalette; TextStyleService.Changed -= RefreshTextStyles; _draftTimer.Stop(); }
}
