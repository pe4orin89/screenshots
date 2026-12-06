using System.Globalization;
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
        BringIntoViewOnFocusChange = false,
        AllowAutoHide = false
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
        ("monitor", "Display under pointer", "Ctrl+Option+M"),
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
        Title = "Screenshots 0.13.0 Preview 7 — Apple Silicon";
        Width = 1320; Height = 860; MinWidth = 600; MinHeight = 440; Topmost = preferences.AlwaysOnTop;
        scene.Defaults = tool => { var mark = preferences.For(tool); if (tool == Tool.ProcessBlock) mark.Text = Words.T("Process step"); return mark; };
        scene.Changed = Changed;
        scene.ResizeRejected = () => SetStatus(Words.T("Canvas size is outside supported limits."));
        scene.RegionSelected += area =>
        {
            if (textReplacementDocument != Active) return;
            var document = Active;
            textReplacementDocument = null;
            bool clear = clearSelectedBackground;
            Dispatcher.UIThread.Post(() => { if (Active == document) Run(() => EditTextArea(document, area, clear)); });
        };
        scene.ContextMenu = new ContextMenu { ItemsSource = new[] { Menu("Replace text", BeginTextReplacement, "ocr"),
            Menu("Clear to background", BeginClearToBackground, "erase"), Menu("Resize canvas", BeginCanvasResize, "crop"), Menu("Transform screenshot", BeginScreenshotTransform, "crop") } };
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
            var mark = Active.Selected;
            var next = (mark ?? preferences.For(scene.Tool)).Clone();
            action(next);
            if (mark == null)
            {
                preferences.SetDefault(next, useArrowBend: true);
                preferences.Save(PlatformServices.SettingsPath);
            }
            else
            {
                Active.Remember();
                Active.Objects[Active.Objects.IndexOf(mark)] = next;
                ApplyConnectorColour(mark, next);
            }
            Rebuild();
        }
        catch (Exception e) { Run(() => Message(this, "Error", e.Message)); }
    }
    private void ApplyConnectorColour(Mark before, Mark after)
    {
        if (before.ConnectorColor == after.ConnectorColor || after.Tool != Tool.ProcessBlock) return;
        foreach (var edge in Active.Objects.Where(mark => mark.Tool == Tool.ProcessConnector && mark.SourceBlockId == after.Id))
            edge.Color = after.ConnectorColor ?? after.Color;
    }

    private void Changed() { RefreshControls(); SetStatus(documents.Count == 0 ? Words.T("Shots") + ": 0" : $"{Words.T("Shots")}: {documents.Count} · {Active.Width} × {Active.Height} px · {scene.Zoom:P0}"); saveTimer.Stop(); if (!restoring) saveTimer.Start(); }
    private void Rebuild() { scene.Rebuild(); Changed(); }
    private static string TimedTabTitle(string label) =>
        Words.T(label) + " " + DateTime.Now.ToString("HH:mm", CultureInfo.InvariantCulture);
    private void NewCanvas() => AddDocument(new Document { Title = TimedTabTitle("Canvas") });
    private void AddDocument(Document document) { Document.ValidateSize(document.Width, document.Height); documents.Add(document); Switch(document); Dispatcher.UIThread.Post(Fit); }
    private void Switch(Document document) { textReplacementDocument = null; scene.FinishText(true); scene.SetDocument(document); RebuildTabs(); RefreshControls(); Changed(); scene.Focus(); }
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
        mode ??= captureMode;
        try
        {
            uint windowId = shortcut && mode == "window" ? Native.ss_foreground_window() : 0;
            // A shortcut captures the desktop as seen, including this editor. Button capture hides it.
            if (!shortcut) { Hide(); await Task.Delay(180); }
            int seconds = captureDelay;
            var result = await PlatformServices.Capture(mode, seconds, preferences.LastRegion, windowId);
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
        if (Path.GetExtension(path).Equals(".shot", StringComparison.OrdinalIgnoreCase)) AddDocument(RenderEngine.LoadProject(path));
        else AddImage(File.ReadAllBytes(path), Path.GetFileName(path), true);
    }
    private void AddImage(byte[] png, string title, bool newTab, bool addToHistory = true)
    {
        bool opensTab = newTab || documents.Count == 0;
        bool fillsCanvas = opensTab || Active.ImagePng == null && Active.Objects.Count == 0;
        int width, height;
        if (fillsCanvas)
        {
            var content = RenderEngine.GetScreenshotContent(png);
            width = content.PixelWidth;
            height = content.PixelHeight;
            Document.ValidateSize(width, height);
            var layer = RenderEngine.CreateScreenshotLayer(png, content);
            var document = opensTab ? new Document() : Active;
            if (!opensTab) document.Remember();
            document.Title = title;
            document.Width = width;
            document.Height = height;
            document.CanvasColor = null;
            document.Objects.Add(layer);
            if (opensTab) AddDocument(document);
            else
            {
                Rebuild();
                RebuildTabs();
                Fit();
            }
        }
        else
        {
            (width, height) = RenderEngine.ImageSize(png);
            Document.ValidateSize(width, height);
            double scale = Math.Min(1, Math.Min(Active.Width / (double)width, Active.Height / (double)height));
            Active.Remember();
            var placed = new Mark
            {
                Tool = Tool.Image, ImagePng = png, X = 20, Y = 20,
                EndX = 20 + width * scale, EndY = 20 + height * scale
            };
            Active.Objects.Add(placed);
            Active.SelectedId = placed.Id;
            Rebuild();
        }
        if (addToHistory) RecordImage(png, width, height);
    }
    private Task Save() => Save(false);

    private async Task Save(bool choosePath)
    {
        scene.FinishText(true);
        if (documents.Count == 0) return;
        var document = Active;
        string? path = choosePath ? null : document.SavedPath;
        if (path == null)
        {
            string extension = preferences.ExportFormat == "JPEG" ? "jpg" : "png";
            var png = new FilePickerFileType("PNG") { Patterns = ["*.png"] };
            var jpeg = new FilePickerFileType("JPEG") { Patterns = ["*.jpg", "*.jpeg"] };
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = Words.T(choosePath ? "Save as…" : "Save"),
                SuggestedFileName = Path.GetFileNameWithoutExtension(document.Title) + "." + extension,
                DefaultExtension = extension, ShowOverwritePrompt = true,
                FileTypeChoices = extension == "jpg" ? [jpeg, png, ProjectType] : [png, jpeg, ProjectType]
            });
            path = file?.TryGetLocalPath();
            if (path == null) return;
        }
        if (Path.GetExtension(path).Equals(".shot", StringComparison.OrdinalIgnoreCase))
            ShotFile.Save(path, document, RenderEngine.Background(document));
        else
        {
            byte[] data = Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg"
                ? RenderEngine.Jpeg(document, preferences.JpegQuality) : RenderEngine.Png(document);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                await File.WriteAllBytesAsync(temporary, data);
                File.Move(temporary, path, true);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        document.SavedPath = path;
        saveTimer.Stop();
        saveTimer.Start();
        SetStatus(Words.T("Saved") + ": " + path);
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
        if (e.PhysicalKey != PhysicalKey.None)
        {
            int index = Array.FindIndex(mainEditor.captureHotkeys, shortcut => shortcut.Code != 0 && shortcut.Key == e.PhysicalKey && shortcut.Modifiers == e.KeyModifiers);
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
                case Key.S: Run(() => Save(shift)); break;
                case Key.T when shift: RestoreClosedTabs(); break;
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
}
