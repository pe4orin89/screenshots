using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots;

public partial class MainWindow
{
    private readonly ScreenshotWorkspace _workspace = new();
    private bool _changingTab, _workspaceInitialized;
    private sealed record ClosedTabs(System.Collections.Generic.List<ScreenshotTab> Tabs, Guid? Active);
    private readonly System.Collections.Generic.List<ClosedTabs> _closedTabs = new();

    internal void InitializeWorkspace()
    {
        try
        {
            if (App.Store.Workspace.HasState)
            {
                var restored = App.Store.Workspace.Load();
                if (TextStyleService.Remembered is { } style)
                    foreach (var tab in restored.Tabs.Where(t => t.State.ToolSettings == null)) tab.State = TextStyleService.WithDrawingDefaults(tab.State, style);
                _workspace.Restore(restored.Tabs, restored.ActiveId);
                _workspaceInitialized = true; PresentActiveTab();
                SetStatus(restored.Warnings.Count > 0 ? string.Join(" ", restored.Warnings) : L.F("Восстановлено вкладок: {0}", _workspace.Tabs.Count));
            }
            else if (App.Store.HasDraft)
            {
                var draft = App.Store.LoadDraft();
                if (draft != null) AddDocument(draft.Image, L.T("Восстановленный снимок"), draft.Objects, false, null, true);
                _workspaceInitialized = true;
            }
            else { _workspaceInitialized = true; PresentActiveTab(); }
        }
        catch (Exception ex)
        {
            App.Store.Log(ex); SetStatus(L.T("Не удалось восстановить вкладки: ") + ex.Message);
            RecoveryBanner.Visibility = App.Store.HasDraft ? Visibility.Visible : Visibility.Collapsed;
            RenderTabs();
        }
    }
    private void QueueWorkspaceSave()
    {
        if (!_workspaceInitialized || _changingTab || _renderPreview) return;
        _windowSession.RequestSave();
    }
    private void SaveActiveTabState()
    {
        if (_workspace.Active == null) return;
        _workspace.Active.State = Surface.ExportSession(includePreview: false);
        _workspace.Active.IsDirty = _dirty; _workspace.Active.Fit = _fit; _workspace.Active.Zoom = _zoom;
        if (Surface.Image != null && _viewport != null && CanvasScroll.ViewportWidth > 0) _workspace.Active.ViewCenter = ImageViewport.Center;
    }
    private bool SaveWorkspaceNow()
    {
        _draftTimer.Stop();
        if (!_workspaceInitialized) return true;
        return _windowSession.Save();
    }
    private void AddDocument(BitmapSource image, string name, IEnumerable<Annotation>? objects, bool addHistory, string? savedPath, bool dirty, bool forceNewTab = false, string? canvasColor = null)
    {
        CloseOptions();
        Surface.FinishInlineText(true);
        SaveActiveTabState(); _changingTab = true;
        try
        {
            Surface.CancelGesture(); Surface.SetDocument(image, objects, canvasColor);
            RestoreRememberedStyleDefaults();
            _documentName = name; _dirty = dirty; _fit = true; _zoom = 1;
            if (!forceNewTab && _workspace.Active is { IsEmpty: true } empty)
            {
                empty.State = Surface.ExportSession(); empty.Title = name; empty.IsDirty = dirty; empty.SavedPath = savedPath;
                empty.Fit = true; empty.Zoom = 1; empty.ViewCenter = null;
            }
            else _workspace.Add(Surface.ExportSession(), name, dirty, savedPath);
        }
        finally { _changingTab = false; }
        _workspaceInitialized = true;
        RecoveryBanner.Visibility = Visibility.Collapsed; SetTool(EditorTool.Select);
        UpdateDocumentDisplay(); RenderTabs(); SyncProperties(); QueueWorkspaceSave();
        Dispatcher.InvokeAsync(FitImage, DispatcherPriority.Loaded);
        if (addHistory && App.Settings.KeepHistory) App.Store.AddHistory(image, App.Settings.HistoryLimit);
        SetStatus(name + L.T(" · новая вкладка"));
    }
    private void AddTabClick(object sender, RoutedEventArgs e) => AddEmptyTab();
    private void AddEmptyTab()
    {
        Surface.FinishInlineText(true); EndPanning(); Surface.CancelGesture(); SaveActiveTabState();
        AddDocument(Screenshots.Services.ImageOperations.Render(1280, 720, dc => dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, 1280, 720))), TimedTabTitle(L.T("Эскиз "), DateTime.Now), null, false, null, false, true, "#FFFFFFFF");
        Surface.Focus();
        Dispatcher.InvokeAsync(() => AddTabButton.BringIntoView(), DispatcherPriority.Loaded);
        SetStatus(L.T("Новый эскиз · печатайте, рисуйте или вставьте изображение · Холст — изменить границы"));
    }
    private string TimedTabTitle(string prefix, DateTime time)
    {
        string caption = prefix + time.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
        string title = caption;
        for (int suffix = 2; _workspace.Tabs.Any(tab => tab.Title == title); suffix++) title = caption + " (" + suffix + ")";
        return title;
    }
    private void PresentActiveTab()
    {
        CloseOptions();
        _changingTab = true;
        try
        {
            if (_workspace.Active is ScreenshotTab tab)
            {
                Surface.RestoreSession(tab.State); _documentName = tab.Title; _dirty = tab.IsDirty; _fit = tab.Fit;
                ApplyZoom(tab.Zoom);
                UpdateActiveTool();
                Surface.Cursor = Surface.Tool == EditorTool.Select ? Cursors.Arrow : Cursors.Cross;
            }
            else
            {
                Surface.ClearDocument(); _documentName = L.T("Снимок"); _dirty = false; _fit = true;
                Surface.Tool = EditorTool.Select; ApplyZoom(1);
                UpdateActiveTool();
            }
        }
        finally { _changingTab = false; }
        UpdateDocumentDisplay(); RenderTabs(); SyncProperties();
        if (_fit) Dispatcher.InvokeAsync(FitImage, DispatcherPriority.Loaded);
    }
    private void ActivateTab(Guid id)
    {
        Surface.FinishInlineText(true);
        if (_workspace.Active?.Id == id) return;
        CloseOptions();
        Surface.Focus(); SaveActiveTabState();
        if (!_workspace.Activate(id)) return;
        PresentActiveTab(); QueueWorkspaceSave();
    }
    private void SwitchTab(int direction)
    {
        if (_workspace.Tabs.Count < 2) return;
        int index = _workspace.Tabs.ToList().FindIndex(t => t == _workspace.Active);
        int next = (index + direction + _workspace.Tabs.Count) % _workspace.Tabs.Count;
        ActivateTab(_workspace.Tabs[next].Id);
    }
    private void CloseTab(Guid id)
    {
        CloseOptions();
        Surface.FinishInlineText(true);
        Surface.Focus(); SaveActiveTabState();
        var tab = _workspace.Tabs.FirstOrDefault(t => t.Id == id);
        if (tab == null) return;
        SaveActiveTabState(); var previous = _workspace.Tabs.ToList(); Guid? active = _workspace.Active?.Id;
        RememberClosed(new ClosedTabs(new() { tab }, tab.Id));
        _workspace.Close(id); PresentActiveTab();
        if (!SaveWorkspaceNow()) { _closedTabs.RemoveAt(_closedTabs.Count - 1); _workspace.Restore(previous, active); PresentActiveTab(); SetStatus(L.T("Вкладка оставлена открытой: не удалось сохранить новое состояние.")); }
        else SetStatus(L.T("Вкладка закрыта · Ctrl+Shift+T — вернуть"));
    }
    private void ClearTabsClick(object sender, RoutedEventArgs e)
    {
        if (_workspace.Tabs.Count == 0) return;
        CloseOptions();
        Surface.FinishInlineText(true); Surface.Focus(); SaveActiveTabState();
        var previous = _workspace.Tabs.ToList(); Guid? active = _workspace.Active?.Id;
        RememberClosed(new ClosedTabs(previous, active));
        _workspace.Clear(); PresentActiveTab();
        if (!SaveWorkspaceNow()) { _closedTabs.RemoveAt(_closedTabs.Count - 1); _workspace.Restore(previous, active); PresentActiveTab(); SetStatus(L.T("Очистка отменена: не удалось сохранить состояние вкладок.")); }
        else SetStatus(L.T("Вкладки очищены · Ctrl+Shift+T — вернуть"));
    }
    private void RenderTabs()
    {
        if (!IsInitialized) return;
        TabsPanel.Children.Clear(); TabsCount.Text = L.T("СНИМКИ · ") + _workspace.Tabs.Count(t => !t.IsEmpty);
        ClearTabsButton.IsEnabled = _workspace.Tabs.Count > 0;
        TabsStrip.Visibility = !_focusMode ? Visibility.Visible : Visibility.Collapsed;
        RestoreClosedTabsButton.Visibility = _closedTabs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var tab in _workspace.Tabs)
        {
            bool active = tab == _workspace.Active;
            var chip = new Border
            {
                Background = (Brush)FindResource(active ? "SelectedBrush" : "CardAltBrush"),
                BorderBrush = (Brush)FindResource(active ? "SelectedBorderBrush" : "BorderBrush"),
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 4, 0),
                Height = 28, VerticalAlignment = VerticalAlignment.Center
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal }; chip.Child = row;
            var actions = new ContextMenu();
            var detach = new MenuItem { Header = L.T("Открыть в отдельном окне"), Icon = new Controls.ActionIcon { Kind = "window", Width = 16, Height = 16 } };
            detach.Click += (_, _) => DetachTab(tab.Id); actions.Items.Add(detach);
            if (_isDetached)
            {
                var back = new MenuItem { Header = L.T("Вернуть в основное окно"), Icon = new Controls.ActionIcon { Kind = "restore", Width = 16, Height = 16 } };
                back.Click += (_, _) => ReturnTab(tab.Id); actions.Items.Add(back);
            }
            chip.ContextMenu = actions;
            var title = new TextBlock { Text = (tab.IsDirty ? "• " : "") + tab.Title, FontSize = 11, MaxWidth = 170, TextTrimming = TextTrimming.CharacterEllipsis, Foreground = active ? (Brush)FindResource("TextBrush") : (Brush)FindResource("MutedBrush") };
            var select = new Button { Content = title, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Padding = new Thickness(8, 1, 6, 1), ToolTip = tab.SavedPath ?? tab.Title };
            select.Click += (_, _) => ActivateTab(tab.Id); row.Children.Add(select);
            TrackTabDrag(select, tab.Id);
            chip.Tag = tab.Id;
            var close = new Button { Content = "×", Style = (Style)FindResource("PopupCloseButton"), Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center, ToolTip = L.T("Закрыть вкладку · Ctrl+W") };
            close.Click += (_, _) => CloseTab(tab.Id); row.Children.Add(close); TabsPanel.Children.Add(chip);
            if (active) chip.Loaded += (_, _) => chip.BringIntoView();
        }
        TabsPanel.Children.Add(AddTabButton);
        DetachTabMenuItem.IsEnabled = _workspace.Active != null;
    }
    private void UpdateDocumentDisplay()
    {
        bool loaded = Surface.Image != null;
        if (_isDetached) Title = L.F("{0} — Скриншоты {1}", _documentName, App.DisplayVersion);
        EmptyState.Visibility = loaded ? Visibility.Collapsed : Visibility.Visible;
        EmptyTitle.Text = _workspace.Active?.IsEmpty == true ? L.T("Новая вкладка") : L.T("Место для ваших снимков");
        CanvasFrame.Visibility = loaded ? Visibility.Visible : Visibility.Collapsed;
        DimensionsStatus.Text = loaded ? $"{Surface.Image!.PixelWidth} × {Surface.Image.PixelHeight} px · {_zoom:P0}" : L.T("PNG · локально");
        UndoButton.IsEnabled = Surface.CanUndo; RedoButton.IsEnabled = Surface.CanRedo;
        CopyActionButton.IsEnabled = SaveActionButton.IsEnabled = ZoomCombo.IsEnabled = loaded;
        MoreToolsButton.IsEnabled = loaded;
        foreach (var button in _toolButtons.Values) button.IsEnabled = loaded;
        ResizeImageMenuItem.IsEnabled = RotateImageMenuItem.IsEnabled = RecognizeImageMenuItem.IsEnabled
            = EraseImageMenuItem.IsEnabled = ReplaceImageTextMenuItem.IsEnabled = SaveImageAsMenuItem.IsEnabled
            = CanvasSizeMenuItem.IsEnabled = CanvasBoundsMenuItem.IsEnabled = loaded;
        ScreenshotTransformMenuItem.IsEnabled = loaded && (Surface.CanvasColor == null || Surface.Objects.Any(a => a.Tool == EditorTool.Image));
    }
    private void MarkActiveSaved(string path)
    {
        _dirty = false;
        if (_workspace.Active != null)
        {
            _workspace.Active.IsDirty = false; _workspace.Active.SavedPath = path;
            _workspace.Active.Title = System.IO.Path.GetFileName(path); _documentName = _workspace.Active.Title;
        }
        RenderTabs(); QueueWorkspaceSave();
    }
    private void RememberClosed(ClosedTabs batch) { _closedTabs.Add(batch); if (_closedTabs.Count > 10) _closedTabs.RemoveAt(0); }
    private void RestoreClosedTabs()
    {
        if (_closedTabs.Count == 0) return;
        Surface.FinishInlineText(true); SaveActiveTabState(); var batch = _closedTabs[^1]; _closedTabs.RemoveAt(_closedTabs.Count - 1);
        var combined = _workspace.Tabs.Concat(batch.Tabs.Where(t => _workspace.Tabs.All(existing => existing.Id != t.Id))).ToList();
        _workspace.Restore(combined, batch.Active); PresentActiveTab();
        if (SaveWorkspaceNow()) SetStatus(L.T("Закрытые вкладки восстановлены"));
    }
    private void RestoreClosedTabsClick(object sender, RoutedEventArgs e) => RestoreClosedTabs();
}
