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

public sealed class MainWindow : Window
{
    private readonly Preferences preferences = Preferences.Load(PlatformServices.SettingsPath);
    private readonly List<Document> documents = new();
    private readonly SceneSurface scene = new();
    private readonly ScrollViewer viewport = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly StackPanel tabs = new() { Orientation = Orientation.Horizontal, Spacing = 6 };
    private readonly WrapPanel tools = new() { Orientation = Orientation.Horizontal };
    private readonly WrapPanel properties = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock status = new() { FontSize = 11 };
    private readonly Dictionary<Tool, Button> toolButtons = new();
    private readonly DispatcherTimer saveTimer = new() { Interval = TimeSpan.FromMilliseconds(900) };
    private readonly List<Border> bars = new();
    private Native.Shortcut? nativeShortcut;
    private Document Active => scene.Document;
    private TextBox thickness = Number(2), fontSize = Number(28), font = new() { Width = 150, MinHeight = 32, VerticalContentAlignment = VerticalAlignment.Center };
    private ComboBox zoom = new() { Width = 100, MinHeight = 32 }, captureMode = new() { Width = 145, MinHeight = 32 }, delay = new() { Width = 64, MinHeight = 32 };
    private Button colour = null!, fill = null!, connectorColour = null!;
    private bool updating, busy, restoring;

    public MainWindow()
    {
        Words.Current = Language.Resolve(Native.PreferredLanguage(), preferences.InterfaceLanguage);
        Title = "Screenshots 0.13.0 Preview — Apple Silicon";
        Width = 1320; Height = 860; MinWidth = 850; MinHeight = 560; Topmost = preferences.AlwaysOnTop;
        scene.Defaults = tool => { var mark = preferences.For(tool); if (tool == Tool.ProcessBlock) mark.Text = Words.T("Process step"); return mark; };
        scene.Changed = Changed;
        scene.EditText = mark => Run(() => EditText(mark));
        scene.ZoomRequested = ZoomAt;
        scene.Margin = new Thickness(32);
        viewport.Content = scene;
        saveTimer.Tick += (_, _) => { saveTimer.Stop(); SaveSession(); };
        BuildUi(); ApplyTheme();
        Opened += (_, _) =>
        {
            RestoreSession(); if (documents.Count == 0) AddDocument(new());
            nativeShortcut = action => Dispatcher.UIThread.Post(() => Run(() => Capture(action switch { 1 => "window", 2 => "monitor", _ => "region" }, true)));
            int registered = StartupCheck.Active ? 0 : Native.ss_hotkeys_start(nativeShortcut);
            SetStatus($"Apple Silicon preview · shortcuts {registered}/3 · ⌃⌥S / W / M");
            Dispatcher.UIThread.Post(Fit);
        };
        Closing += (_, _) => { saveTimer.Stop(); SaveSession(); if (!StartupCheck.Active) Native.ss_hotkeys_stop(); };
        KeyDown += OnKey;
    }

