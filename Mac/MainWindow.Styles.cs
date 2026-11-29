using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Screenshots.Mac.Core;
using static Screenshots.Mac.Dialogs;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Button stylesAction = null!;
    private void StyleCaption()
    {
        if (stylesAction == null) return;
        var current = preferences.Styles.FirstOrDefault(s => s.Id == preferences.SelectedStyleId);
        stylesAction.Content = new TextBlock { Text = current == null ? Words.T("Styles") : Words.T("Styles") + ": " + current.Name, MaxWidth = 140, TextTrimming = TextTrimming.CharacterEllipsis };
    }
    private void ApplyStyle(DrawingStyle style, bool selection)
    {
        scene.FinishText(true); preferences.UseStyle(style);
        if (selection && Active.Selected is Mark mark && style.Tools.TryGetValue(mark.Tool, out var appearance)) {
            Active.Remember(); Appearance.Apply(appearance, mark);
            if (mark.Tool == Tool.ProcessBlock) foreach (var edge in Active.Objects.Where(m => m.SourceBlockId == mark.Id)) edge.Color = mark.ConnectorColor ?? mark.Color;
        }
        preferences.Save(PlatformServices.SettingsPath); Rebuild(); StyleCaption();
    }
    private void ShowStyles(Button anchor)
    {
        scene.FinishText(true);
        var panel = new StackPanel { Width = 350, Spacing = 10 };
        var list = new ListBox { ItemsSource = preferences.Styles.ToArray(), SelectedItem = preferences.Styles.FirstOrDefault(s => s.Id == preferences.SelectedStyleId), Height = Math.Clamp(preferences.Styles.Count * 40, 70, 230), Background = Palette["Input"], BorderBrush = Palette["Border"], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6) };
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<DrawingStyle>((style, _) => new TextBlock { Text = style?.Name ?? "", Margin = new Thickness(6, 8), TextTrimming = TextTrimming.CharacterEllipsis });
        var hint = new TextBlock { Text = Words.T(preferences.Styles.Count == 0 ? "No saved styles yet." : "Each style stores separate settings for every tool."), FontSize = 11, Foreground = Palette["Muted"], TextWrapping = TextWrapping.Wrap };
        Avalonia.Controls.Flyout flyout = null!;
        var apply = Command("Apply", "Apply", () => { if (list.SelectedItem is DrawingStyle style) { ApplyStyle(style, true); flyout.Hide(); } }, "capture");
        var edit = Command("Edit", "Edit", () => { if (list.SelectedItem is DrawingStyle style) { flyout.Hide(); Run(() => EditStyle(style, false)); } });
        var update = Command("Update from tools", "Update from tools", () => { if (list.SelectedItem is DrawingStyle style) { var draft = preferences.CaptureStyle(style.Name, Active.Selected); ApplyStyle(preferences.SaveStyle(style.Id, draft), false); flyout.Hide(); } });
        void Enable() { apply.IsEnabled = edit.IsEnabled = update.IsEnabled = list.SelectedItem is DrawingStyle; }
        list.SelectionChanged += (_, _) => Enable(); Enable();
        panel.Children.Add(hint); panel.Children.Add(list); panel.Children.Add(CompactRow(apply, edit, update));
        panel.Children.Add(new Border { Height = 1, Background = Palette["Border"] });
        panel.Children.Add(Command("Save new style", "Save new style", () => {
            flyout.Hide(); string basis = Words.T("My style"), name = basis; int suffix = 2;
            while (preferences.ValidateStyleName(name) != null) name = basis + " " + suffix++;
            Run(() => EditStyle(preferences.CaptureStyle(name, Active.Selected), true));
        }));
        flyout = Options(anchor, "Styles", panel);
    }
    private Task EditStyle(DrawingStyle style, bool create) => BuildStyleWindow(style, create).ShowDialog(this);
    private Window BuildStyleWindow(DrawingStyle style, bool create)
    {
        var draft = style.Clone(); foreach (Tool tool in Appearance.Tools) if (!draft.Tools.ContainsKey(tool)) draft.Tools[tool] = Appearance.Copy(preferences.For(tool));
        var window = Dialogs.Window(this, "Style card", 590, 650);
        var root = new DockPanel { Margin = new Thickness(18) };
        var body = new StackPanel { Spacing = 8 };
        var name = new TextBox { Text = draft.Name, MinHeight = 32 };
        var tools = Appearance.Tools; Tool editingTool = Tool.Text; bool syncing = false;
        var toolPicker = new ComboBox { ItemsSource = tools.Select(t => Words.T(ToolName(t))).ToArray(), SelectedIndex = Array.IndexOf(tools, editingTool), HorizontalAlignment = HorizontalAlignment.Stretch };
        var preview = new Image { Height = 100, Stretch = Stretch.Uniform };
        var error = new TextBlock { Foreground = Palette["Danger"], TextWrapping = TextWrapping.Wrap, IsVisible = false, FontSize = 11 };
        var colour = Button("Colour", () => { }); var fill = Button("Fill", () => { }); var connector = Button("Arrow colour", () => { }); var outlineColour = Button("Outline colour", () => { });
        TextBox width = Number(2), effect = Number(1), size = Number(28), outlineWidth = Number(1), softness = Number(0);
        var family = new TextBox { MinHeight = 32 };
        CheckBox bold = new CheckBox { Content = Words.T("Bold") }, italic = new CheckBox { Content = Words.T("Italic") }, outline = new CheckBox { Content = Words.T("Outline") };
        var fontPanel = new StackPanel { Spacing = 8 }; var strokePanel = new StackPanel { Spacing = 5 }; var effectPanel = new StackPanel { Spacing = 5 }; var effectCaption = new TextBlock { FontSize = 11 };
        Button save = null!;
        void SetError(string? text) { error.Text = text == null ? "" : Words.T(text); error.IsVisible = text != null; if (save != null) save.IsEnabled = text == null; }
        bool Capture(bool showError = true)
        {
            if (syncing) return true;
            try {
                var mark = draft.Tools[editingTool];
                if (strokePanel.IsVisible) mark.Thickness = Read(width, 1, 80);
                if (fontPanel.IsVisible) { mark.FontFamily = string.IsNullOrWhiteSpace(family.Text) ? "Helvetica" : family.Text.Trim(); mark.FontSize = Read(size, 6, 600); mark.Bold = bold.IsChecked == true; mark.Italic = italic.IsChecked == true; mark.TextOutline = outline.IsChecked == true; mark.TextOutlineWidth = Read(outlineWidth, .25, 12); mark.TextBlurRadius = Read(softness, 0, 4); }
                if (effectPanel.IsVisible) { if (editingTool == Tool.Pixelate) mark.PixelSize = Read(effect, 2, 200); else if (editingTool == Tool.Blur) mark.BlurRadius = Read(effect, 1, 100); else if (editingTool == Tool.Magnify) mark.Magnification = Read(effect, 1, 8); else mark.ArrowRoundness = Read(effect, 0, 100) / 100; }
                draft.Name = name.Text ?? ""; string? problem = preferences.ValidateStyleName(draft.Name, create ? null : draft.Id);
                SetError(problem); return problem == null;
            } catch (ArgumentException e) { if (showError) SetError(e.Message); return false; }
        }
        void Preview()
        {
            if (syncing || !Capture(false)) return;
            var mark = draft.Tools[editingTool].Clone(); mark.X = 40; mark.Y = 20; mark.EndX = 460; mark.EndY = 90; mark.Text = Words.T("Sample text"); mark.FontSize = Math.Clamp(mark.FontSize, 12, 36); mark.Number = 7;
            if (mark.Tool == Tool.Text) mark.Y = 35;
            if (mark.Tool == Tool.Step) { mark.X = 250; mark.Y = 55; }
            if (mark.Tool == Tool.Pen) mark.Points = new() { new(40,80), new(140,25), new(260,85), new(380,30), new(460,70) };
            if (mark.Tool is Tool.Arrow or Tool.Line) { mark.Y = 80; mark.EndY = 30; }
            var doc = new Document { Width = 500, Height = 115, CanvasColor = "#FFF5F7FA" };
            if (mark.Tool is Tool.Blur or Tool.Pixelate or Tool.Magnify) doc.Objects.Add(new Mark { Tool = Tool.Text, X = 30, Y = 30, Text = Words.T("Sample text"), FontSize = 34, Color = "#FF315B8A" });
            if (mark.Tool == Tool.ProcessConnector) { mark.Tool = Tool.Arrow; mark.X = 50; mark.Y = 75; mark.EndX = 450; mark.EndY = 35; }
            doc.Objects.Add(mark); using var stream = new MemoryStream(RenderEngine.Png(doc)); var old = preview.Source as IDisposable; preview.Source = new Bitmap(stream); old?.Dispose();
        }
        void ColourButton(Button button, string caption, string value) { button.Content = CompactRow(new Border { Width = 15, Height = 15, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Color.Parse(value)) }, new TextBlock { Text = Words.T(caption), VerticalAlignment = VerticalAlignment.Center }); }
        void Load()
        {
            syncing = true; var mark = draft.Tools[editingTool];
            width.Text = mark.Thickness.ToString("0.##", CultureInfo.InvariantCulture); family.Text = mark.FontFamily; size.Text = mark.FontSize.ToString("0.##", CultureInfo.InvariantCulture); bold.IsChecked = mark.Bold; italic.IsChecked = mark.Italic; outline.IsChecked = mark.TextOutline; outlineWidth.Text = mark.TextOutlineWidth.ToString("0.##", CultureInfo.InvariantCulture); softness.Text = mark.TextBlurRadius.ToString("0.##", CultureInfo.InvariantCulture);
            fontPanel.IsVisible = editingTool is Tool.Text or Tool.ProcessBlock or Tool.Step;
            strokePanel.IsVisible = editingTool is Tool.Arrow or Tool.Line or Tool.Rectangle or Tool.Ellipse or Tool.Pen or Tool.ProcessBlock or Tool.ProcessConnector;
            fill.IsVisible = editingTool is Tool.Text or Tool.Rectangle or Tool.Ellipse or Tool.ProcessBlock or Tool.Step;
            connector.IsVisible = editingTool == Tool.ProcessBlock; outlineColour.IsVisible = fontPanel.IsVisible;
            ColourButton(colour, editingTool == Tool.Step ? "Number colour" : "Colour", mark.Color); ColourButton(fill, editingTool == Tool.Step ? "Circle colour" : "Fill", mark.Fill); ColourButton(connector, "Arrow colour", mark.ConnectorColor ?? mark.Color); ColourButton(outlineColour, "Outline colour", mark.TextOutlineColor);
            effectPanel.IsVisible = editingTool is Tool.Arrow or Tool.Pixelate or Tool.Blur or Tool.Magnify;
            effectCaption.Text = Words.T(editingTool == Tool.Arrow ? "Roundness" : editingTool == Tool.Magnify ? "Magnification" : "Strength");
            effect.Text = (editingTool == Tool.Arrow ? mark.ArrowRoundness * 100 : editingTool == Tool.Magnify ? mark.Magnification : editingTool == Tool.Pixelate ? mark.PixelSize : mark.BlurRadius).ToString("0.##", CultureInfo.InvariantCulture);
            syncing = false; Preview();
        }
        void Picker(Button button, Func<Mark,string> get, Action<Mark,string> set)
        {
            button.Click += (_, _) => Run(async () => { var mark = draft.Tools[editingTool]; string? value = await Colour(window, get(mark)); if (value != null) { set(mark, value); Load(); } });
        }
        Picker(colour, m => m.Color, (m,v) => { m.Color = v; if (m.Tool == Tool.Step) m.StepColorsSeparated = true; });
        Picker(fill, m => m.Fill, (m,v) => { m.Fill = v; if (m.Tool == Tool.Step) m.StepColorsSeparated = true; });
        Picker(connector, m => m.ConnectorColor ?? m.Color, (m,v) => m.ConnectorColor = v); Picker(outlineColour, m => m.TextOutlineColor, (m,v) => m.TextOutlineColor = v);
        foreach (var input in new[] { name, width, family, size, outlineWidth, softness, effect }) input.TextChanged += (_, _) => Preview();
        foreach (var input in new[] { bold, italic, outline }) input.IsCheckedChanged += (_, _) => Preview();
        toolPicker.SelectionChanged += (_, _) => { if (syncing || toolPicker.SelectedIndex < 0) return; if (!Capture()) { syncing = true; toolPicker.SelectedIndex = Array.IndexOf(tools, editingTool); syncing = false; return; } editingTool = tools[toolPicker.SelectedIndex]; Load(); };
        body.Children.Add(Label("Style name")); body.Children.Add(name); body.Children.Add(Label("Tool")); body.Children.Add(toolPicker);
        body.Children.Add(new Border { Child = preview, Background = Palette["Input"], BorderBrush = Palette["Border"], BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), ClipToBounds = true });
        var colours = new WrapPanel { Orientation = Orientation.Horizontal }; foreach (var b in new[] { colour, fill, connector, outlineColour }) { b.Margin = new Thickness(0,0,6,6); colours.Children.Add(b); } body.Children.Add(colours);
        strokePanel.Children.Add(Label("Thickness")); strokePanel.Children.Add(width); body.Children.Add(strokePanel);
        effectPanel.Children.Add(effectCaption); effectPanel.Children.Add(effect); body.Children.Add(effectPanel);
        fontPanel.Children.Add(Label("Font")); fontPanel.Children.Add(family); fontPanel.Children.Add(CompactRow(Label("Font size"), size, bold, italic, outline)); fontPanel.Children.Add(CompactRow(Label("Outline width"), outlineWidth, Label("Softness"), softness)); body.Children.Add(fontPanel);
        save = Button("Save", () => { if (!Capture()) return; var saved = preferences.SaveStyle(create ? null : draft.Id, draft); ApplyStyle(saved, false); window.Close(); }); save.Classes.Add("capture");
        var actions = new DockPanel { LastChildFill = false, Margin = new Thickness(0, 14, 0, 0) };
        var right = CompactRow(Button("Cancel", () => window.Close()), save); DockPanel.SetDock(right, Dock.Right); actions.Children.Add(right);
        if (!create) { var remove = Button("Delete style", () => { preferences.DeleteStyle(draft.Id); preferences.Save(PlatformServices.SettingsPath); StyleCaption(); window.Close(); }); remove.Classes.Add("close"); actions.Children.Add(remove); }
        var bottom = new StackPanel { Spacing = 6 }; bottom.Children.Add(error); bottom.Children.Add(actions); DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        root.Children.Add(new ScrollViewer { Content = body, MaxHeight = BodyHeight(window, 115) }); window.Content = root; Load(); return window;
    }
}
