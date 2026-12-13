using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots;

public partial class MainWindow : Window
{
    private HotkeyService? _hotkeys;
    private System.Windows.Forms.NotifyIcon? _tray;
    private readonly DispatcherTimer _draftTimer = new() { Interval = TimeSpan.FromMilliseconds(1200) };
    private readonly bool _startInTray;
    private readonly bool _renderPreview;
    private bool _sync = true, _capturing, _exiting, _dirty, _fit = true;
    private double _zoom = 1;
    private EditorTool _colourTargetTool = EditorTool.Arrow;
    private string _documentName = L.T("Снимок");
    private readonly Dictionary<EditorTool, ToggleButton> _toolButtons = new();
    private static readonly (EditorTool Tool, string Symbol, string Label, string Key)[] Tools =
    {
        (EditorTool.Select, "↖", L.T("Выбрать объект"), "V"), (EditorTool.RegionSelect, "▧", L.T("Выделить область для копирования"), "S"), (EditorTool.Arrow, "↗", L.T("Стрелка"), "A"),
        (EditorTool.Line, "╱", L.T("Линия"), "L"), (EditorTool.Rectangle, "□", L.T("Прямоугольник"), "R"),
        (EditorTool.Ellipse, "○", L.T("Эллипс"), "E"), (EditorTool.Pen, "✎", L.T("Перо"), "P"),
        (EditorTool.Highlight, "▰", L.T("Маркер"), "H"), (EditorTool.Text, "T", L.T("Текст"), "T"),
        (EditorTool.Pixelate, "▦", L.T("Пикселизация"), "B"), (EditorTool.Blur, "◍", L.T("Размытие"), ""),
        (EditorTool.Step, "①", L.T("Номера шагов"), "N"), (EditorTool.Spotlight, "◐", L.T("Затемнение"), ""),
        (EditorTool.Magnify, "⊕", L.T("Лупа"), ""), (EditorTool.Crop, "⌗", L.T("Обрезать"), "C"),
        (EditorTool.Eyedropper, "⌖", L.T("Пипетка"), "I"), (EditorTool.RemoveStrip, "⊟", L.T("Удалить полосу"), ""),
        (EditorTool.ProcessBlock, "▤", L.T("Блок процесса"), "D"),
        (EditorTool.ProcessConnector, "↳", L.T("Связь блоков"), "")
    };
    internal static IReadOnlyList<(EditorTool Tool, string Symbol, string Label, string Key)> EditorTools => Tools;