    private Button Command(string text, string tip, Action action, bool prominent = false)
    {
        var button = Button(text, action); button.Margin = new Thickness(3, 0); button.MinWidth = 32; button.FontSize = 12;
        ToolTip.SetTip(button, Words.T(tip)); if (prominent) { button.Background = new SolidColorBrush(Color.Parse("#60D6CA")); button.Foreground = Brushes.Black; }
        return button;
    }
    private Border Bar(Control content, Thickness padding)
    {
        var border = new Border { Child = content, Padding = padding, BorderThickness = new Thickness(0, 0, 0, 1) }; bars.Add(border); return border;
    }
    private void BuildUi()
    {
        bars.Clear(); toolButtons.Clear(); tools.Children.Clear(); properties.Children.Clear();
        var root = new DockPanel(); var header = new DockPanel { LastChildFill = false };
        var right = Row(Command("Copy", "Copy", () => Run(Copy)), Command("Save", "Save", () => Run(Save)), Command("⚙", "Settings", () => Run(Settings)), Command("?", "Help", () => Run(Help)));
        DockPanel.SetDock(right, Dock.Right); header.Children.Add(right);
        var modeItems = new[] { Words.T("Region"), Words.T("Window"), Words.T("Main display") };
        captureMode.ItemsSource = modeItems; captureMode.SelectedIndex = 0; delay.ItemsSource = new[] { "0 s", "3 s", "5 s", "10 s" }; delay.SelectedIndex = 0;
        var captureControls = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var item in new Control[] { new TextBlock { Text = "Screenshots", FontWeight = FontWeight.SemiBold, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }, Command("Capture", "Capture", () => Run(() => Capture()), true), captureMode, delay, Command("▱", "Open", () => Run(Open)), Command("▣", "Paste", () => Run(() => Paste(false))) }) captureControls.Children.Add(item);
        header.Children.Add(captureControls);
        var top = Bar(header, new Thickness(12, 10)); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);

        tools.Children.Add(Command("↶", "Undo", () => { Active.Undo(); Rebuild(); })); tools.Children.Add(Command("↷", "Redo", () => { Active.Redo(); Rebuild(); }));
        foreach (var (tool, glyph, name) in new (Tool, string, string)[] {
            (Tool.Select,"↖","Select"),(Tool.RegionSelect,"⬚","Selection"),(Tool.Arrow,"↗","Arrow"),(Tool.Line,"╱","Line"),(Tool.Rectangle,"□","Rectangle"),(Tool.Ellipse,"○","Ellipse"),(Tool.Pen,"✎","Pen"),(Tool.Highlight,"▰","Highlight"),(Tool.Text,"T","Text"),(Tool.Pixelate,"▦","Pixelate"),(Tool.Blur,"≋","Blur"),(Tool.Step,"①","Step number"),(Tool.Spotlight,"◉","Spotlight"),(Tool.Magnify,"⊕","Magnify"),(Tool.Crop,"⌗","Crop"),(Tool.Eyedropper,"◒","Eyedropper"),(Tool.ProcessBlock,"▭","Process block"),(Tool.ProcessConnector,"⇥","Connector") })
        {
            Tool selected = tool; var button = Command(glyph, name, () => { if (selected == Tool.Eyedropper) { Run(Sample); return; } if (selected != Tool.Select) Active.SelectedId = null; scene.Tool = selected; scene.ClearRegion(); RefreshControls(); }); button.FontSize = 17; button.Padding = new Thickness(8, 2); toolButtons[tool] = button; tools.Children.Add(button);
        }
        tools.Children.Add(Command("⌫", "Delete", () => { Active.Delete(); Rebuild(); })); tools.Children.Add(Command("OCR", "Recognise text", () => Run(Ocr)));
        tools.Children.Add(Command("Layers", "Layers", () => Run(Layers)));
        zoom.ItemsSource = new[] { Words.T("Fit"), "25%", "50%", "75%", "100%", "150%", "200%", "400%" }; zoom.SelectedIndex = 4;
        zoom.SelectionChanged += (_, _) => { if (updating) return; if (zoom.SelectedIndex == 0) Fit(); else if (double.TryParse((zoom.SelectedItem as string)?.TrimEnd('%'), out var percent)) ZoomAt(percent / 100 / scene.Zoom, new Point(scene.Width / 2, scene.Height / 2)); };
        tools.Children.Add(zoom); tools.Children.Add(Command("Canvas", "Canvas", () => Run(CanvasSettings))); tools.Children.Add(Command("×", "Clear tabs", ClearTabs));
        var toolbar = Bar(tools, new Thickness(9, 5)); DockPanel.SetDock(toolbar, Dock.Top); root.Children.Add(toolbar);

        colour = Command("Colour", "Colour", () => Run(() => PickColour(false))); fill = Command("Fill", "Fill", () => Run(() => PickColour(true)));
        connectorColour = Command("Arrow colour", "Arrow colour", () => Run(PickConnectorColour));
        properties.Children.Add(colour); properties.Children.Add(fill); properties.Children.Add(connectorColour);
        properties.Children.Add(Label("Thickness")); properties.Children.Add(thickness); properties.Children.Add(Label("Font")); properties.Children.Add(font); properties.Children.Add(fontSize);
        thickness.LostFocus += (_, _) => Change(mark => mark.Thickness = Read(thickness, 1, 80));
        fontSize.LostFocus += (_, _) => Change(mark => mark.FontSize = Read(fontSize, 6, 600));
        font.LostFocus += (_, _) => { if (!string.IsNullOrWhiteSpace(font.Text)) Change(mark => mark.FontFamily = font.Text.Trim()); };
        properties.Children.Add(Command("B", "Bold", () => Change(mark => mark.Bold = !mark.Bold))); properties.Children.Add(Command("I", "Italic", () => Change(mark => mark.Italic = !mark.Italic))); properties.Children.Add(Command("O", "Outline", () => Change(mark => mark.TextOutline = !mark.TextOutline)));
        properties.Children.Add(Command("Strength", "Strength", () => Run(EffectStrength))); properties.Children.Add(Command("Straighten", "Straighten", () => Change(mark => { mark.ArrowCurve = 0; mark.ArrowControl1 = mark.ArrowControl2 = null; })));
        var propbar = Bar(properties, new Thickness(9, 4)); DockPanel.SetDock(propbar, Dock.Top); root.Children.Add(propbar);
        var tabrow = new DockPanel(); var plus = Command("+", "New canvas", () => AddDocument(new Document { Title = Words.T("Canvas") + " " + DateTime.Now.ToString("HH:mm:ss") })); DockPanel.SetDock(plus, Dock.Right); tabrow.Children.Add(plus);
        tabrow.Children.Add(new ScrollViewer { Content = tabs, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        var tabbar = Bar(tabrow, new Thickness(12, 5)); DockPanel.SetDock(tabbar, Dock.Top); root.Children.Add(tabbar);
        var footer = Bar(status, new Thickness(12, 5)); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer); root.Children.Add(viewport); Content = root;
    }
    private void ApplyTheme()
    {
        bool light = preferences.Theme == "Light";
        RequestedThemeVariant = light ? ThemeVariant.Light : ThemeVariant.Dark;
        Application.Current!.RequestedThemeVariant = RequestedThemeVariant;
        Background = new SolidColorBrush(Color.Parse(light ? "#F1F2F4" : preferences.Theme == "Graphite" ? "#202124" : "#101D2C"));
        viewport.Background = new SolidColorBrush(Color.Parse(light ? "#D7DADF" : preferences.Theme == "Graphite" ? "#151618" : "#0A111B"));
        foreach (var bar in bars) { bar.Background = Background; bar.BorderBrush = new SolidColorBrush(Color.Parse(light ? "#CDD0D5" : "#354254")); }
        Foreground = light ? Brushes.Black : Brushes.White; RefreshControls();
    }
    private void SetStatus(string text) => status.Text = text;
    private void RefreshControls()
    {
        if (colour == null) return; updating = true;
        Mark mark = Active.Selected ?? preferences.For(scene.Tool);
        bool editable = Active.Selected != null || scene.Tool is not (Tool.Select or Tool.RegionSelect or Tool.Crop);
        colour.IsEnabled = fill.IsEnabled = thickness.IsEnabled = editable;
        connectorColour.IsEnabled = mark.Tool == Tool.ProcessBlock;
        thickness.Text = mark.Thickness.ToString("0.##", CultureInfo.InvariantCulture);
        bool isText = mark.Tool is Tool.Text or Tool.ProcessBlock or Tool.Step;
        font.IsEnabled = fontSize.IsEnabled = isText; font.Text = isText ? mark.FontFamily : ""; fontSize.Text = isText ? mark.FontSize.ToString("0.##", CultureInfo.InvariantCulture) : "";
        colour.BorderBrush = new SolidColorBrush(Color.Parse(ValidColour(mark.Color) ? mark.Color : "#00000000")); colour.BorderThickness = new Thickness(0, 0, 0, 3);
        fill.BorderBrush = new SolidColorBrush(Color.Parse(ValidColour(mark.Fill) ? mark.Fill : "#00000000")); fill.BorderThickness = new Thickness(0, 0, 0, 3);
        foreach (var (tool, button) in toolButtons) button.Background = tool == scene.Tool ? new SolidColorBrush(Color.Parse(preferences.Theme == "Light" ? "#BCEAE5" : "#254C55")) : Brushes.Transparent;
        updating = false;
    }
    private void Change(Action<Mark> action)
    {
        if (updating) return;
        try
        {
            var mark = Active.Selected; var next = (mark ?? preferences.For(scene.Tool)).Clone(); action(next);
            preferences.SetDefault(next); preferences.Save(PlatformServices.SettingsPath);
            if (mark != null) { Active.Remember(); int index = Active.Objects.IndexOf(mark); next.Id = mark.Id; Active.Objects[index] = next; if (mark.ConnectorColor != next.ConnectorColor && next.ConnectorColor is string edgeColour) foreach (var edge in Active.Objects.Where(m => m.SourceBlockId == next.Id)) edge.Color = edgeColour; }
            Rebuild();
        }
        catch (Exception e) { Run(() => Message(this, "Error", e.Message)); }
    }
    private void Changed() { RefreshControls(); SetStatus($"{Words.T("Shots")}: {documents.Count} · {Active.Width} × {Active.Height} px · {scene.Zoom:P0}"); saveTimer.Stop(); if (!restoring) saveTimer.Start(); }
    private void Rebuild() { scene.Rebuild(); Changed(); }
    private void RebuildTabs()
    {
        tabs.Children.Clear();
        foreach (var document in documents)
        {
            var selected = Command(document.Title, document.Title, () => Switch(document)); selected.MaxWidth = 230;
            var close = Command("×", "Close", () => CloseTab(document)); close.Padding = new Thickness(6, 2); close.MinWidth = 26;
            close.PointerEntered += (_, _) => close.Background = new SolidColorBrush(Color.Parse("#A74455")); close.PointerExited += (_, _) => close.Background = Brushes.Transparent;
            tabs.Children.Add(new Border { Child = Row(selected, close), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Padding = new Thickness(1), BorderBrush = new SolidColorBrush(Color.Parse(document == Active ? "#57D5C9" : "#536170")) });
        }
    }
    private void AddDocument(Document document) { Document.ValidateSize(document.Width, document.Height); documents.Add(document); Switch(document); Dispatcher.UIThread.Post(Fit); }
    private void Switch(Document document) { scene.SetDocument(document); RebuildTabs(); RefreshControls(); Changed(); scene.Focus(); }
    private void CloseTab(Document document) { int index = documents.IndexOf(document); documents.Remove(document); if (documents.Count == 0) AddDocument(new()); else if (document == Active) Switch(documents[Math.Clamp(index, 0, documents.Count - 1)]); else { RebuildTabs(); Changed(); } }
    private void ClearTabs() { documents.Clear(); AddDocument(new()); }
    private void Fit() { double width = Math.Max(100, viewport.Bounds.Width - 72), height = Math.Max(100, viewport.Bounds.Height - 72); scene.SetZoom(Math.Min(1, Math.Min(width / Active.Width, height / Active.Height))); viewport.Offset = default; Changed(); }
    private void ZoomAt(double factor, Point pointer)
    {
        Point? before = scene.TranslatePoint(pointer, viewport); double oldZoom = scene.Zoom;
        scene.SetZoom(scene.Zoom * factor); var afterPoint = new Point(pointer.X / oldZoom * scene.Zoom, pointer.Y / oldZoom * scene.Zoom);
        Dispatcher.UIThread.Post(() => { if (before is Point anchor && scene.TranslatePoint(afterPoint, viewport) is Point after) viewport.Offset += new Vector(after.X - anchor.X, after.Y - anchor.Y); Changed(); }, DispatcherPriority.Loaded);
    }
    private void Run(Func<Task> action) { _ = Guard(action); }
    private async Task Guard(Func<Task> action) { try { await action(); } catch (Exception e) { await Message(this, "Error", e.Message); } }

    private async Task Capture(string? mode = null, bool shortcut = false)
    {
        if (busy) return; busy = true; bool wasVisible = IsVisible; var state = WindowState;
        try
        {
            // A shortcut captures the desktop as seen, including this editor. Button capture hides it.
            if (!shortcut) { Hide(); await Task.Delay(180); }
            int seconds = new[] { 0, 3, 5, 10 }[Math.Max(0, delay.SelectedIndex)];
            byte[]? png = await PlatformServices.Capture(mode ?? new[] { "region", "window", "monitor" }[Math.Max(0, captureMode.SelectedIndex)], seconds);
            if (png != null) AddImage(png, Words.T("Screenshot") + " " + DateTime.Now.ToString("HH:mm:ss"), true);
        }
        finally { if (wasVisible) { Show(); WindowState = state; Activate(); } busy = false; }
    }
    private static readonly FilePickerFileType ProjectType = new("Screenshots project") { Patterns = new[] { "*.shot" } };
    private async Task Open()
    {
        var result = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Words.T("Open"), AllowMultiple = true, FileTypeFilter = new[] { new FilePickerFileType("Images and Screenshots projects") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.shot" } } } });
        foreach (var item in result) { string? path = item.TryGetLocalPath(); if (path != null) OpenPath(path); }
    }
    private void OpenPath(string path)
    {
        if (Path.GetExtension(path).Equals(".shot", StringComparison.OrdinalIgnoreCase)) AddDocument(ShotFile.Load(path, RenderEngine.ImageSize));
        else AddImage(File.ReadAllBytes(path), Path.GetFileName(path), true);
    }
    private void AddImage(byte[] png, string title, bool newTab)
    {
        var size = RenderEngine.ImageSize(png); Document.ValidateSize(size.Width, size.Height);
        if (newTab) AddDocument(new() { Title = title, Width = size.Width, Height = size.Height, CanvasColor = null, ImagePng = png });
        else if (Active.ImagePng == null && Active.Objects.Count == 0) { Active.Remember(); Active.ImagePng = png; Active.CanvasColor = null; Active.Width = size.Width; Active.Height = size.Height; Active.Title = title; Rebuild(); RebuildTabs(); Fit(); }
        else { Active.Remember(); double scale = Math.Min(1, Math.Min(Active.Width / (double)size.Width, Active.Height / (double)size.Height)); var mark = new Mark { Tool = Tool.Image, ImagePng = png, X = 20, Y = 20, EndX = 20 + size.Width * scale, EndY = 20 + size.Height * scale }; Active.Objects.Add(mark); Active.SelectedId = mark.Id; Rebuild(); }
    }
    private Task Paste(bool newTab)
    {
        if (!newTab && Native.Object() is Mark mark && (mark.Tool != Tool.ProcessConnector || Active.Objects.Any(m => m.Id == mark.SourceBlockId) && Active.Objects.Any(m => m.Id == mark.TargetBlockId))) { Active.Remember(); mark.Id = Guid.NewGuid(); mark.Move(20, 20); Active.Objects.Add(mark); Active.SelectedId = mark.Id; Rebuild(); }
        else if (Native.Image() is byte[] png) AddImage(png, Words.T("Image") + " " + DateTime.Now.ToString("HH:mm:ss"), newTab);
        else SetStatus(Words.T("Clipboard has no image")); return Task.CompletedTask;
    }
    private Task Copy()
    {
        byte[] png = scene.Region is Box region && region.Width > 1 && region.Height > 1 ? RenderEngine.Crop(Active, region) : RenderEngine.Png(Active);
        Native.Copy(png, scene.Region == null ? Active.Selected : null); SetStatus(Words.T("Copied")); return Task.CompletedTask;
    }
    private async Task Save()
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = Words.T("Save"), SuggestedFileName = Path.GetFileNameWithoutExtension(Active.Title) + ".png", DefaultExtension = "png", ShowOverwritePrompt = true, FileTypeChoices = new[] { new FilePickerFileType("PNG image") { Patterns = new[] { "*.png" } }, new FilePickerFileType("JPEG image") { Patterns = new[] { "*.jpg", "*.jpeg" } }, ProjectType } });
        string? path = file?.TryGetLocalPath(); if (path == null) return;
        if (Path.GetExtension(path).Equals(".shot", StringComparison.OrdinalIgnoreCase)) ShotFile.Save(path, Active, RenderEngine.Background(Active));
        else await File.WriteAllBytesAsync(path, Path.GetExtension(path).ToLowerInvariant() is ".jpg" or ".jpeg" ? RenderEngine.Jpeg(Active) : RenderEngine.Png(Active));
        Active.SavedPath = path; SetStatus(Words.T("Saved") + ": " + path);
    }
    private async Task EditText(Mark mark)
    {
        string? value = await Text(this, "Edit text", mark.Text);
        if (value != null) { Active.Remember(); mark.Text = value; }
        if (string.IsNullOrEmpty(mark.Text) && mark.Tool == Tool.Text) Active.Objects.Remove(mark);
        Rebuild();
    }
    private async Task PickColour(bool background)
    {
        var mark = Active.Selected ?? preferences.For(scene.Tool); string? value = await Colour(this, background ? mark.Fill : mark.Color);
        if (value != null) Change(m => { if (background) m.Fill = value; else m.Color = value; });
    }
    private async Task PickConnectorColour() { var m = Active.Selected ?? preferences.For(Tool.ProcessBlock); string? value = await Colour(this, m.ConnectorColor ?? m.Color); if (value != null) Change(m => m.ConnectorColor = value); }
    private async Task Sample() { string? value = await Native.SampleColor(); if (value != null) Change(m => m.Color = value); }
    private async Task EffectStrength()
    {
        var m = Active.Selected ?? preferences.For(scene.Tool); var window = Dialogs.Window(this, "Strength", 380, 280); var input = Number(m.Tool == Tool.Pixelate ? m.PixelSize : m.Tool == Tool.Magnify ? m.Magnification : m.BlurRadius);
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 16 }; var slider = new Slider { Minimum = 1, Maximum = m.Tool == Tool.Magnify ? 8 : 100, Value = Read(input, 1, 100) };
        slider.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) input.Text = slider.Value.ToString("0.##", CultureInfo.InvariantCulture); };
        panel.Children.Add(input); panel.Children.Add(slider); panel.Children.Add(Row(Button("Cancel", () => window.Close()), Button("Apply", () => { double value = Read(input, 1, 100); Change(mark => { if (mark.Tool == Tool.Pixelate) mark.PixelSize = value; else if (mark.Tool == Tool.Magnify) mark.Magnification = Math.Min(8, value); else mark.BlurRadius = value; }); window.Close(); }))); window.Content = panel; await window.ShowDialog(this);
    }
    private async Task CanvasSettings()
    {
        var window = Dialogs.Window(this, "Canvas", 420, 340); var width = Number(Active.Width, 120); var height = Number(Active.Height, 120); string background = Active.CanvasColor ?? "#00000000";
        var panel = new StackPanel { Margin = new Thickness(20), Spacing = 14 }; panel.Children.Add(Row(Label("Width"), width, Label("Height"), height));
        var preview = new Border { Height = 30, Background = new SolidColorBrush(Color.Parse(background)) }; panel.Children.Add(preview);
        panel.Children.Add(Row(Button("Colour", async () => { string? next = await Colour(window, background); if (next != null) { background = next; preview.Background = new SolidColorBrush(Color.Parse(next)); } }), Button("Transparent", () => { background = "#00000000"; preview.Background = Brushes.Transparent; })));
        panel.Children.Add(Row(Button("Cancel", () => window.Close()), Button("Apply", () =>
        {
            try { int w = (int)Read(width, 1, 16000), h = (int)Read(height, 1, 16000); Document.ValidateSize(w, h); Active.Remember(); Active.Width = w; Active.Height = h; Active.CanvasColor = background; Rebuild(); Fit(); window.Close(); } catch (Exception e) { Run(() => Message(window, "Error", e.Message)); }
        }))); window.Content = panel; await window.ShowDialog(this);
    }
    private async Task Ocr()
    {
        if (busy) return; busy = true; SetStatus(Words.T("Recognising…"));
        try { var png = scene.Region is Box box && box.Width >= 2 && box.Height >= 2 ? RenderEngine.Crop(Active, box) : RenderEngine.Png(Active); string text = await PlatformServices.Ocr(png, preferences.OcrLanguage); await Text(this, "Recognise text", text.Length == 0 ? Words.T("No text found") : text, true); }
        finally { busy = false; Changed(); }
    }
    private async Task Layers()
    {
        var window = Dialogs.Window(this, "Layers", 400, 440); var panel = new StackPanel { Margin = new Thickness(16), Spacing = 6 };
        foreach (var mark in Active.Objects.AsEnumerable().Reverse()) { var captured = mark; panel.Children.Add(Button($"{mark.Tool}  {mark.Text[..Math.Min(24, mark.Text.Length)]}", () => { Active.SelectedId = captured.Id; RefreshControls(); scene.InvalidateVisual(); window.Close(); })); }
        panel.Children.Add(Row(Button("Move backward", () => { Reorder(-1); window.Close(); }), Button("Move forward", () => { Reorder(1); window.Close(); }), Button("Delete", () => { Active.Delete(); Rebuild(); window.Close(); }))); panel.Children.Add(Button("Close", () => window.Close())); window.Content = new ScrollViewer { Content = panel }; await window.ShowDialog(this);
    }
    private void Reorder(int direction) { if (Active.Selected is not Mark m) return; int index = Active.Objects.IndexOf(m), next = Math.Clamp(index + direction, 0, Active.Objects.Count - 1); Active.Remember(); Active.Objects.RemoveAt(index); Active.Objects.Insert(next, m); Rebuild(); }
    private async Task Settings()
    {
        var window = Dialogs.Window(this, "Settings", 440, 480); var panel = new StackPanel { Margin = new Thickness(20), Spacing = 10 };
        var languages = new[] { Words.T("System"), "English", "Русский", "Español", "Français", "Deutsch" }; var codes = new string?[] { null, "en", "ru", "es", "fr", "de" };
        var language = new ComboBox { ItemsSource = languages, SelectedIndex = Math.Max(0, Array.IndexOf(codes, preferences.InterfaceLanguage)), HorizontalAlignment = HorizontalAlignment.Stretch };
        var theme = new ComboBox { ItemsSource = new[] { "Blue", "Graphite", "Light grey" }, SelectedIndex = preferences.Theme == "Light" ? 2 : preferences.Theme == "Graphite" ? 1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var ocrCodes = new[] { "eng+rus", "eng", "rus", "spa", "fra", "deu", "eng+rus+spa+fra+deu" }; var ocr = new ComboBox { ItemsSource = new[] { "English + Русский", "English", "Русский", "Español", "Français", "Deutsch", "All five languages" }, SelectedIndex = Math.Max(0, Array.IndexOf(ocrCodes, preferences.OcrLanguage)), HorizontalAlignment = HorizontalAlignment.Stretch };
        var topmost = new CheckBox { Content = Words.T("Always on top"), IsChecked = preferences.AlwaysOnTop };
        panel.Children.Add(Label("Interface language")); panel.Children.Add(language); panel.Children.Add(Label("Theme")); panel.Children.Add(theme); panel.Children.Add(Label("OCR language")); panel.Children.Add(ocr); panel.Children.Add(topmost);
        panel.Children.Add(Row(Button("Cancel", () => window.Close()), Button("Apply", () => { preferences.InterfaceLanguage = codes[Math.Max(0, language.SelectedIndex)]; preferences.Theme = theme.SelectedIndex == 2 ? "Light" : theme.SelectedIndex == 1 ? "Graphite" : "Blue"; preferences.OcrLanguage = ocrCodes[Math.Max(0, ocr.SelectedIndex)]; preferences.AlwaysOnTop = topmost.IsChecked == true; preferences.Save(PlatformServices.SettingsPath); Topmost = preferences.AlwaysOnTop; ApplyTheme(); window.Close(); if (Language.Resolve(Native.PreferredLanguage(), preferences.InterfaceLanguage) != Words.Current) Run(() => Message(this, "Interface language", "Restart Screenshots to apply the interface language.")); }))); window.Content = panel; await window.ShowDialog(this);
    }
    private Task Help() => Message(this, "Help", "Screenshots · Apple Silicon preview\n\n⌘N  New canvas\n⌘O  Open image or .shot project\n⌘V  Paste an editable object or image\n⌘⇧V  Paste image into a new tab\n⌘C  Copy the full image (editable selected object inside Screenshots)\n⌘S  Save PNG, JPEG or editable .shot\n⌘Z / ⌘⇧Z  Undo / redo\n⌘D  Duplicate selected object\nDelete  Delete selected object\nEscape  Clear selection\n⌘ + wheel  Zoom at the pointer\nShift + drag  Square / circle\nDouble-click text or a block  Edit its text\nDrag the bottom-right handle  Resize a shape\nDrag the arrow’s round handle  Change its bend\nConnector tool: drag from one process block to another\n\nGlobal capture: ⌃⌥S region, ⌃⌥W window, ⌃⌥M main display. Escape cancels macOS capture. Button capture hides the editor; global shortcuts keep it visible.\n\nA checkerboard shows transparency. Colour settings apply to the selected object and future objects of the same tool. Background colours of an imported image are pixels; changing the canvas colour does not erase them.\n\nPreview limitations: no Windows text replacement/font matching, style-card editor, detached tabs, tray menu or startup registration yet. See Mac/README.md for the test checklist.");
    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox || e.Handled) return;
        bool command = (e.KeyModifiers & KeyModifiers.Meta) != 0, shift = (e.KeyModifiers & KeyModifiers.Shift) != 0;
        if (command)
        {
            switch (e.Key)
            {
                case Key.N: AddDocument(new()); break;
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
        else if (e.Key == Key.Escape) { Active.SelectedId = null; scene.ClearRegion(); RefreshControls(); }
    }
    private void SaveSession()
    {
        if (restoring) return;
        try
        {
            string folder = Path.Combine(PlatformServices.Profile, "session"); Directory.CreateDirectory(folder);
            foreach (var doc in documents) ShotFile.Save(Path.Combine(folder, doc.Id + ".shot"), doc, RenderEngine.Background(doc));
            string manifest = Path.Combine(folder, "tabs.json"); string temp = manifest + ".tmp"; File.WriteAllText(temp, JsonSerializer.Serialize(documents.Select(d => new SessionTab(d.Id, d.Title)).ToArray())); File.Move(temp, manifest, true);
            var keep = documents.Select(d => d.Id + ".shot").ToHashSet(); foreach (string path in Directory.EnumerateFiles(folder, "*.shot")) if (!keep.Contains(Path.GetFileName(path))) File.Delete(path);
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
