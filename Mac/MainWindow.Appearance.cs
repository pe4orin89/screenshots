using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Button undoAction = null!, redoAction = null!;
    private Button captureAction = null!, form = null!, textOptions = null!, focusExit = null!;
    private readonly Border activeColour = new() { Width = 14, Height = 14, CornerRadius = new CornerRadius(7), Margin = new Thickness(0, 0, 4, 0) };
    private readonly Border compactColour = new() { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel emptyState = new() { Spacing = 12, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24), MaxWidth = 420 };
    private Button copyAction = null!, saveAction = null!, imageAction = null!, layersAction = null!, extraTools = null!, zoomAction = null!;
    private readonly TextBox zoomCaption = new()
    {
        Width = 62, Height = 30, MinHeight = 0, Text = "—", TextAlignment = TextAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeight.Medium,
        Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(5, 0)
    };
    private static readonly int[] ZoomLevels = [25, 50, 75, 100, 110, 150, 200, 400];
    private Tool? overflowTool;
    private Button toolOptionsAction = null!;
    private Grid toolOptionsSlot = null!;
    private Border toolIsland = null!;
    private Grid toolIslandRow = null!, documentToolbar = null!;
    private bool compactDocumentActions;
    private static readonly Tool[] PrimaryTools = [Tool.Select, Tool.RegionSelect, Tool.Arrow, Tool.Rectangle, Tool.Text, Tool.Step, Tool.ProcessBlock];
    private static readonly Tool[] AdditionalTools =
        [Tool.Line, Tool.Ellipse, Tool.Pen, Tool.Highlight, Tool.Crop, Tool.RemoveStrip, Tool.Pixelate, Tool.Blur,
         Tool.Spotlight, Tool.Magnify, Tool.Eyedropper, Tool.ProcessConnector];
    private static readonly Thickness CenteredCanvasMargin = new(31);
    // Shift part of the existing gutter above the image while keeping its total size.
    private static readonly Thickness IslandCanvasMargin = new(31, 54, 31, 8);
    private bool focusMode;
    private Border canvasFrame = null!;
    private EditorPalette Palette => EditorStyles.Current;

    private Button Command(string text, string tip, Action action, string? role = null, double height = 28)
    {
        var button = Button(text, action);
        button.Height = height; button.MinHeight = 0; button.Padding = new Thickness(10, 3);
        button.VerticalAlignment = VerticalAlignment.Center; button.FontSize = 12;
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
    private StackPanel IconLabel(string icon, string label)
    {
        var row = CompactRow(new EditorIcon(icon, 16), new TextBlock
        {
            Text = label, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center
        });
        row.Spacing = 6;
        return row;
    }

    private void ChooseTool(Tool tool)
    {
        textReplacementDocument = null;
        if (tool == Tool.Eyedropper) { Run(Sample); return; }
        if (tool != Tool.Select) Active.SelectedId = null;
        scene.Tool = tool;
        scene.ClearRegion();
        RefreshControls();
    }

    private StackPanel CompactRow(params Control[] items)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        foreach (var item in items) row.Children.Add(item);
        return row;
    }
    private Border Bar(Control content, double height, string brush)
    {
        var border = new Border { Child = content, Height = height, Padding = new Thickness(12, 0), Tag = brush, BorderThickness = new Thickness(0, 0, 0, 1) };
        bars.Add(border); return border;
    }
    private ScrollViewer HorizontalStrip(Control content)
    {
        var scroll = new ScrollViewer { Content = content, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalContentAlignment = VerticalAlignment.Center };
        scroll.PointerWheelChanged += (_, e) => { scroll.Offset = new Vector(Math.Max(0, scroll.Offset.X - (e.Delta.X + e.Delta.Y) * 40), 0); e.Handled = true; };
        return scroll;
    }
    private MenuItem Menu(string label, Action action, string icon)
    {
        var item = new MenuItem { Header = Words.T(label), Icon = new EditorIcon(icon, 16) };
        item.Click += (_, _) => action();
        return item;
    }
    private void ShowMenu(Button anchor, params Control[] items)
    {
        var placement = anchor == zoomAction ? PlacementMode.TopEdgeAlignedRight
            : anchor == imageAction || anchor == toolOptionsAction ? PlacementMode.BottomEdgeAlignedRight
            : PlacementMode.BottomEdgeAlignedLeft;
        anchor.ContextMenu = new ContextMenu { ItemsSource = items, Placement = placement, VerticalOffset = anchor == zoomAction ? -5 : 5 };
        anchor.ContextMenu.Open(anchor);
    }

    private void ShowMoreMenu(Button anchor)
    {
        var items = new List<Control>
        {
            Menu("Screenshot history", () => Run(ShowHistory), "clock"),
            Menu("Settings", () => Run(Settings), "settings"),
            Menu("Always on top", ToggleTopmost, Topmost ? "check" : "pin")
        };
        if (!IsMainEditor) items.Add(Menu("Return to main window", Close, "restore"));
        if (mainEditor.closedTabs.Count != 0) items.Add(Menu("Restore closed tab", RestoreClosedTabs, "restore"));
        if (documents.Count != 0) items.Add(Menu("Save as…", () => Run(() => Save(true)), "save"));
        items.AddRange([
            Menu("Clear tabs", ClearTabs, "trash"), Menu("Quit", Quit, "power"),
            new Separator(), Menu("Help", () => Run(Help), "info")
        ]);
        ShowMenu(anchor, items.ToArray());
    }

    private Control[] TransformCommands()
    {
        var commands = new List<Control>();
        if (scene.GroupBounds() != null) commands.Add(Menu("Transform selection", () => Run(TransformSelection), "fit"));
        commands.Add(Menu("Transform screenshot", BeginScreenshotTransform, "fit"));
        commands.Add(Menu("Resize canvas", BeginCanvasResize, "crop"));
        commands.Add(Menu("Canvas", () => Run(CanvasSettings), "rectangle"));
        return commands.ToArray();
    }

    private void ShowToolOptions()
    {
        if (FlyoutBase.GetAttachedFlyout(toolOptionsAction) is { IsOpen: true } flyout)
        {
            flyout.Hide();
            return;
        }

        var choices = new List<(string Label, string Icon, Action Open)>();
        void Add(Button control, string label, string icon, Action open)
        {
            if (control.IsVisible) choices.Add((label, icon, open));
        }

        Add(colour, "Colour", "eyedropper", () => ShowColours(toolOptionsAction));
        Add(form, (string)form.Content!, "styles", () => ShapeOptions(toolOptionsAction));
        Add(textOptions, "Text options", "text", () => ShowTextOptions(toolOptionsAction));
        bool transforms = transformAction!.IsVisible;
        if (choices.Count == 1 && !transforms)
        {
            toolOptionsAction.ContextMenu = null;
            choices[0].Open();
            return;
        }

        var items = choices.Select(option => (Control)Menu(option.Label,
            () => Dispatcher.UIThread.Post(option.Open, DispatcherPriority.Loaded), option.Icon));
        if (transforms) items = items.Concat(TransformCommands());
        if (choices.Count > 0 || transforms) ShowMenu(toolOptionsAction, items.ToArray());
    }

    private void ShowZoomMenu()
    {
        var items = new List<Control> { Menu("Fit", Fit, "fit"), new Separator() };
        foreach (int percent in ZoomLevels)
        {
            var scale = percent / 100d;
            items.Add(Menu($"{percent}%", () => Dispatcher.UIThread.Post(() =>
            {
                SetZoomPercent(percent);
            }, DispatcherPriority.Loaded), Math.Abs(scale - scene.Zoom) < .0001 ? "check" : "magnify"));
        }
        ShowMenu(zoomAction, items.ToArray());
    }

    private void BuildUi()
    {
        bars.Clear(); toolButtons.Clear(); tools.Children.Clear(); properties.Children.Clear();
        FontSize = 12; UseLayoutRounding = true;
        var root = new DockPanel();
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 12 };
        var capture = CompactRow();
        captureAction = Command("", "Capture", () => Run(() => Capture()), "capture", 32); UpdateCaptureCaption();
        Button captureMenu = null!;
        captureMenu = IconButton("chevron", "Capture options", () => CaptureMenu(captureMenu), "capture", 32); captureMenu.Width = 28;
        var open = IconButton("open", "Open", () => Run(Open), height: 32);
        var paste = IconButton("paste", "Paste", () => Run(() => Paste(false)), height: 32);
        captureAction.CornerRadius = new CornerRadius(10, 0, 0, 10);
        captureMenu.CornerRadius = new CornerRadius(0, 10, 10, 0);
        var captureSplit = CompactRow(captureAction, new Border
        {
            Width = 1, Height = 32, Background = Palette["SelectedBorder"], Opacity = .55
        }, captureMenu);
        captureSplit.Spacing = 0;
        foreach (var item in new Control[] { captureSplit, open, paste }) capture.Children.Add(item);
        header.Children.Add(capture);
        var tabArea = BuildTabStrip();
        Grid.SetColumn(tabArea, 1);
        header.Children.Add(tabArea);
        layersAction = Command("Layers", "Layers", () => Run(Layers), "plain", 32);
        layersAction.Content = IconLabel("layers", Words.T("Layers"));
        Avalonia.Automation.AutomationProperties.SetName(layersAction, Words.T("Layers"));
        copyAction = Command("", "Copy", () => Run(Copy), "plain", 32);
        copyAction.Content = IconLabel("copy", Words.T("Copy"));
        Avalonia.Automation.AutomationProperties.SetName(copyAction, Words.T("Copy"));
        saveAction = Command("Save", "Save", () => Run(Save), "save", 32);
        saveAction.Content = IconLabel("save", Words.T("Save"));
        Avalonia.Automation.AutomationProperties.SetName(saveAction, Words.T("Save"));
        Button theme = null!;
        theme = IconButton("theme", "Theme", () => ShowThemeMenu(theme));
        Button more = null!;
        more = IconButton("more", "More", () => ShowMoreMenu(more));
        var right = CompactRow(CompactRow(copyAction, saveAction), CompactRow(theme, more));
        right.Spacing = 10;
        Grid.SetColumn(right, 2);
        header.Children.Add(right);
        var commands = Bar(header, 48, "Surface");
        DockPanel.SetDock(commands, Dock.Top);
        root.Children.Add(commands);

        tools.Children.Add(BuildIslandGrip());
        foreach (Tool tool in PrimaryTools)
        {
            var button = IconButton(ToolIcon(tool), ToolName(tool), () => ChooseTool(tool));
            button.Classes.Add("tool");
            toolButtons[tool] = button;
            tools.Children.Add(button);
        }
        extraTools = IconButton("more", "More tools", () => ShowMenu(extraTools,
            AdditionalTools.Select(tool =>
            {
                var item = Menu(ToolName(tool), () => ChooseTool(tool), ToolIcon(tool));
                item.Classes.Set("active-tool", overflowTool == tool);
                return item;
            }).ToArray()));
        extraTools.Classes.Add("tool");
        tools.Children.Add(extraTools);
        var zoomControl = BuildZoomControl();
        colour = Command("", "Colour", () => ShowColours(colour));
        colour.Content = CompactRow(activeColour, new EditorIcon("chevron", 10));
        Avalonia.Automation.AutomationProperties.SetName(colour, Words.T("Colour"));
        form = Command("Shape", "Shape", () => ShapeOptions(form));
        textOptions = Command("Text", "Text options", () => ShowTextOptions(textOptions));
        stylesAction = Command("Styles", "Styles", () => ShowStyles(stylesAction), "plain", 32);
        stylesAction.Content = IconLabel("styles", Words.T("Styles"));
        imageAction = IconButton("image", "Image", () => ShowMenu(imageAction,
            Menu("New canvas", NewCanvas, "plus"),
            Menu("Paste into new tab", () => Run(() => Paste(true)), "paste"),
            Menu("Stitch images", () => Run(StitchImages), "stitch"),
            new Separator(), Menu("Canvas", () => Run(CanvasSettings), "rectangle"), Menu("Recognise text", () => Run(Ocr), "ocr"),
            Menu("Replace text", BeginTextReplacement, "ocr"), Menu("Clear to background", BeginClearToBackground, "erase"),
            Menu("Resize canvas", BeginCanvasResize, "crop"),
            Menu("Transform screenshot", BeginScreenshotTransform, "crop")));
        imageAction.Width = 42;
        imageAction.Content = CompactRow(new EditorIcon("image"), new EditorIcon("chevron", 13));
        tools.Children.Add(new Border
        {
            Width = 1, Height = 16, Margin = new Thickness(3, 0), Background = Palette["Border"],
            VerticalAlignment = VerticalAlignment.Center
        });
        tools.Children.Add(imageAction);
        transformAction = Command("Transform", "Transform", () => ShowMenu(transformAction!, TransformCommands()), height: 30);
        foreach (var control in new[] { colour, form, textOptions, transformAction })
            properties.Children.Add(control);

        undoAction = IconButton("undo", "Undo", () => { Active.Undo(); Rebuild(); });
        redoAction = IconButton("redo", "Redo", () => { Active.Redo(); Rebuild(); });
        var history = CompactRow(undoAction, redoAction);
        toolIsland = new Border
        {
            Child = tools, Padding = new Thickness(6, 3), CornerRadius = new CornerRadius(16),
            Background = Palette["Island"], BorderBrush = Palette["IslandBorder"], BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };
        compactColour.BorderBrush = Palette["Thumb"];
        toolOptionsAction = IconButton("settings", "Tool options", ShowToolOptions, "options", 34);
        toolOptionsAction.CornerRadius = new CornerRadius(14);
        toolOptionsAction.Width = 42;
        toolOptionsAction.HorizontalAlignment = HorizontalAlignment.Left;
        toolOptionsAction.Content = CompactRow(new EditorIcon("settings", 16), compactColour);
        toolOptionsSlot = new Grid
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 0, 0),
            Children = { properties, toolOptionsAction }
        };
        toolIslandRow = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,*"),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 8, 0, 0),
            RenderTransform = islandOffset,
            Children = { toolIsland, toolOptionsSlot }
        };
        Grid.SetColumn(toolIsland, 1);
        Grid.SetColumn(toolOptionsSlot, 2);

        var viewControls = CompactRow(zoomControl, IconButton("fit", "Fit", Fit), IconButton("focus", "Focus mode", ToggleFocus));
        var divider = new Border { Background = Palette["Divider"], Width = 1, Height = 18, VerticalAlignment = VerticalAlignment.Center };
        var canvasControls = CompactRow(CompactRow(stylesAction, layersAction), divider, viewControls);
        canvasControls.Spacing = 10;
        documentToolbar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"),
            Children = { history, canvasControls }
        };
        Grid.SetColumn(canvasControls, 2);
        var footer = Bar(documentToolbar, 49, "Toolbar");
        footer.BorderThickness = new Thickness(0, 1, 0, 0);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);

        status.VerticalAlignment = VerticalAlignment.Center;
        status.TextTrimming = TextTrimming.CharacterEllipsis;
        status.FontSize = 11;
        var statusBar = Bar(status, 20, "Background");
        statusBar.BorderThickness = new Thickness(0);
        DockPanel.SetDock(statusBar, Dock.Bottom);
        root.Children.Add(statusBar);
        StyleCanvasScrollbars();
        workspace = new Grid { Background = Palette["Workspace"], ClipToBounds = true, Children = { viewport } };
        workspace.SizeChanged += (_, _) => PositionIsland();
        using (var icon = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("AppIcon.png"))
            if (icon != null) emptyState.Children.Add(new Image { Source = new Avalonia.Media.Imaging.Bitmap(icon), Width = 62, Height = 62, Margin = new Thickness(0, 0, 0, 6) });
        emptyState.Children.Add(new TextBlock { Text = Words.T("Open or capture a screenshot"), FontSize = 21, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        var first = Command("Capture", "Capture", () => Run(() => Capture()), "primary", 34);
        first.Content = IconLabel("capture", Words.T("Capture"));
        var openFile = Command("Open", "Open · ⌘O", () => Run(Open), height: 34);
        openFile.Content = IconLabel("open", Words.T("Open"));
        var pasteImage = Command("Paste", "Paste · ⌘V", () => Run(() => Paste(true)), height: 34);
        pasteImage.Content = IconLabel("paste", Words.T("Paste"));
        var starters = Row(first, openFile, pasteImage);
        starters.HorizontalAlignment = HorizontalAlignment.Center;
        emptyState.Children.Add(starters);
        var blank = Command("New canvas", "New canvas · ⌘N", NewCanvas, "icon");
        blank.Content = IconLabel("plus", Words.T("New canvas"));
        blank.HorizontalAlignment = HorizontalAlignment.Center;
        emptyState.Children.Add(blank);
        workspace.Children.Add(emptyState);
        workspace.Children.Add(toolIslandRow);
        focusExit = IconButton("focus", "Exit focus mode", ToggleFocus); focusExit.IsVisible = false;
        focusExit.HorizontalAlignment = HorizontalAlignment.Right; focusExit.VerticalAlignment = VerticalAlignment.Top; focusExit.Margin = new Thickness(10);
        workspace.Children.Add(focusExit); root.Children.Add(workspace); Content = root;
        SizeChanged += (_, _) => UpdateToolStrip();
    }
    private Button? transformAction;
    private static string ToolIcon(Tool tool) => tool == Tool.ProcessConnector ? "connector" : tool.ToString().ToLowerInvariant();
    private static string ToolName(Tool tool) => tool switch { Tool.RegionSelect => "Select area for copying", Tool.RemoveStrip => "Remove strip", Tool.Step => "Step number", Tool.ProcessBlock => "Process block", Tool.ProcessConnector => "Connector", _ => tool.ToString() };
    private static string CaptureModeIcon(string mode) => mode switch
    {
        "region" => "regionselect", "window" => "window", "monitor" or "main" or "all" => "monitor", "last" => "restore", _ => "capture"
    };
    private void UpdateCaptureCaption() => captureAction.Content = IconLabel("capture", Words.T("Capture") + (captureDelay == 0 ? "" : $" · {captureDelay} s"));
    private void CaptureMenu(Button anchor)
    {
        var delay = new ComboBox { ItemsSource = new[] { "0 s", "3 s", "5 s", "10 s" }, SelectedIndex = Array.IndexOf(new[] { 0, 3, 5, 10 }, captureDelay), Width = 76, Height = 30, MinHeight = 0, VerticalAlignment = VerticalAlignment.Center };
        delay.SelectionChanged += (_, _) => { if (delay.SelectedIndex >= 0) { captureDelay = new[] { 0, 3, 5, 10 }[delay.SelectedIndex]; UpdateCaptureCaption(); } };
        var delayRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), MinWidth = 210 };
        delayRow.Children.Add(new TextBlock { Text = Words.T("Delay"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 20, 0) });
        Grid.SetColumn(delay, 1); delayRow.Children.Add(delay);
        var items = new List<Control>();
        for (int i = 0; i < CaptureShortcuts.Length; i++)
        {
            var (mode, label, _) = CaptureShortcuts[i];
            string gesture = mainEditor.captureHotkeys[i].Text;
            var item = Menu(label, () =>
            {
                if (mode != "last") captureMode = mode;
                Run(() => Capture(mode));
            }, mode == captureMode ? "check" : CaptureModeIcon(mode));
            if (gesture.Length != 0) item.Header = $"{Words.T(label)}    {gesture}";
            item.IsEnabled = mode != "last" || preferences.LastRegion != null;
            items.Add(item);
        }
        foreach (var (mode, caption) in new[] { ("main", "Main display"), ("all", "All displays") })
            items.Add(Menu(caption, () => { captureMode = mode; Run(() => Capture(mode)); },
                captureMode == mode ? "check" : "monitor"));
        items.Add(new Separator()); items.Add(new MenuItem { Header = delayRow, Icon = new EditorIcon("clock", 16), StaysOpenOnClick = true });
        ShowMenu(anchor, items.ToArray());
    }
    private void ApplyTheme()
    {
        RequestedThemeVariant = preferences.Theme == "Light" ? ThemeVariant.Light : ThemeVariant.Dark;
        Application.Current!.RequestedThemeVariant = RequestedThemeVariant;
        EditorStyles.Apply(preferences.Theme);
        Background = Palette["Background"]; Foreground = Palette["Text"]; viewport.Background = Palette["Workspace"];
        foreach (var bar in bars) { bar.Background = Palette[(string)bar.Tag!]; bar.BorderBrush = Palette["Divider"]; }
        canvasFrame.BorderBrush = Palette["Divider"];
        canvasFrame.BoxShadow = BoxShadows.Parse(Palette.Light ? "0 4 16 -2 #290E2034" : "0 6 22 -3 #6804060F");
        toolIsland.BoxShadow = BoxShadows.Parse(Palette.Light ? "0 2 4 0 #130C243E, 0 6 16 -3 #280C243E" : "0 2 4 0 #32030B18, 0 7 18 -3 #70030914");
        status.Foreground = Palette["Muted"];
        scene.LightCheckerboard = Palette.Light;
        scene.InvalidateVisual();
        RebuildTabs(); RefreshControls();
    }
    private void ShowThemeMenu(Button anchor)
    {
        ShowMenu(anchor, ThemeChoices.Select(choice => Menu(choice.Label, () =>
        {
            preferences.Theme = choice.Id;
            preferences.Save(PlatformServices.SettingsPath);
            ApplyEditorAppearance();
        }, preferences.Theme == choice.Id ? "check" : "theme")).ToArray());
    }

    private void ToggleTopmost()
    {
        preferences.AlwaysOnTop = !Topmost;
        preferences.Save(PlatformServices.SettingsPath);
        foreach (var editor in Editors) editor.Topmost = preferences.AlwaysOnTop;
    }
    private void ToggleFocus()
    {
        focusMode = !focusMode;
        foreach (var bar in bars) bar.IsVisible = !focusMode;
        toolIslandRow.IsVisible = !focusMode;
        canvasFrame.Margin = focusMode ? CenteredCanvasMargin : IslandCanvasMargin;
        focusExit.IsVisible = focusMode;
        Dispatcher.UIThread.Post(Fit, DispatcherPriority.Loaded);
    }
    private void RefreshControls()
    {
        if (colour == null) return;
        updating = true;
        var mark = Active.Selected ?? preferences.For(scene.Tool);
        bool loaded = documents.Count > 0;
        undoAction.IsEnabled = loaded && Active.CanUndo;
        redoAction.IsEnabled = loaded && Active.CanRedo;
        viewport.IsVisible = loaded; emptyState.IsVisible = !loaded;
        copyAction.IsEnabled = saveAction.IsEnabled = extraTools.IsEnabled = zoomCaption.IsEnabled = zoomAction.IsEnabled = layersAction.IsEnabled = loaded;
        bool colourTool = mark.Tool is not (Tool.Select or Tool.RegionSelect or Tool.Crop or Tool.RemoveStrip or Tool.CanvasResize or Tool.Image or Tool.Blur or Tool.Pixelate or Tool.Magnify);
        colour.IsVisible = loaded && colourTool;
        activeColour.Background = compactColour.Background = new SolidColorBrush(Color.Parse(ValidColour(mark.Color) ? mark.Color : "#00000000"));
        compactColour.IsVisible = colour.IsVisible;
        form.IsVisible = loaded && mark.Tool is not (Tool.Select or Tool.RegionSelect or Tool.Crop or Tool.RemoveStrip or Tool.CanvasResize or Tool.Image or Tool.Text or Tool.Step or Tool.Highlight);
        form.Content = Words.T(mark.Tool is Tool.Blur or Tool.Pixelate or Tool.Magnify ? "Strength" : "Shape");
        bool text = loaded && mark.Tool is Tool.Text or Tool.ProcessBlock or Tool.Step;
        textOptions.IsVisible = text;
        transformAction!.IsVisible = loaded && mark.Tool is Tool.Select or Tool.Image or Tool.CanvasResize;
        stylesAction.IsEnabled = loaded;
        foreach (var (tool, button) in toolButtons)
        {
            button.IsEnabled = loaded;
            button.Classes.Set("selected", tool == scene.Tool);
        }
        UpdateToolStrip();
        if (!zoomCaption.IsFocused) zoomCaption.Text = ZoomText;
        Avalonia.Automation.AutomationProperties.SetName(zoomAction, $"{Words.T("Zoom")} · {ZoomText}");
        StyleCaption(); updating = false;
    }
    private void UpdateToolStrip()
    {
        if (toolIslandRow == null) return;
        bool compact = ClientSize.Width < 1080;
        if (compactDocumentActions != compact)
        {
            compactDocumentActions = compact;
            foreach (var (button, icon, label) in new[] { (stylesAction, "styles", "Styles"), (layersAction, "layers", "Layers") })
            {
                button.Width = compact ? 32 : double.NaN;
                button.Padding = compact ? new Thickness(0) : new Thickness(10, 3);
                button.Content = compact ? new EditorIcon(icon, 16) : IconLabel(icon, Words.T(label));
            }
        }

        bool narrow = ClientSize.Width < 720;
        if (compactHeaderActions != narrow)
        {
            compactHeaderActions = narrow;
            foreach (var (button, icon, label) in new[] { (copyAction, "copy", "Copy"), (saveAction, "save", "Save") })
            {
                button.Width = narrow ? 32 : double.NaN;
                button.Padding = narrow ? new Thickness(0) : new Thickness(10, 3);
                button.Content = narrow ? new EditorIcon(icon, 16) : IconLabel(icon, Words.T(label));
            }
        }
        toolOptionsSlot.Width = 42;
        properties.IsVisible = false;
        bool showOptions = properties.Children.Any(control => control.IsVisible);
        if (toolOptionsAction.IsVisible != showOptions)
        {
            toolOptionsAction.IsVisible = showOptions;
            Dispatcher.UIThread.Post(PositionIsland, DispatcherPriority.Loaded);
        }
        Tool? activeOverflow = AdditionalTools.Contains(scene.Tool) ? scene.Tool : null;
        if (overflowTool != activeOverflow)
        {
            overflowTool = activeOverflow;
            string label = activeOverflow is Tool current ? $"{Words.T("More tools")} · {Words.T(ToolName(current))}" : Words.T("More tools");
            Avalonia.Automation.AutomationProperties.SetName(extraTools, label);
            ToolTip.SetTip(extraTools, label);
        }
        extraTools.Classes.Set("selected", activeOverflow != null);
    }

    private void RebuildTabs()
    {
        CancelTabDrag();
        tabs.Children.Clear();
        foreach (var document in documents)
        {
            bool selected = document == Active;
            var select = Command("", document.Title, () => Switch(document), "icon", 30);
            select.Content = new TextBlock
            {
                Text = document.Title, MaxWidth = 138, FontSize = 12,
                FontWeight = selected ? FontWeight.SemiBold : FontWeight.Regular,
                TextTrimming = TextTrimming.CharacterEllipsis, TextAlignment = TextAlignment.Center
            };
            select.Padding = new Thickness(9, 1);
            select.Foreground = Palette[selected ? "Text" : "Muted"];
            select.Background = Brushes.Transparent;
            var close = IconButton("close", "Close", () => CloseTab(document), height: 22);
            close.Content = new EditorIcon("close", 15);
            close.Classes.Add("close");
            close.CornerRadius = new CornerRadius(7);
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { select, close } };
            var tab = new Border
            {
                Child = row, Height = 30, Padding = new Thickness(0, 0, 4, 0),
                CornerRadius = new CornerRadius(10), VerticalAlignment = VerticalAlignment.Center
            };
            tab.Classes.Add(selected ? "current-tab" : "document-tab");
            EditorStyles.AnimateSurface(tab);
            var actions = new ContextMenu { Items = { Menu("Open in separate window", () => DetachTab(document), "window") } };
            if (!IsMainEditor) actions.Items.Add(Menu("Return to main window", () => ReturnTab(document), "restore"));
            tab.ContextMenu = actions;
            TrackTabDrag(select, tab, document);
            tabs.Children.Add(tab);
        }
        var add = IconButton("plus", "New canvas", NewCanvas, height: 26);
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