    public MainWindow(bool startInTray) : this(startInTray, false) { }
    internal MainWindow(bool startInTray, bool renderPreview) : this(startInTray, renderPreview, null) { }
    private MainWindow(bool startInTray, bool renderPreview, WindowSession? session)
    {
        _startInTray = startInTray; _renderPreview = renderPreview; _isDetached = session != null; _windowSession = session ?? new WindowSession();
        AppTheme.Apply(this);
        InitializeComponent();
        InitializeOnTop();
        Title = L.F("Скриншоты {0} — редактор снимков", App.DisplayVersion);
        Width = Math.Min(Width, Math.Max(MinWidth, SystemParameters.WorkArea.Width - 28));
        Height = Math.Min(Height, Math.Max(MinHeight, SystemParameters.WorkArea.Height - 28));
        InitializeTools();
        CommandsBar.SizeChanged += (_, _) => UpdateCommandDensity();
        OptionsBar.SizeChanged += (_, _) => PositionToolIsland();
        FontInput.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(f => f).ToList();
        FontInput.SelectedItem = "Segoe UI";
        InitializeTextStyles();
        Surface.DocumentChanged += DocumentChanged;
        Surface.SelectionChanged += () => { SyncProperties(); QueueWorkspaceSave(); };
        bool dirtyBeforeText = false;
        Surface.TextEditingStarted += () => dirtyBeforeText = _dirty;
        Surface.TextEditingEnded += changed => { if (!changed) { _dirty = dirtyBeforeText; if (_workspace.Active != null) _workspace.Active.IsDirty = _dirty; RenderTabs(); QueueWorkspaceSave(); } };
        Surface.TextEditRequested += () => Surface.BeginInlineText();
        Surface.ColorPicked += color => { SetTool(_colourTargetTool); ColorInput.ColorHex = color; ApplyColor(color, false); SetStatus(L.T("Цвет скопирован в параметры: ") + color); };
        _draftTimer.Tick += (_, _) => SaveDraftNow();
        if (!renderPreview)
        {
            SourceInitialized += (_, _) =>
            {
                if (_isDetached) return;
                Native.MarkEditorWindow(new WindowInteropHelper(this).Handle);
                _hotkeys = new HotkeyService(new WindowInteropHelper(this).Handle);
                _hotkeys.Triggered += action => Dispatcher.InvokeAsync(async () => await CaptureAsync(action, true));
                RegisterHotkeys();
            };
            Loaded += (_, _) =>
            {
                if (_isDetached) { PresentActiveTab(); return; }
                InitializeTray();
                ZoomCombo.SelectedIndex = 0;
                InitializeWorkspace();
                if (_startInTray) Hide();
            };
            Closing += OnClosing;
            if (!_isDetached) { SystemEvents.SessionSwitch += SessionChanged; SystemEvents.PowerModeChanged += PowerChanged; }
        }
        InitializeOptions(); InitializeDrawingDefaults();
        _sync = false; SetTool(EditorTool.Select); SyncProperties(); InitializeAppearance(); InitializeCanvasInput();
        InitializeWindowSession();
        InitializePrototype();
    }
    private void SetTool(EditorTool tool)
    {
        _prototypeSelection = null;
        if (tool == EditorTool.Eyedropper && Surface.Selected is { } picked && DrawingDefaults.EditableTools.Contains(picked.Tool)) _colourTargetTool = picked.Tool;
        else if (DrawingDefaults.EditableTools.Contains(tool)) _colourTargetTool = tool;
        Surface.FinishInlineText(true);
        CloseOptions(); Surface.CancelGesture(); Surface.Tool = tool;
        if (tool != EditorTool.RegionSelect) Surface.ClearRegionSelection();
        if (tool != EditorTool.Select && Surface.SelectionCount > 0) Surface.Select(null);
        UpdateActiveTool();
        Surface.Cursor = tool == EditorTool.Select ? Cursors.Arrow : Cursors.Cross;
        if (tool == EditorTool.RemoveStrip) SetStatus(L.T("Выделите удаляемую полосу. Результат объединит слои; действие можно отменить."));
        else if (tool != EditorTool.CanvasResize) SetStatus(tool == EditorTool.Select ? L.T("Ctrl+щелчок / рамка — несколько объектов · Пробел или средняя кнопка — двигать холст") : Tools.First(t => t.Tool == tool).Label + (tool == EditorTool.Text ? L.T(": нажмите на холст и печатайте · Ctrl+Enter — готово · Esc — отмена") : Controls.DrawingSurface.IsDragTool(tool) ? L.T(" · щелчок — выбрать, протягивание — рисовать") : ""));
        SyncProperties();
    }
    private void RegisterHotkeys()
    {
        if (_hotkeys == null) return;
        _hotkeys.Register(App.Settings.Hotkeys);
        int working = _hotkeys.Statuses.Count(s => s.Registered), enabled = _hotkeys.Statuses.Count(s => !string.IsNullOrWhiteSpace(s.Gesture));
        HotkeyStatusText.Text = L.F("Клавиши: {0}/{1}", working, enabled);
        HotkeyStatusText.Foreground = working == enabled ? (Brush)FindResource("AccentBrush") : Brushes.Orange;
        HotkeyStatusText.ToolTip = string.Join("\n", _hotkeys.Statuses.Select(s => HotkeyService.Actions[s.Action] + ": " + s.Gesture + " — " + s.Message));
        EmptyHotkey.Text = App.Settings.Hotkeys.TryGetValue("region", out string? value) ? value : "";
    }
    private void SessionChanged(object sender, SessionSwitchEventArgs e) { if (e.Reason == SessionSwitchReason.SessionUnlock) Dispatcher.InvokeAsync(RegisterHotkeys); }
    private void PowerChanged(object sender, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) Dispatcher.InvokeAsync(RegisterHotkeys); }
    private void InitializeTray()
    {
        var menu = new ThemedTrayMenu();
        menu.Items.Add(L.T("Сделать снимок"), null, (_, _) => Dispatcher.InvokeAsync(async () => await CaptureAsync("region")));
        menu.Items.Add(L.T("Открыть редактор"), null, (_, _) => Dispatcher.InvokeAsync(RestoreWindow));
        menu.Items.Add(L.T("Настройки"), null, (_, _) => Dispatcher.InvokeAsync(() => { RestoreWindow(); ShowSettings(); }));
        _themeTrayItem = new System.Windows.Forms.ToolStripMenuItem(L.T("Тема: ") + ThemeService.CurrentName, null, (_, _) => Dispatcher.InvokeAsync(ToggleTheme)); menu.Items.Add(_themeTrayItem);
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add(L.T("Выйти"), null, (_, _) => Dispatcher.InvokeAsync(ExitApplication));
        _tray = new System.Windows.Forms.NotifyIcon { Text = L.T("Скриншоты — локальный редактор"), Icon = AppIcon.Create(), Visible = true, ContextMenuStrip = menu };
        _tray.DoubleClick += (_, _) => Dispatcher.InvokeAsync(RestoreWindow);
        menu.ApplyTheme();
    }
    private void RestoreWindow() { Show(); if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate(); }
    private void OnClosing(object? sender, CancelEventArgs args)
    {
        CloseEditor(args);
    }
    private void ExitApplication() { _exiting = true; Close(); }
    private void SetStatus(string text) => StatusText.Text = text;
    private void DocumentChanged()
    {
        if (_changingTab) return;
        _dirty = true;
        if (_workspace.Active != null) { bool wasDirty = _workspace.Active.IsDirty; _workspace.Active.IsDirty = true; if (!wasDirty) RenderTabs(); }
        UpdateDocumentDisplay(); QueueWorkspaceSave(); SyncProperties();
        if (Surface.Image != null && _viewportImageSize != new Size(Surface.Width, Surface.Height)) { if (_fit) FitImage(); else ApplyZoom(_zoom); }
    }
    private void SaveDraftNow()
    {
        SaveWorkspaceNow();
    }
    private void LoadDocument(BitmapSource image, string name, IEnumerable<Annotation>? objects = null, bool addHistory = false, string? savedPath = null, bool dirty = true, bool forceNewTab = false, string? canvasColor = null)
    {
        AddDocument(image, name, objects, addHistory, savedPath, dirty, forceNewTab, canvasColor);
    }
    private async Task CaptureAsync(string kind, bool fromHotkey = false)
    {
        if (_capturing || !IsEnabled) return;
        if (kind is not ("region" or "window" or "monitor" or "all" or "last")) return;
        _capturing = true;
        IntPtr foreground = Native.GetForegroundWindow(); Point cursor = Native.CursorPosition;
        int delay = _captureDelaySeconds;
        bool hiddenForCapture = !fromHotkey && IsVisible, completed = false;
        if (!fromHotkey) Hide();
        try
        {
            await Task.Delay(220 + delay * 1000);
            Rect desktop = Native.VirtualDesktop;
            Rect rectangle;
            var screenshot = Native.Capture(desktop);
            Rect? last = kind == "last" ? App.Settings.LastRegion : null;
            if (kind == "last" && (last is not Rect area || area.Width < 2 || area.Height < 2 || !desktop.Contains(area)
                || !System.Windows.Forms.Screen.AllScreens.Any(screen => new Rect(screen.Bounds.X, screen.Bounds.Y, screen.Bounds.Width, screen.Bounds.Height).IntersectsWith(area))))
                kind = "region";
            if (kind == "last") rectangle = last!.Value;
            else if (kind == "monitor") { var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)cursor.X, (int)cursor.Y)).Bounds; rectangle = new Rect(screen.X, screen.Y, screen.Width, screen.Height); }
            else if (kind == "all") rectangle = desktop;
            else if (kind == "window" && fromHotkey) rectangle = Native.WindowBounds(foreground);
            else
            {
                var overlay = new CaptureOverlay(screenshot, desktop, kind == "window");
                if (overlay.ShowDialog() != true || overlay.SelectedRegion == null) return;
                rectangle = overlay.SelectedRegion.Value;
            }
            rectangle.Intersect(desktop);
            if (rectangle.IsEmpty || rectangle.Width < 2 || rectangle.Height < 2) throw new InvalidOperationException(L.T("Область недоступна. Возможно, расположение мониторов изменилось."));
            var crop = new Int32Rect((int)(rectangle.X - desktop.X), (int)(rectangle.Y - desktop.Y), (int)rectangle.Width, (int)rectangle.Height);
            BitmapSource image = new CroppedBitmap(screenshot, crop); image.Freeze();
            if (kind == "region") { App.Settings.LastRegion = rectangle; App.Store.SaveSettings(App.Settings); }
            LoadDocument(image, TimedTabTitle(L.T("Снимок "), DateTime.Now), addHistory: true); completed = true;
        }
        catch (Exception ex) { ReportError(ex); }
        finally { _capturing = false; if (!_exiting && (completed || hiddenForCapture)) RestoreWindow(); }
    }
    private async void CaptureClick(object sender, RoutedEventArgs e) => await CaptureAsync("region");
    private void CaptureMenuClick(object sender, RoutedEventArgs e) { UpdateCaptureMenu(); OpenMenu(CaptureMenuButton); }
    private async void CaptureMenuItemClick(object sender, RoutedEventArgs e) => await CaptureAsync(((MenuItem)sender).Tag.ToString()!);
    private void OpenClick(object sender, RoutedEventArgs e) => OpenImage();
    private void OpenImage()
    {
        var dialog = new OpenFileDialog { Filter = L.T("Изображения и проекты|*.png;*.jpg;*.jpeg;*.bmp;*.shot|Изображения|*.png;*.jpg;*.jpeg;*.bmp|Проект снимка|*.shot|Все файлы|*.*"), Multiselect = true };
        if (dialog.ShowDialog(this) == true) foreach (string path in dialog.FileNames) OpenPath(path);
    }
    private void OpenPath(string path)
    {
        try
        {
            if (Path.GetExtension(path).Equals(".shot", StringComparison.OrdinalIgnoreCase)) { var project = ProjectFile.Load(path); LoadDocument(project.Image, Path.GetFileName(path), project.Objects, savedPath: path, dirty: false, canvasColor: project.CanvasColor); }
            else LoadDocument(Storage.LoadImage(path), Path.GetFileName(path), savedPath: path, dirty: false, addHistory: true);
        }
        catch (Exception ex) { ReportError(ex); }
    }
    private void FilesDropped(object sender, DragEventArgs e) { if (e.Data.GetData(DataFormats.FileDrop) is string[] files) foreach (string path in files) OpenPath(path); }
    private void PasteClick(object sender, RoutedEventArgs e) => PasteImage();
    private void PasteImage(bool newTab = false)
    {
        try
        {
            if (Clipboard.ContainsData(EditorClipboard.Format) && Clipboard.GetData(EditorClipboard.Format) is object copied)
            {
                if (TryPasteEditableData(copied, newTab)) return;
            }
            var image = Clipboard.GetImage();
            if (image != null)
            {
                if (!newTab && Surface.Image != null)
                {
                    Surface.PasteImage(image);
                    SetTool(EditorTool.Select);
                    if (App.Settings.KeepHistory) App.Store.AddHistory(image, App.Settings.HistoryLimit);
                    SetStatus(L.T("Изображение вставлено отдельным объектом"));
                }
                else InsertClipboardDocument(image, newTab);
            }
            else SetStatus(L.T("В буфере обмена нет изображения"));
        }
        catch (Exception ex) { ReportError(ex); }
    }
    internal void InsertClipboardDocument(BitmapSource image, bool forceNewTab = false)
    {
        LoadDocument(ImageOperations.Resize(image, image.PixelWidth, image.PixelHeight), L.T("Из буфера обмена"), addHistory: true, forceNewTab: forceNewTab);
    }
    private async Task CopyImageAsync()
    {
        Surface.FinishInlineText(true);
        if (Surface.Image == null) { SetStatus(L.T("Сначала сделайте снимок")); return; }
        var selection = Surface.CopySelection();
        using var package = EditorClipboard.Package(selection, Surface.SelectionCount > 0 || !Surface.RegionSelection.IsEmpty ? Surface.RenderBitmap() : selection.Image);
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try { package.Rewind(); Clipboard.SetDataObject(package.Data, true); SetStatus(selection.EditableObjects.Count > 0 ? L.T("В редакторе — выделение, в других приложениях — весь снимок") : L.T("Снимок скопирован в буфер обмена")); return; }
            catch (System.Runtime.InteropServices.ExternalException) when (attempt < 4) { await Task.Delay(90); }
        }
    }
    private async void CopyClick(object sender, RoutedEventArgs e) { try { await CopyImageAsync(); } catch (Exception ex) { ReportError(ex); } }
    private bool SaveImage(bool saveAs = false)
    {
        Surface.FinishInlineText(true); Surface.CancelGesture();
        if (Surface.Image == null) { SetStatus(L.T("Сначала сделайте снимок")); return false; }
        if (!saveAs && DirectSavePath() is string path) return SaveToPath(path);
        string folder = Directory.Exists(App.Settings.SaveDirectory) ? App.Settings.SaveDirectory : Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        string stem = L.T("Снимок_") + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"), name = stem;
        for (int suffix = 2; new[] { ".png", ".jpg", ".jpeg", ".shot" }.Any(extension => File.Exists(Path.Combine(folder, name + extension))); suffix++) name = stem + " (" + suffix + ")";
        var dialog = new SaveFileDialog { Filter = L.T("PNG — без потерь|*.png|JPEG — компактный файл|*.jpg;*.jpeg|Редактируемый проект|*.shot"), FilterIndex = App.Settings.DefaultFormat == "JPEG" ? 2 : 1, FileName = name, AddExtension = true, DefaultExt = App.Settings.DefaultFormat == "JPEG" ? ".jpg" : ".png" };
        if (Directory.Exists(folder)) dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) != true) return false;
        return SaveToPath(dialog.FileName);
    }
    internal string? DirectSavePath()
    {
        string? path = _workspace.Active?.SavedPath;
        if (path == null || Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".shot")) return null;
        string? directory = Path.GetDirectoryName(path);
        if (directory == null || !Directory.Exists(directory)) return null;
        bool history = Path.GetFullPath(directory).Equals(App.Store.HistoryDirectory, StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(directory).Equals("history", StringComparison.OrdinalIgnoreCase) &&
            File.Exists(Path.Combine(App.Store.HistoryDirectory, Path.GetFileName(path)));
        return history ? null : path;
    }
    private bool SaveToPath(string path)
    {
        try
        {
            DocumentOutput.Save(path, Surface.Snapshot(), Surface.RenderBitmap, App.Settings.JpegQuality);
            App.Settings.SaveDirectory = Path.GetDirectoryName(path)!; App.Store.SaveSettings(App.Settings);
            MarkActiveSaved(path); SetStatus(L.T("Сохранено: ") + path); return true;
        }
        catch (Exception ex) { ReportError(ex); return false; }
    }
    private void SaveClick(object sender, RoutedEventArgs e) => SaveImage();
    private void UndoClick(object sender, RoutedEventArgs e) { CloseOptions(); Surface.Undo(); }
    private void RedoClick(object sender, RoutedEventArgs e) { CloseOptions(); Surface.Redo(); }
    private void RotateClick(object sender, RoutedEventArgs e) { try { Surface.Rotate(); if (_fit) FitImage(); } catch (Exception ex) { ReportError(ex); } }
    private void ResizeClick(object sender, RoutedEventArgs e)
    {
        if (Surface.Image == null) return;
        var dialog = new ResizeDialog(Surface.Image.PixelWidth, Surface.Image.PixelHeight) { Owner = this };
        if (dialog.ShowDialog() == true) { try { Surface.ResizeImage(dialog.ImageWidth, dialog.ImageHeight); if (_fit) FitImage(); } catch (Exception ex) { ReportError(ex); } }
    }
    private void DuplicateClick(object sender, RoutedEventArgs e) => Surface.DuplicateSelected();
    private void DeleteClick(object sender, RoutedEventArgs e) => Surface.DeleteSelected();
    private void LayerUpClick(object sender, RoutedEventArgs e) => Surface.ReorderSelected(1);
    private void LayerDownClick(object sender, RoutedEventArgs e) => Surface.ReorderSelected(-1);
    private async void OcrClick(object sender, RoutedEventArgs e)
    {
        if (Surface.Image == null) return;
        var button = (Control)sender; button.IsEnabled = false; SetStatus(L.T("Распознаю текст локально…"));
        try { string text = await OcrService.RecognizeAsync(Surface.RenderBitmap(), App.Store.CacheDirectory); new TextResultWindow(text) { Owner = this }.ShowDialog(); SetStatus(L.T("Распознавание завершено")); }
        catch (Exception ex) { ReportError(ex); } finally { button.IsEnabled = true; }
    }
    private void StitchClick(object sender, RoutedEventArgs e)
    {
        var dialog = new StitchWindow { Owner = this };
        if (dialog.ShowDialog() == true && dialog.Result != null) LoadDocument(dialog.Result, L.T("Склейка изображений"), addHistory: true);
    }
    private void HistoryClick(object sender, RoutedEventArgs e)
    {
        var dialog = new HistoryWindow(App.Store) { Owner = this };
        if (dialog.ShowDialog() == true && dialog.SelectedPath is string path)
        {
            try { OpenHistoryCopy(path); }
            catch (Exception ex) { ReportError(ex); }
        }
    }
    internal void OpenHistoryCopy(string path)
        => LoadDocument(Storage.LoadImage(path), TimedTabTitle(L.T("Снимок "), File.GetLastWriteTime(path)), dirty: false);
    private void SettingsClick(object sender, RoutedEventArgs e) => ShowSettings();
    private void HotkeyStatusClick(object sender, MouseButtonEventArgs e) => ShowSettings();
    private void ShowSettings()
    {
        var dialog = new SettingsWindow(_hotkeys?.Statuses ?? new()) { Owner = this };
        if (dialog.ShowDialog() == true) { RegisterHotkeys(); UpdateCaptureMenu(); SetStatus(App.Settings.Language != L.CurrentId ? L.T("Настройки сохранены. Для смены языка перезапустите приложение.") : L.T("Настройки сохранены. Статус горячих клавиш — внизу окна.")); }
    }
    private void TrayClick(object sender, RoutedEventArgs e) { if (_isDetached) Close(); else Hide(); }
    private void RestoreDraftClick(object sender, RoutedEventArgs e)
    {
        try { var draft = App.Store.LoadDraft(); if (draft != null) LoadDocument(draft.Image, L.T("Восстановленный черновик"), draft.Objects); }
        catch (Exception ex) { ReportError(ex); }
    }
    private void DismissRecoveryClick(object sender, RoutedEventArgs e) => RecoveryBanner.Visibility = Visibility.Collapsed;
    private void SyncProperties()
    {
        if (_sync || _changingTab || !IsInitialized) return;
        _sync = true;
        var a = Surface.Selected ?? Surface.CurrentStyle;
        var appearance = ToolAppearance.From(a);
        ColorInput.ColorHex = a.Tool == EditorTool.ProcessConnector ? Surface.CurrentStyle.Color : appearance.Color; FillInput.ColorHex = appearance.Fill; ConnectorColorInput.ColorHex = a.Tool == EditorTool.ProcessConnector ? a.Color : a.ConnectorColor ?? Surface.CurrentStyle.ConnectorColor ?? a.Color; ThicknessInput.Value = Math.Clamp(a.Thickness * AnnotationTransforms.Scale(a), ThicknessInput.Minimum, ThicknessInput.Maximum);
        FontInput.Text = a.FontFamily; FontSizeInput.Text = (a.FontSize * AnnotationTransforms.FontScale(a)).ToString("0.#", CultureInfo.InvariantCulture);
        BoldInput.IsChecked = a.Bold; ItalicInput.IsChecked = a.Italic; OutlineInput.IsChecked = a.Tool == EditorTool.Step ? a.StepOutlineEnabled == true : a.TextOutline;
        AutoFitTextInput.IsChecked = a.AutoFitText; MagnificationInput.Value = a.Magnification;
        ArrowCurveInput.Value = Math.Clamp(a.ArrowCurve, -1, 1);
        ArrowRoundnessInput.Value = Math.Clamp(a.ArrowRoundness, 0, 1);
        UpdatePropertySections(a);
        ObjectsList.Items.Clear();
        foreach (var obj in Surface.Objects)
        {
            string label = obj.Tool == EditorTool.Image ? L.T("Фрагмент изображения") : obj.Tool == EditorTool.ProcessConnector ? L.T("Связь блоков") : Tools.FirstOrDefault(t => t.Tool == obj.Tool).Label ?? obj.Tool.ToString();
            if (obj.Tool == EditorTool.Text) label = L.T("Текст: ") + obj.Text.Replace("\n", " ");
            var item = new ListBoxItem { Content = label, Tag = obj, FontSize = 11 };
            ObjectsList.Items.Add(item); if (Surface.IsSelected(obj)) ObjectsList.SelectedItems.Add(item);
        }
        EditTextReplacementButton.Visibility = Surface.SelectedTextReplacement() == null ? Visibility.Collapsed : Visibility.Visible;
        var size = Surface.SelectionSize;
        ObjectTransformOptions.Visibility = Surface.SelectionCount == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (Surface.SelectionCount > 0) { ObjectWidthInput.Text = Math.Round(size.Width).ToString(CultureInfo.InvariantCulture); ObjectHeightInput.Text = Math.Round(size.Height).ToString(CultureInfo.InvariantCulture); ObjectAngleInput.Text = Surface.SelectionAngle.ToString("0.#", CultureInfo.InvariantCulture); }
        UpdateTopOptions(Surface.Selected?.Tool ?? Surface.Tool);
        _sync = false;
    }
    private void ObjectSelected(object sender, SelectionChangedEventArgs e) { if (!_sync) Surface.SelectMany(ObjectsList.SelectedItems.OfType<ListBoxItem>().Select(i => (Annotation)i.Tag)); }
    private void FontChanged(object sender, SelectionChangedEventArgs e) { if (!_sync && FontInput.SelectedItem is string font) Surface.UpdateSelected(a => a.FontFamily = font); }
    private void FontCommit(object sender, KeyboardFocusChangedEventArgs e)
    {
        string font = FontInput.Text.Trim();
        if (!_sync && TextOptionsPopup.IsOpen && font.Length > 0 && font != (Surface.Selected ?? Surface.CurrentStyle).FontFamily)
            Surface.UpdateSelected(a => a.FontFamily = font);
    }
    private void FontSizeCommit(object sender, KeyboardFocusChangedEventArgs e) => ApplyFontSize();
    private void FontSizeKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { ApplyFontSize(); e.Handled = true; } }
    private void ApplyFontSize()
    {
        if (_sync || !TextOptionsPopup.IsOpen || !double.TryParse(FontSizeInput.Text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double size) || size is < 6 or > 600 || !double.IsFinite(size)) return;
        var annotation = Surface.Selected ?? Surface.CurrentStyle;
        if (Math.Abs(annotation.FontSize * AnnotationTransforms.FontScale(annotation) - size) >= .05)
            Surface.UpdateSelected(a => a.FontSize = size / AnnotationTransforms.FontScale(a));
    }
    private void ThicknessChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!_sync && Surface != null) Surface.SetStrokeThickness(e.NewValue); }
    private void MagnificationChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!_sync && Surface != null) { double value = e.NewValue; Surface.UpdateSelected(a => a.Magnification = value); } }
    private void ArrowCurveChanged(object sender, RoutedPropertyChangedEventArgs<double> e) { if (!_sync && Surface != null) { double value = e.NewValue; Surface.UpdateSelected(a => { a.ArrowCurve = value; a.ArrowControl1 = a.ArrowControl2 = null; }); } }
    private void StraightenArrowClick(object sender, RoutedEventArgs e) => Surface.UpdateSelected(a => { a.ArrowCurve = 0; a.ArrowControl1 = a.ArrowControl2 = null; });
    private void TextOptionsChanged(object sender, RoutedEventArgs e)
    {
        if (_sync || !IsInitialized) return;
        Surface.UpdateSelected(a =>
        {
            a.Bold = BoldInput.IsChecked == true;
            if (ReferenceEquals(sender, BoldInput)) a.FontWeightOverride = null;
            a.Italic = ItalicInput.IsChecked == true;
            if (a.Tool == EditorTool.Step)
            {
                if (ReferenceEquals(sender, OutlineInput))
                {
                    a.TextOutline = OutlineInput.IsChecked == true;
                    a.StepOutlineEnabled = a.TextOutline;
                }
            }
            else a.TextOutline = OutlineInput.IsChecked == true;
        });
    }
    private void ApplyColor(string value, bool fill)
    {
        try
        {
            string hex = ((Color)ColorConverter.ConvertFromString(value)).ToString();
            bool Same(Annotation a) { var appearance = ToolAppearance.From(a); return ((Color)ColorConverter.ConvertFromString(fill ? appearance.Fill : appearance.Color)).ToString() == hex; }
            if ((Surface.SelectionCount == 0 && !Same(Surface.CurrentStyle)) || Surface.SelectedObjects.Any(a => !Same(a))) Surface.UpdateSelected(a => { if (fill) a.Fill = hex; else a.Color = hex; });
            SyncProperties();
        }
        catch { SetStatus(L.T("Введите цвет в формате #RRGGBB или #AARRGGBB")); }
    }
    private void StyleSelected(object sender, SelectionChangedEventArgs e)
    {
        RefreshTextStyleActions();
        if (_sync || _syncTextStyles || StylesInput.SelectedItem is not SavedTextStyle style) return;
        try { TextStyleService.RememberSelection(style.Id); UseSavedStyleDefaults(style); }
        catch (Exception ex) { ReportError(ex); }
    }
    private void SaveStyleClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Surface.EndPropertyEdit(); Surface.FinishInlineText(true);
            var draft = Surface.CaptureStyleSet(TextStyleService.SuggestName((StylesInput.SelectedItem as SavedTextStyle)?.Name ?? L.T("Мой стиль")));
            var prompt = new StyleEditorDialog(draft, true) { Owner = this }; CloseOptions();
            if (prompt.ShowDialog() != true || prompt.SavedStyle is not { } style) return;
            UseSavedStyleDefaults(style); SetStatus(L.T("Стиль сохранён"));
        }
        catch (Exception ex) { ReportError(ex); }
    }
    private void ApplyZoom(double zoom)
    {
        ZoomAround(zoom, !_fit ? _workspace.Active?.ViewCenter : null);
    }
    private void FitImage()
    {
        if (Surface?.Image == null || CanvasScroll.ActualWidth <= 0 || CanvasScroll.ActualHeight <= 0 || !_fit) return;
        ApplyZoom(Math.Min(1, Math.Min(Math.Max(1, CanvasScroll.ActualWidth - 62) / Surface.Image.PixelWidth, Math.Max(1, CanvasScroll.ActualHeight - 24) / Surface.Image.PixelHeight)));
    }
    private void WorkspaceSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_viewportChanging) return;
        if (Surface?.Image == null) { PositionToolIsland(); return; }
        if (_fit) FitImage(); else ApplyZoom(_zoom);
    }
    private void ZoomChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_sync && ZoomCombo.SelectedItem is ComboBoxItem item)
        {
            ParseZoom(item.Content.ToString()!);
            // ComboBox updates its editable text after SelectionChanged.
            Dispatcher.InvokeAsync(UpdateZoomCaption);
        }
    }
    private void ZoomLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (!_sync && !ZoomCombo.IsKeyboardFocusWithin && !ZoomCombo.IsDropDownOpen && ZoomCombo.Text != ZoomCaption) ParseZoom(ZoomCombo.Text);
    }
    private void ZoomKeyDown(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { ParseZoom(ZoomCombo.Text); Surface.Focus(); e.Handled = true; } }
    private void ParseZoom(string value)
    {
        if (value == L.T("Вписать")) { _fit = true; FitImage(); }
        else if (double.TryParse(value.Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.CurrentCulture, out double percent) && double.IsFinite(percent) && percent > 0)
        { _fit = false; ApplyZoom(percent / 100); }
        else UpdateZoomCaption();
    }
    private void CanvasMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Surface.Image == null) return;
        if (_panning || Surface.IsGestureActive) { e.Handled = true; return; }
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            Point anchor = e.GetPosition(Surface), pointer = e.GetPosition(ImageViewport.Viewport);
            _fit = false; ZoomAround(_zoom * Math.Pow(1.15, e.Delta / 120.0), anchor, pointer); e.Handled = true;
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) { CanvasScroll.ScrollToHorizontalOffset(CanvasScroll.HorizontalOffset - e.Delta); e.Handled = true; }
        else if (CanvasScroll.ScrollableHeight <= 0) e.Handled = true;
    }
    private async void WindowKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1) { ShowHelp(); e.Handled = true; return; }
        if (e.Key == Key.Escape && _prototypeSelection.HasValue) { _prototypeSelection = null; Surface.CancelGesture(); SetTool(EditorTool.Select); e.Handled = true; return; }
        if (e.Key == Key.Escape && OptionPopups.Any(p => p.IsOpen)) { CloseOptions(commit: false); Surface.Focus(); e.Handled = true; return; }
        if (Surface.IsTextEditing && e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { SaveImage((Keyboard.Modifiers & ModifierKeys.Shift) != 0); e.Handled = true; return; }
        if (Surface.IsTextEditing && e.Key == Key.Escape) { Surface.FinishInlineText(false); Surface.Focus(); e.Handled = true; return; }
        if (Surface.IsTextEditing && e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { Surface.FinishInlineText(true); Surface.Focus(); e.Handled = true; return; }
        if (HandleSpacePan(e)) return;
        if (e.Key == Key.Escape && (Surface.IsGestureActive || _panning)) { Surface.CancelGesture(); EndPanning(); e.Handled = true; return; }
        if (e.Key == Key.F11) { ToggleFocus(); e.Handled = true; return; }
        if (e.Key == Key.Escape && _focusMode) { ToggleFocus(); e.Handled = true; return; }
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        if (ctrl && e.Key == Key.N) { AddEmptyTab(); e.Handled = true; return; }
        if (ctrl && e.Key == Key.Tab) { SwitchTab((Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? -1 : 1); e.Handled = true; return; }
        if (ctrl && e.Key == Key.W) { if (_workspace.Active != null) CloseTab(_workspace.Active.Id); e.Handled = true; return; }
        if (ctrl && (Keyboard.Modifiers & ModifierKeys.Shift) != 0 && e.Key == Key.T) { RestoreClosedTabs(); e.Handled = true; return; }
        if (e.OriginalSource is TextBoxBase || e.OriginalSource is ComboBox) return;
        if (ctrl)
        {
            if (e.Key == Key.A) { SetTool(EditorTool.Select); Surface.SelectAll(); }
            else if (e.Key == Key.Z) { CloseOptions(); if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) Surface.Redo(); else Surface.Undo(); }
            else if (e.Key == Key.Y) RedoClick(this, e); else if (e.Key == Key.D) Surface.DuplicateSelected();
            else if (e.Key == Key.C) { try { await CopyImageAsync(); } catch (Exception ex) { ReportError(ex); } }
            else if (e.Key == Key.S) SaveImage((Keyboard.Modifiers & ModifierKeys.Shift) != 0); else if (e.Key == Key.V) PasteImage((Keyboard.Modifiers & ModifierKeys.Shift) != 0); else if (e.Key == Key.O) OpenImage(); else return;
            e.Handled = true; return;
        }
        if (e.Key == Key.Delete) { Surface.DeleteSelected(); e.Handled = true; }
        else if (e.Key == Key.Escape) { if (Surface.IsGestureActive) Surface.CancelGesture(); else { Surface.ClearRegionSelection(); SetTool(EditorTool.Select); Surface.Select(null); } e.Handled = true; }
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        { double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1; Surface.MoveSelected(e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0, e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0); e.Handled = true; }
        else { var tool = Tools.FirstOrDefault(t => t.Key == e.Key.ToString()); if (!string.IsNullOrEmpty(tool.Key)) { SetTool(tool.Tool); e.Handled = true; } }
    }
    private void ReportError(Exception ex) { App.Store.Log(ex); SetStatus(ex.Message); MessageDialog.Show(this, ex.Message, L.T("Не удалось выполнить действие"), MessageBoxButton.OK, MessageBoxImage.Warning); }
}
