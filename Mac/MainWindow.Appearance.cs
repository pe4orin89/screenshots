using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Button captureAction = null!, form = null!, bold = null!, italic = null!, outline = null!, focusExit = null!;
    private readonly TextBlock shotCount = new() { FontSize = 9, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
    private readonly Border activeColour = new() { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 6, 0) };
    private readonly StackPanel emptyState = new() { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24), MaxWidth = 420 };
    private Button copyAction = null!, saveAction = null!, layersAction = null!;
    private bool focusMode;
    private readonly List<Border> separators = new();
    private EditorPalette Palette => EditorStyles.Current;

    private Button Command(string text, string tip, Action action, string? role = null, double height = 28)
    {
        var button = Button(text, action);
        button.Height = height; button.MinHeight = 0; button.Padding = new Thickness(9, 3);
        button.VerticalAlignment = VerticalAlignment.Center; button.FontSize = 11;
        ToolTip.SetTip(button, Words.T(tip));
        if (role != null) button.Classes.Add(role);
        return button;
    }
    private Button IconButton(string kind, string tip, Action action, string role = "icon", double height = 30)
    {
        var button = Command("", tip, action, role, height);
        button.Width = height; button.Padding = new Thickness(0); button.Content = new EditorIcon(kind);
        Avalonia.Automation.AutomationProperties.SetName(button, Words.T(tip));
        return button;
    }
    private Border Separator()
    {
        var line = new Border { Width = 1, Height = 18, Margin = new Thickness(6, 0), Background = Palette["Border"], VerticalAlignment = VerticalAlignment.Center };
        separators.Add(line); return line;
    }
    private StackPanel CompactRow(params Control[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var item in items) row.Children.Add(item);
        return row;
    }
    private Border Bar(Control content, double height, string brush)
    {
        var border = new Border { Child = content, Height = height, Padding = new Thickness(10, 0), Tag = brush, BorderThickness = new Thickness(0, 0, 0, 1) };
        bars.Add(border); return border;
    }
    private ScrollViewer HorizontalStrip(Control content)
    {
        var scroll = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalContentAlignment = VerticalAlignment.Center };
        scroll.PointerWheelChanged += (_, e) => { scroll.Offset = new Vector(Math.Max(0, scroll.Offset.X - (e.Delta.X + e.Delta.Y) * 40), 0); e.Handled = true; };
        return scroll;
    }
    private MenuItem Menu(string label, Action action, string? icon = null)
    {
        var item = new MenuItem { Header = Words.T(label) };
        if (icon != null) item.Icon = new EditorIcon(icon, 16);
        item.Click += (_, _) => action();
        return item;
    }
    private static void ShowMenu(Button anchor, params Control[] items)
    {
        anchor.ContextMenu = new ContextMenu { ItemsSource = items, Placement = PlacementMode.BottomEdgeAlignedLeft };
        anchor.ContextMenu.Open(anchor);
    }

    private void BuildUi()
    {
        bars.Clear(); separators.Clear(); toolButtons.Clear(); tools.Children.Clear(); properties.Children.Clear();
        FontSize = 12; UseLayoutRounding = true;
        var root = new DockPanel();
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var capture = CompactRow();
        captureAction = Command("", "Capture", () => Run(() => Capture()), "capture", 32); UpdateCaptureCaption();
        Button captureMenu = null!;
        captureMenu = IconButton("chevron", "Capture options", () => CaptureMenu(captureMenu), "capture", 32); captureMenu.Width = 28;
        var open = IconButton("open", "Open", () => Run(Open), "open", 32);
        var paste = IconButton("paste", "Paste", () => Run(() => Paste(false)), "paste", 32);
        Button image = null!;
        image = IconButton("image", "Image", () => ShowMenu(image,
            Menu("New canvas", () => AddDocument(new()), "plus"),
            Menu("Paste into new tab", () => Run(() => Paste(true)), "paste"),
            new Separator(), Menu("Canvas", () => Run(CanvasSettings)), Menu("Recognise text", () => Run(Ocr), "ocr")));
        image.Width = 42; image.Content = CompactRow(new EditorIcon("image"), new EditorIcon("chevron", 10));
        foreach (var item in new Control[] { captureAction, captureMenu, open, paste, image }) capture.Children.Add(item);
        header.Children.Add(capture);
        var copy = copyAction = Command("Copy", "Copy", () => Run(Copy), "copy", 32);
        var save = saveAction = Command("Save", "Save", () => Run(Save), "save", 32); save.FontWeight = FontWeight.SemiBold;
        var theme = IconButton("theme", "Theme", ToggleTheme);
        Button more = null!;
        more = IconButton("more", "More", () => ShowMenu(more,
            Menu("Settings", () => Run(Settings), "settings"), Menu("Always on top", ToggleTopmost, Topmost ? "fit" : null),
            Menu("Hide window", HideEditor), Menu("Quit", Quit),
            new Separator(), Menu("Recognise text", () => Run(Ocr), "ocr"), Menu("Help", () => Run(Help), "info")));
        var right = CompactRow(copy, save, theme, more); Grid.SetColumn(right, 1); header.Children.Add(right);
        var commands = Bar(header, 46, "Surface"); DockPanel.SetDock(commands, Dock.Top); root.Children.Add(commands);

        var annotation = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto") };
        annotation.Children.Add(shotCount);
        var history = CompactRow(IconButton("undo", "Undo", () => { Active.Undo(); Rebuild(); }), IconButton("redo", "Redo", () => { Active.Redo(); Rebuild(); }), Separator());
        Grid.SetColumn(history, 1); annotation.Children.Add(history);
        foreach (Tool selected in new[] { Tool.Select, Tool.RegionSelect, Tool.Arrow, Tool.Line, Tool.Rectangle, Tool.Ellipse, Tool.Pen, Tool.Highlight, Tool.Text, Tool.Pixelate, Tool.Blur, Tool.Step, Tool.Spotlight, Tool.Magnify, Tool.Crop, Tool.Eyedropper, Tool.ProcessBlock, Tool.ProcessConnector })
        {
            Tool tool = selected;
            string name = ToolName(tool), kind = tool == Tool.ProcessConnector ? "connector" : tool.ToString().ToLowerInvariant();
            var button = IconButton(kind, name, () =>
            {
                if (tool == Tool.Eyedropper) { Run(Sample); return; }
                if (tool != Tool.Select) Active.SelectedId = null;
                scene.Tool = tool; scene.ClearRegion(); RefreshControls();
            });
            toolButtons[tool] = button; tools.Children.Add(button);
        }
        var toolScroll = HorizontalStrip(tools); Grid.SetColumn(toolScroll, 2); annotation.Children.Add(toolScroll);
        zoom.MinHeight = 0; zoom.Height = 28; zoom.HorizontalContentAlignment = HorizontalAlignment.Center;
        zoom.ItemsSource = new[] { Words.T("Fit"), "25%", "50%", "75%", "100%", "150%", "200%", "400%" }; zoom.SelectedIndex = 4;
        zoom.SelectionChanged += (_, _) =>
        {
            if (updating) return;
            if (zoom.SelectedIndex == 0) Fit();
            else if (double.TryParse((zoom.SelectedItem as string)?.TrimEnd('%'), out var percent)) ZoomAt(percent / 100 / scene.Zoom, new Point(scene.Width / 2, scene.Height / 2));
        };
        var delete = IconButton("trash", "Clear tabs", ClearTabs); delete.Classes.Add("close");
        var canvasControls = CompactRow(delete, Separator(), zoom, IconButton("fit", "Fit", Fit), IconButton("focus", "Focus mode", ToggleFocus));
        Grid.SetColumn(canvasControls, 3); annotation.Children.Add(canvasControls);
        var toolbar = Bar(annotation, 36, "Toolbar"); DockPanel.SetDock(toolbar, Dock.Top); root.Children.Add(toolbar);

        colour = Command("", "Colour", () => ShowColours(colour));
        colour.Content = CompactRow(activeColour, new TextBlock { Text = Words.T("Colour"), VerticalAlignment = VerticalAlignment.Center });
        form = Command("Shape", "Shape", () => ShapeOptions(form));
        font.Height = fontSize.Height = 26; font.MinHeight = fontSize.MinHeight = 0;
        font.VerticalContentAlignment = fontSize.VerticalContentAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(font, Words.T("Font")); ToolTip.SetTip(fontSize, Words.T("Font size"));
        fontSize.LostFocus += (_, _) => { if (fontSize.IsEnabled && !updating && !string.IsNullOrWhiteSpace(fontSize.Text)) Change(mark => mark.FontSize = Read(fontSize, 6, 600)); };
        font.LostFocus += (_, _) => { if (font.IsEnabled && !updating && !string.IsNullOrWhiteSpace(font.Text) && font.Text.Trim() != (Active.Selected ?? preferences.For(scene.Tool)).FontFamily) Change(mark => mark.FontFamily = font.Text.Trim()); };
        fontsButton = IconButton("chevron", "Font", () => FontList(fontsButton!), height: 26);
        var sizes = IconButton("chevron", "Font size", () => FontOptions(sizesButton!), height: 26);
        sizesButton = sizes;
        bold = IconButton("bold", "Bold", () => Change(mark => mark.Bold = !mark.Bold), height: 26);
        italic = IconButton("italic", "Italic", () => Change(mark => mark.Italic = !mark.Italic), height: 26);
        outline = IconButton("outline", "Outline", () => Change(mark => mark.TextOutline = !mark.TextOutline), height: 26);
        layersAction = Command("Layers", "Layers", () => Run(Layers));
        stylesAction = Command("Styles", "Styles", () => ShowStyles(stylesAction));
        foreach (var control in new Control[] { colour, form, font, fontsButton, fontSize, sizes, bold, italic, outline,
            stylesAction, layersAction, Command("Canvas", "Canvas", () => Run(CanvasSettings)) }) properties.Children.Add(control);
        var propbar = Bar(HorizontalStrip(properties), 34, "ToolSurface"); DockPanel.SetDock(propbar, Dock.Top); root.Children.Add(propbar);

        var tabbar = Bar(HorizontalStrip(tabs), 32, "TabBar"); DockPanel.SetDock(tabbar, Dock.Top); root.Children.Add(tabbar);
        status.VerticalAlignment = VerticalAlignment.Center; status.FontSize = 10;
        var footer = Bar(status, 20, "Toolbar"); footer.BorderThickness = new Thickness(0, 1, 0, 0); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var workspace = new Grid(); workspace.Children.Add(viewport);
        using (var icon = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.png"))
            if (icon != null) emptyState.Children.Add(new Image { Source = new Avalonia.Media.Imaging.Bitmap(icon), Width = 62, Height = 62, Margin = new Thickness(0, 0, 0, 6) });
        emptyState.Children.Add(new TextBlock { Text = Words.T("A place for your screenshots"), FontSize = 21, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        emptyState.Children.Add(new TextBlock { Text = Words.T("Capture your screen, open a file or paste an image."), FontSize = 12, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) });
        var starters = CompactRow(Command("Paste", "Paste", () => Run(() => Paste(true)), "paste", 32), Command("Open", "Open", () => Run(Open), "open", 32));
        starters.HorizontalAlignment = HorizontalAlignment.Center; emptyState.Children.Add(starters);
        var first = Command("+ " + Words.T("Capture"), "Capture", () => Run(() => Capture()), "capture", 34); first.HorizontalAlignment = HorizontalAlignment.Center; emptyState.Children.Add(first);
        var blank = Command("New canvas", "New canvas", () => AddDocument(new())); blank.HorizontalAlignment = HorizontalAlignment.Center; emptyState.Children.Add(blank);
        workspace.Children.Add(emptyState);
        focusExit = IconButton("focus", "Exit focus mode", ToggleFocus); focusExit.IsVisible = false;
        focusExit.HorizontalAlignment = HorizontalAlignment.Right; focusExit.VerticalAlignment = VerticalAlignment.Top; focusExit.Margin = new Thickness(10);
        workspace.Children.Add(focusExit); root.Children.Add(workspace); Content = root;
    }
    private Button? sizesButton, fontsButton;
    private static string ToolName(Tool tool) => tool switch { Tool.RegionSelect => "Selection", Tool.Step => "Step number", Tool.ProcessBlock => "Process block", Tool.ProcessConnector => "Connector", _ => tool.ToString() };
    private void UpdateCaptureCaption() => captureAction.Content = "+ " + Words.T("Capture") + (captureDelay == 0 ? "" : $" · {captureDelay} s");
    private void CaptureMenu(Button anchor)
    {
        var delay = new ComboBox { ItemsSource = new[] { "0 s", "3 s", "5 s", "10 s" }, SelectedIndex = Array.IndexOf(new[] { 0, 3, 5, 10 }, captureDelay), Width = 76, Height = 30, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center };
        delay.SelectionChanged += (_, _) => { if (delay.SelectedIndex >= 0) { captureDelay = new[] { 0, 3, 5, 10 }[delay.SelectedIndex]; UpdateCaptureCaption(); } };
        var delayRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinWidth = 210 };
        delayRow.Children.Add(new TextBlock { Text = Words.T("Delay"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 20, 0) });
        Grid.SetColumn(delay, 1); delayRow.Children.Add(delay);
        var items = new List<Control>();
        foreach (var (mode, label) in new[] { ("region", "Region"), ("window", "Window"), ("monitor", "Main display") })
        {
            var item = Menu(label, () => { captureMode = mode; Run(() => Capture(mode)); }, mode == captureMode ? "fit" : null); items.Add(item);
        }
        items.Add(new Separator()); items.Add(new MenuItem { Header = delayRow, StaysOpenOnClick = true });
        ShowMenu(anchor, items.ToArray());
    }
    private void ApplyTheme()
    {
        RequestedThemeVariant = preferences.Theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark;
        Application.Current!.RequestedThemeVariant = RequestedThemeVariant;
        EditorStyles.Apply(preferences.Theme);
        Background = Palette["Background"]; Foreground = Palette["Text"]; viewport.Background = Palette["Workspace"];
        foreach (var bar in bars) { bar.Background = Palette[(string)bar.Tag!]; bar.BorderBrush = Palette["Border"]; }
        foreach (var line in separators) line.Background = Palette["Border"];
        shotCount.Foreground = status.Foreground = Palette["Muted"];
        scene.LightCheckerboard = Palette.Light;
        scene.InvalidateVisual();
        RebuildTabs(); RefreshControls();
    }
    private void ToggleTheme()
    {
        preferences.Theme = preferences.Theme switch { "Blue" => "Graphite", "Graphite" => "Light", _ => "Blue" };
        preferences.Save(PlatformServices.SettingsPath); ApplyTheme();
    }
    private void ToggleTopmost() { Topmost = preferences.AlwaysOnTop = !Topmost; preferences.Save(PlatformServices.SettingsPath); }
    private void ToggleFocus()
    {
        focusMode = !focusMode;
        foreach (var bar in bars) if (!Equals(bar.Tag, "TabBar")) bar.IsVisible = !focusMode;
        focusExit.IsVisible = focusMode;
        Avalonia.Threading.Dispatcher.UIThread.Post(Fit);
    }
    private void RefreshControls()
    {
        if (colour == null) return;
        updating = true;
        var mark = Active.Selected ?? preferences.For(scene.Tool);
        bool loaded = documents.Count > 0;
        viewport.IsVisible = loaded; emptyState.IsVisible = !loaded;
        copyAction.IsEnabled = saveAction.IsEnabled = tools.IsEnabled = zoom.IsEnabled = layersAction.IsEnabled = loaded;
        bool colourTool = mark.Tool is not (Tool.Select or Tool.RegionSelect or Tool.Crop or Tool.Image or Tool.Blur or Tool.Pixelate or Tool.Magnify);
        colour.IsEnabled = loaded && colourTool;
        activeColour.Background = new SolidColorBrush(Color.Parse(ValidColour(mark.Color) ? mark.Color : "#00000000"));
        form.IsEnabled = loaded && mark.Tool is not (Tool.Select or Tool.RegionSelect or Tool.Crop or Tool.Image or Tool.Text or Tool.Step);
        form.Content = Words.T(mark.Tool is Tool.Blur or Tool.Pixelate or Tool.Magnify ? "Strength" : "Shape");
        bool text = loaded && mark.Tool is Tool.Text or Tool.ProcessBlock or Tool.Step;
        font.IsEnabled = fontSize.IsEnabled = bold.IsEnabled = italic.IsEnabled = outline.IsEnabled = sizesButton!.IsEnabled = fontsButton!.IsEnabled = text;
        font.Text = text ? mark.FontFamily : ""; fontSize.Text = text ? mark.FontSize.ToString("0.##", CultureInfo.InvariantCulture) : "";
        bold.Classes.Set("selected", text && mark.Bold); italic.Classes.Set("selected", text && mark.Italic); outline.Classes.Set("selected", text && mark.TextOutline);
        foreach (var (tool, button) in toolButtons) button.Classes.Set("selected", tool == scene.Tool);
        shotCount.Text = Words.T("Shots").ToUpperInvariant() + " · " + documents.Count;
        zoom.PlaceholderText = loaded ? (scene.Zoom * 100).ToString("0", CultureInfo.InvariantCulture) + "%" : "—";
        zoom.SelectedIndex = -1;
        StyleCaption(); updating = false;
    }
    private void RebuildTabs()
    {
        tabs.Children.Clear();
        foreach (var document in documents)
        {
            var select = Command("", document.Title, () => Switch(document), "icon", 22);
            select.Content = new TextBlock { Text = document.Title, MaxWidth = 190, TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 11 };
            select.Padding = new Thickness(8, 1); select.Background = Brushes.Transparent; select.BorderBrush = Brushes.Transparent;
            var close = IconButton("close", "Close", () => CloseTab(document), height: 22); close.Classes.Add("close");
            var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(select); row.Children.Add(close);
            bool selected = document == Active;
            tabs.Children.Add(new Border { Child = row, Height = 26, Padding = new Thickness(0, 1, 1, 1), CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Background = Palette[selected ? "Selected" : "Input"], BorderBrush = Palette[selected ? "SelectedBorder" : "Border"], VerticalAlignment = VerticalAlignment.Center });
        }
        var add = IconButton("plus", "New canvas", () => AddDocument(new Document { Title = Words.T("Canvas") + " " + DateTime.Now.ToString("HH:mm:ss") }), height: 26);
        tabs.Children.Add(add);
    }
    internal void PrepareVisualCheck(string theme, double width)
    {
        if (!StartupCheck.Active) throw new InvalidOperationException("Visual checks require an isolated startup-test profile.");
        if (documents.Count == 0) AddDocument(new());
        preferences.Theme = theme; Width = width;
        Active.Title = "Sample screenshot"; Active.Width = 1100; Active.Height = 680; Active.CanvasColor = "#FFF5F7FA";
        Active.Objects.Clear(); Active.SelectedId = null;
        Active.Objects.AddRange(new[] {
            new Mark { Tool = Tool.Text, X = 60, Y = 70, Text = "Capture. Annotate. Share.", FontSize = 38, Bold = true, Color = "#FF273C54" },
            new Mark { Tool = Tool.Text, X = 63, Y = 135, Text = "Your screenshot stays at the centre of the workspace.", FontSize = 21, Color = "#FF71839B" },
            new Mark { Tool = Tool.ProcessBlock, X = 65, Y = 260, EndX = 335, EndY = 395, Text = "Point out a detail", FontSize = 24, Bold = true, Fill = "#FFFFFFFF", Color = "#FF7450BF", ConnectorColor = "#FF7450BF" },
            new Mark { Tool = Tool.ProcessBlock, X = 720, Y = 260, EndX = 990, EndY = 395, Text = "Save your idea", FontSize = 24, Bold = true, Fill = "#FFE2F1EC", Color = "#FF346D63" },
            new Mark { Tool = Tool.Arrow, X = 365, Y = 335, EndX = 690, EndY = 335, ArrowCurve = -.25, ArrowRoundness = 1, Thickness = 7, Color = "#FFEA6474" },
            new Mark { Tool = Tool.Step, X = 72, Y = 252, Number = 1, FontSize = 23, StepColorsSeparated = true, Fill = "#FF53D8CB", Color = "#FF173F3D" },
            new Mark { Tool = Tool.Text, X = 65, Y = 500, Text = "Arrows · shapes · notes · pixelation · offline OCR", FontSize = 22, Color = "#FF71839B" }
        });
        scene.Tool = Tool.Select; scene.Rebuild(); ApplyTheme(); UpdateLayout(); Fit();
    }
}
