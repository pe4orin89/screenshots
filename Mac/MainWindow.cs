using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow : Window
{
    private readonly Preferences preferences;
    private readonly List<Document> documents = new();
    private readonly SceneSurface scene = new();
    private readonly ScrollViewer viewport = new()
    {
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        ClipToBounds = true,
        BringIntoViewOnFocusChange = false
    };
    private readonly StackPanel tabs = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly StackPanel tools = new() { Orientation = Orientation.Horizontal, Spacing = 2 };
    private readonly StackPanel properties = new() { Orientation = Orientation.Horizontal, Spacing = 5 };
    private readonly TextBlock status = new() { FontSize = 11 };
    private readonly Dictionary<Tool, Button> toolButtons = new();
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private readonly List<Border> bars = new();
    private Native.Shortcut? nativeShortcut;
    private int registeredHotkeys;
    private static readonly (string Mode, string Label, string DefaultGesture)[] CaptureShortcuts =
    {
        ("region", "Region", "Ctrl+Option+S"),
        ("window", "Window", "Ctrl+Option+W"),
        ("monitor", "Main display", "Ctrl+Option+M"),
        ("last", "Repeat last area", "Ctrl+Option+R")
    };

    private void CaptureWithShortcut(int index) => Run(() => Capture(CaptureShortcuts[index].Mode, true));
    private bool IsGlobalShortcut(int index) => (mainEditor.registeredHotkeys & (1 << index)) != 0;

    private Document Active => scene.Document;
    private string captureMode = "region";
    private int captureDelay;
    private Button colour = null!;
    private bool updating, busy, restoring, initialized;

    public MainWindow() : this(null) { }

    private MainWindow(MainWindow? parent)
    {
        mainEditor = parent ?? this;
        preferences = parent?.preferences ?? Preferences.Load(PlatformServices.SettingsPath);
        Words.Current = Language.Resolve(Native.PreferredLanguage(), preferences.InterfaceLanguage);
        Title = "Screenshots 0.13.0 Preview 4 — Apple Silicon";
        Width = 1320; Height = 860; MinWidth = 850; MinHeight = 560; Topmost = preferences.AlwaysOnTop;
        scene.Defaults = tool => { var mark = preferences.For(tool); if (tool == Tool.ProcessBlock) mark.Text = Words.T("Process step"); return mark; };
        scene.Changed = Changed;
        scene.ResizeRejected = () => SetStatus(Words.T("Canvas size is outside supported limits."));
        scene.RegionSelected += area =>
        {
            if (textReplacementDocument != Active) return;
            var document = Active;
            textReplacementDocument = null;
            Dispatcher.UIThread.Post(() => { if (Active == document) Run(() => ReplaceSelectedText(document, area)); });
        };
        scene.ContextMenu = new ContextMenu { ItemsSource = new[] { Menu("Replace text", BeginTextReplacement, "ocr"), Menu("Resize canvas", BeginCanvasResize, "crop"), Menu("Transform screenshot", BeginScreenshotTransform, "crop") } };
        scene.ZoomRequested = ZoomAt;
        canvasFrame = new Border
        {
            Child = scene, Margin = IslandCanvasMargin, Background = Brushes.Transparent,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        };
        scene.PropertyChanged += (_, change) =>
        {
            if (change.Property == WidthProperty && double.IsFinite(scene.Width)) canvasFrame.Width = scene.Width + 2;
            if (change.Property == HeightProperty && double.IsFinite(scene.Height)) canvasFrame.Height = scene.Height + 2;
        };
        // Let the scrollable content fill the viewport while the canvas keeps its own size.
        viewport.Content = new Grid { Children = { canvasFrame } };
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveSession(); };
        if (IsMainEditor) captureHotkeys = ReadCaptureHotkeys(preferences.CaptureHotkeys);
        BuildUi(); ApplyTheme();
        Activated += (_, _) => mainEditor.lastActiveEditor = this;
        Opened += (_, _) =>
        {
            if (initialized) return; initialized = true;
            if (IsMainEditor)
            {
                RestoreSession();
                RegisterCaptureHotkeys();
                InitializeTray();
            }
            RefreshControls(); RebuildTabs();
            Dispatcher.UIThread.Post(Fit);
        };
        Closing += (_, e) =>
        {
            if (!IsMainEditor) RejoinMainWindow();
            else if (!exiting && (!StartupCheck.Active || checkingLifetime)) { e.Cancel = true; HideEditor(); }
            else PrepareToQuit();
        };
        KeyDown += OnKey;
    }

    private void SetStatus(string text) => status.Text = text;
    private void Change(Action<Mark> action)
    {
        if (updating) return;
        scene.FinishText(true);
        try
        {
            var mark = Active.Selected; var next = (mark ?? preferences.For(scene.Tool)).Clone(); action(next);
            preferences.SetDefault(next, useArrowBend: mark == null); preferences.Save(PlatformServices.SettingsPath);
            if (mark != null) { Active.Remember(); int index = Active.Objects.IndexOf(mark); next.Id = mark.Id; Active.Objects[index] = next; if (mark.ConnectorColor != next.ConnectorColor && next.ConnectorColor is string edgeColour) foreach (var edge in Active.Objects.Where(m => m.SourceBlockId == next.Id)) edge.Color = edgeColour; }
            Rebuild();
        }
        catch (Exception e) { Run(() => Message(this, "Error", e.Message)); }
    }
    private void Changed() { RefreshControls(); SetStatus(documents.Count == 0 ? Words.T("Shots") + ": 0" : $"{Words.T("Shots")}: {documents.Count} · {Active.Width} × {Active.Height} px · {scene.Zoom:P0}"); saveTimer.Stop(); if (!restoring) saveTimer.Start(); }
    private void Rebuild() { scene.Rebuild(); Changed(); }
    private static string TimedTabTitle(string label) =>
        Words.T(label) + " " + DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
    private void NewCanvas() => AddDocument(new Document { Title = TimedTabTitle("Canvas") });
    private void AddDocument(Document document) { Document.ValidateSize(document.Width, document.Height); documents.Add(document); Switch(document); Dispatcher.UIThread.Post(Fit); }
    private void Switch(Document document) { textReplacementDocument = null; scene.FinishText(true); scene.SetDocument(document); RebuildTabs(); RefreshControls(); Changed(); scene.Focus(); }
    private void CloseTab(Document document) { int index = documents.IndexOf(document); documents.Remove(document); if (documents.Count == 0) { scene.SetDocument(new()); RebuildTabs(); Changed(); } else if (document == Active) Switch(documents[Math.Clamp(index, 0, documents.Count - 1)]); else { RebuildTabs(); Changed(); } }
    private void ClearTabs() { documents.Clear(); scene.SetDocument(new()); RebuildTabs(); Changed(); }
    private void Fit() { if (documents.Count == 0) { SetStatus(Words.T("Shots") + ": 0"); return; } double width = Math.Max(100, viewport.Bounds.Width - 72), height = Math.Max(100, viewport.Bounds.Height - 72); scene.SetZoom(Math.Min(1, Math.Min(width / Active.Width, height / Active.Height))); viewport.Offset = default; Changed(); }
    private void ZoomAt(double factor, Point pointer)
    {
        Point? anchor = scene.TranslatePoint(pointer, viewport);
        double oldZoom = scene.Zoom;
        scene.SetZoom(oldZoom * factor);
        viewport.UpdateLayout();
        var afterPoint = pointer * (scene.Zoom / oldZoom);
        if (anchor is Point before && scene.TranslatePoint(afterPoint, viewport) is Point after)
        {
            var view = viewport.Viewport;
            var canvas = scene.Bounds.Size;
            double dx = canvas.Width <= view.Width
                ? after.X - afterPoint.X - (view.Width - canvas.Width) / 2
                : after.X - before.X;
            double verticalSpace = view.Height - canvas.Height;
            double topClearance = toolIslandRow.IsVisible && verticalSpace >= IslandCanvasMargin.Top + 1
                ? IslandCanvasMargin.Top + 1 : 0;
            double dy = canvas.Height <= view.Height
                ? after.Y - afterPoint.Y - Math.Max(verticalSpace / 2, topClearance)
                : after.Y - before.Y;
            viewport.Offset += new Vector(dx, dy);
        }
        Changed();
    }
    private void Run(Func<Task> action) { _ = Guard(action); }
    private async Task Guard(Func<Task> action) { try { await action(); } catch (Exception e) { if (!IsVisible) RestoreEditor(); await Message(this, "Error", e.Message); } }

    private async Task Capture(string? mode = null, bool shortcut = false)
    {
        if (busy || mainEditor.capturing) return;
        scene.FinishText(true); busy = mainEditor.capturing = true;
        bool wasVisible = IsVisible, captured = false; var state = WindowState;
        try
        {
            // A shortcut captures the desktop as seen, including this editor. Button capture hides it.
            if (!shortcut) { Hide(); await Task.Delay(180); }
            int seconds = captureDelay;
            var result = await PlatformServices.Capture(mode ?? captureMode, seconds, preferences.LastRegion);
            if (result != null)
            {
                AddImage(result.Png, TimedTabTitle("Screenshot"), true);
                captured = true;
                if (result.SelectedRegion != null)
                {
                    preferences.LastRegion = result.SelectedRegion;
                    preferences.Save(PlatformServices.SettingsPath);
                    mainEditor.RefreshTrayMenu();
                }
            }
        }
        finally { if (wasVisible || captured) { Show(); WindowState = state == WindowState.Minimized ? WindowState.Normal : state; Activate(); } busy = mainEditor.capturing = false; }
    }
    private static readonly FilePickerFileType ProjectType = new("Screenshots project") { Patterns = new[] { "*.shot" } };
    private async Task Open()
    {
        scene.FinishText(true);
        var result = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Words.T("Open"), AllowMultiple = true, FileTypeFilter = new[] { new FilePickerFileType("Images and Screenshots projects") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.shot" } } } });
        foreach (var item in result) { string? path = item.TryGetLocalPath(); if (path != null) OpenPath(path); }
    }
    private void OpenPath(string path)
    {
        if (Path.GetExtension(path).Equals(".shot", StringComparison.OrdinalIgnoreCase)) AddDocument(ShotFile.Load(path, RenderEngine.ImageSize));
        else AddImage(File.ReadAllBytes(path), Path.GetFileName(path), true);
    }
    private void AddImage(byte[] png, string title, bool newTab, bool addToHistory = true)
    {
        var size = RenderEngine.ImageSize(png); Document.ValidateSize(size.Width, size.Height);
        if (newTab || documents.Count == 0) AddDocument(new() { Title = title, Width = size.Width, Height = size.Height, CanvasColor = null, ImagePng = png });
        else if (Active.ImagePng == null && Active.Objects.Count == 0) { Active.Remember(); Active.ImagePng = png; Active.CanvasColor = null; Active.Width = size.Width; Active.Height = size.Height; Active.Title = title; Rebuild(); RebuildTabs(); Fit(); }
        else { Active.Remember(); double scale = Math.Min(1, Math.Min(Active.Width / (double)size.Width, Active.Height / (double)size.Height)); var mark = new Mark { Tool = Tool.Image, ImagePng = png, X = 20, Y = 20, EndX = 20 + size.Width * scale, EndY = 20 + size.Height * scale }; Active.Objects.Add(mark); Active.SelectedId = mark.Id; Rebuild(); }
        if (addToHistory) RecordImage(png, size.Width, size.Height);
    }
    private Task Paste(bool newTab)
    {
        if (!newTab && Native.Object() is Mark mark && (mark.Tool != Tool.ProcessConnector || Active.Objects.Any(m => m.Id == mark.SourceBlockId) && Active.Objects.Any(m => m.Id == mark.TargetBlockId))) { if (documents.Count == 0) NewCanvas(); Active.Remember(); mark.Id = Guid.NewGuid(); mark.Move(20, 20); Active.Objects.Add(mark); Active.SelectedId = mark.Id; Rebuild(); }
        else if (Native.Image() is byte[] png) AddImage(png, TimedTabTitle("Image"), newTab);
        else SetStatus(Words.T("Clipboard has no image")); return Task.CompletedTask;
    }
    private Task Copy()
    {
        scene.FinishText(true);
        if (documents.Count == 0) return Task.CompletedTask;
        byte[] png = scene.Region is Box region && region.Width > 1 && region.Height > 1 ? RenderEngine.Crop(Active, region) : RenderEngine.Png(Active);
        Native.Copy(png, scene.Region == null ? Active.Selected : null); SetStatus(Words.T("Copied")); return Task.CompletedTask;
    }
    private async Task Save()
    {
        scene.FinishText(true);
        if (documents.Count == 0) return;
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = Words.T("Save"), SuggestedFileName = Path.GetFileNameWithoutExtension(Active.Title) + ".png", DefaultExtension = "png", ShowOverwritePrompt = true, FileTypeChoices = new[] { new FilePickerFileType("PNG image") { Patterns = new[] { "*.png" } }, new FilePickerFileType("JPEG image") { Patterns = new[] { "*.jpg", "*.jpeg" } }, ProjectType } });
        string? path = file?.TryGetLocalPath(); if (path == null) return;
        if (Path.GetExtension(path).Equals(".shot", StringComparison.OrdinalIgnoreCase)) ShotFile.Save(path, Active, RenderEngine.Background(Active));
        else await File.WriteAllBytesAsync(path, Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" ? RenderEngine.Jpeg(Active) : RenderEngine.Png(Active));
        Active.SavedPath = path; SetStatus(Words.T("Saved") + ": " + path);
    }
    private async Task Sample() { string? value = await Native.SampleColor(); if (value != null) Change(m => m.Color = value); }
    private async Task CanvasSettings()
    {
        if (documents.Count == 0) NewCanvas();
        var document = Active;
        var window = Dialogs.Window(this, "Canvas", 420, 340);
        var width = Number(document.Width, 120);
        var height = Number(document.Height, 120);
        string? background = document.CanvasColor;
        var panel = new StackPanel { Spacing = 12 };
        var dimensions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 14 };
        var widthField = new StackPanel { Children = { Label("Width"), width } };
        var heightField = new StackPanel { Children = { Label("Height"), height } };
        width.Width = height.Width = double.NaN;
        Grid.SetColumn(heightField, 1);
        dimensions.Children.Add(widthField); dimensions.Children.Add(heightField);
        panel.Children.Add(dimensions);
        panel.Children.Add(Label("Background colour"));
        var preview = new Border { Height = 38, Background = new SolidColorBrush(Color.Parse(background ?? "#00000000")) };
        panel.Children.Add(Preview(preview));
        void PreviewBackground(string? value)
        {
            background = value;
            preview.Background = new SolidColorBrush(Color.Parse(value ?? "#00000000"));
            scene.PreviewCanvasColour(document, value);
        }
        var changeColour = Button("Colour", () => Run(async () =>
        {
            string? before = background;
            string initial = before ?? "#00000000";
            string? chosen = null;
            void PreviewPalette(string value) => PreviewBackground(value == Normalize(initial) ? before : value);
            try { chosen = await Colour(window, initial, PreviewPalette); }
            finally
            {
                if (window.IsVisible)
                {
                    if (chosen == null) PreviewBackground(before);
                    else PreviewPalette(chosen);
                }
            }
        }));
        panel.Children.Add(Row(changeColour, Button("Transparent", () => PreviewBackground(null))));
        var error = InlineError();
        panel.Children.Add(error);
        width.TextChanged += (_, _) => error.IsVisible = false;
        height.TextChanged += (_, _) => error.IsVisible = false;
        var actions = Row(Button("Cancel", () => window.Close()), Button("Apply", () =>
        {
            try
            {
                int w = (int)Read(width, 1, 16000), h = (int)Read(height, 1, 16000);
                RenderEngine.ResizeCanvas(document, w, h, 0, 0, background);
                scene.ClearCanvasColourPreview(document);
                scene.ClearRegion();
                Rebuild();
                Fit();
                window.Close();
            }
            catch (Exception e) when (e is ArgumentException or InvalidDataException)
            {
                ShowError(error, e.Message);
            }
        }));
        SetContent(window, panel, actions);
        try { await window.ShowDialog(this); }
        finally { scene.ClearCanvasColourPreview(document); }
    }
    private async Task Ocr()
    {
        if (busy || documents.Count == 0) return; scene.FinishText(true); busy = true; SetStatus(Words.T("Recognising…"));
        try { var png = scene.Region is Box box && box.Width >= 2 && box.Height >= 2 ? RenderEngine.Crop(Active, box) : RenderEngine.Png(Active); string text = await PlatformServices.Ocr(png, preferences.OcrLanguage); await Text(this, "Recognise text", text.Length == 0 ? Words.T("No text found") : text, true); }
        finally { busy = false; Changed(); }
    }
    private Task Layers() { ShowLayers(layersAction); return Task.CompletedTask; }
    private void Reorder(int direction) { if (Active.Selected is not Mark m) return; int index = Active.Objects.IndexOf(m), next = Math.Clamp(index + direction, 0, Active.Objects.Count - 1); Active.Remember(); Active.Objects.RemoveAt(index); Active.Objects.Insert(next, m); Rebuild(); }
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Handled) return;
        if (e.Key == Key.Escape && tabDrag is { Started: true })
        {
            CancelTabDrag();
            e.Handled = true;
            return;
        }
        if (e.KeyModifiers != KeyModifiers.None)
        {
            int index = Array.FindIndex(mainEditor.captureHotkeys, shortcut => shortcut.Key == e.PhysicalKey && shortcut.Modifiers == e.KeyModifiers);
            if (index >= 0 && !IsGlobalShortcut(index))
            {
                CaptureWithShortcut(index);
                e.Handled = true;
                return;
            }
        }

        bool inlineSource = scene.IsInlineSource(e.Source);
        bool fileCommand = (e.KeyModifiers & KeyModifiers.Meta) != 0 && e.Key is Key.S or Key.O or Key.N or Key.W or Key.Q;
        if (inlineSource && fileCommand) scene.FinishText(true);
        else if (e.Source is TextBox || inlineSource) return;
        bool command = (e.KeyModifiers & KeyModifiers.Meta) != 0, shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        if (command)
        {
            switch (e.Key)
            {
                case Key.Q: Quit(); break;
                case Key.A: scene.SelectAllObjects(); break;
                case Key.N: NewCanvas(); break;
                case Key.O: Run(Open); break;
                case Key.V: Run(() => Paste(shift)); break;
                case Key.C: Run(Copy); break;
                case Key.S: Run(Save); break;
                case Key.D: Active.Duplicate(); Rebuild(); break;
                case Key.Z: if (shift) Active.Redo(); else Active.Undo(); Rebuild(); break;
                case Key.W: CloseTab(Active); break;
                default: return;
            }
            e.Handled = true;
        }
        else if (e.Key is Key.Delete or Key.Back) { Active.Delete(); Rebuild(); e.Handled = true; }
        else if (e.Key == Key.Escape) { textReplacementDocument = null; if (scene.Tool == Tool.CanvasResize) scene.Tool = Tool.Select; if (focusMode) ToggleFocus(); else { Active.SelectedId = null; scene.ClearRegion(); RefreshControls(); } }
        else if (e.Key == Key.F1) { Run(Help); e.Handled = true; }
    }
    private void SaveSession()
    {
        if (!IsMainEditor) { mainEditor.SaveSession(); return; }
        if (restoring) return;
        try
        {
            string folder = Path.Combine(PlatformServices.Profile, "session"); Directory.CreateDirectory(folder);
            var openDocuments = Editors.SelectMany(editor => editor.documents).ToArray();
            foreach (var doc in openDocuments) ShotFile.Save(Path.Combine(folder, doc.Id + ".shot"), doc, RenderEngine.Background(doc));
            string manifest = Path.Combine(folder, "tabs.json"); string temp = manifest + ".tmp"; File.WriteAllText(temp, JsonSerializer.Serialize(openDocuments.Select(d => new SessionTab(d.Id, d.Title)).ToArray())); File.Move(temp, manifest, true);
            var keep = openDocuments.Select(d => d.Id + ".shot").ToHashSet(); foreach (string path in Directory.EnumerateFiles(folder, "*.shot")) if (!keep.Contains(Path.GetFileName(path))) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { SetStatus("Session could not be saved: " + e.Message); }
    }
    private sealed record SessionTab(Guid Id, string Title);
    private void RestoreSession()
    {
        restoring = true;
        try
        {
            string folder = Path.Combine(PlatformServices.Profile, "session"), manifest = Path.Combine(folder, "tabs.json"); if (!File.Exists(manifest)) return;
            var saved = JsonSerializer.Deserialize<List<SessionTab>>(File.ReadAllText(manifest));
            foreach (var tab in (saved ?? new()).Take(30)) { try { var doc = ShotFile.Load(Path.Combine(folder, tab.Id + ".shot"), RenderEngine.ImageSize); doc.Id = tab.Id; doc.Title = tab.Title; AddDocument(doc); } catch (Exception e) when (e is IOException or JsonException or InvalidDataException) { SetStatus(e.Message); } }
        }
        finally { restoring = false; }
    }
}
