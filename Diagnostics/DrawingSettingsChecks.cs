using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class DrawingSettingsChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static string State(DrawingSurface s) => JsonSerializer.Serialize(s.ExportDrawingDefaults());
    private static DrawingSurface Surface()
    {
        var s = new DrawingSurface(); s.SetDocument(SelfTest.MakeSample(640, 400)); return s;
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var next in Descendants(child)) yield return next;
        }
    }
    private static void Isolated(Action action)
    {
        var old = App.Settings; App.Settings = new();
        try { action(); } finally { App.Settings = old; App.Store.SaveSettings(old); }
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Every drawing tool retains its own colour, fill, width, text and effect settings when switching tools", () =>
        {
            var s = Surface(); var expected = new Dictionary<EditorTool, ToolAppearance>(); int i = 0;
            foreach (var tool in DrawingDefaults.EditableTools)
            {
                s.Tool = tool; int value = ++i;
                s.UpdateSelected(a =>
                {
                    a.Color = $"#FF{value:X2}3366"; a.Fill = $"#80AA{value:X2}CC";
                    a.Thickness = value + 1; a.FontSize = value + 16; a.FontFamily = value % 2 == 0 ? "Arial" : "Segoe UI";
                    a.Bold = value % 2 == 0; a.Italic = value % 3 == 0; a.TextOutlineWidth = 1.25;
                    a.PixelSize = value + 4; a.BlurRadius = value + 2; a.Magnification = 2.5; a.ArrowRoundness = .7;
                });
                expected[tool] = ToolAppearance.From(s.NewObject(tool, new Point()));
            }
            foreach (var tool in DrawingDefaults.EditableTools.Reverse())
            {
                s.Tool = tool;
                Require(JsonSerializer.Serialize(ToolAppearance.From(s.NewObject(tool, new Point()))) == JsonSerializer.Serialize(expected[tool]), "Settings leaked into " + tool);
            }
            Require(!s.CanUndo && s.Objects.Count == 0, "Editing future defaults altered the document");
        });
        check("Editing selected objects never overwrites independent or shared drawing defaults, and remains one undo action", () =>
        {
            foreach (bool shared in new[] { false, true })
            {
                var s = Surface(); s.Tool = EditorTool.Arrow; s.UpdateSelected(a => { a.Color = "#FFFF0000"; a.Thickness = 8; });
                s.SetSharedToolColors(shared); string before = State(s);
                var arrow = s.NewObject(EditorTool.Arrow, new Point(30, 40)); arrow.EndX = 180; arrow.EndY = 110; s.Add(arrow);
                int undo = s.ExportSession().Undo.Count;
                s.UpdateSelected(a => { a.Color = "#FF0000FF"; a.Fill = "#FFCCCCCC"; a.Thickness = 17; });
                Require(State(s) == before && s.NewObject(EditorTool.Arrow, new Point()).Thickness == 8 && arrow.Color == "#FF0000FF", "Selected object changed drawing defaults");
                Require(s.ExportSession().Undo.Count == undo + 1, "Object appearance is not a single undo");
                s.Undo(); Require(s.Selected!.Color == "#FFFF0000" && State(s) == before, "Undo changed tool preferences");
            }
        });
        check("Remember appearance explicitly updates only that tool using displayed sizes without adding an undo entry", () =>
        {
            var s = Surface(); s.Tool = EditorTool.Rectangle; s.UpdateSelected(a => a.Color = "#FF0000FF");
            var rectangle = s.ExportDrawingDefaults().For(EditorTool.Rectangle);
            var arrow = new Annotation { Tool = EditorTool.Arrow, X = 20, Y = 30, EndX = 170, EndY = 90, Thickness = 4, Color = "#FF22AA44", Transform = AffineTransform.From(new Matrix(2, 0, 0, 2, 0, 0)) };
            s.Add(arrow); int undo = s.ExportSession().Undo.Count; s.RememberSelectedAppearance();
            Require(s.NewObject(EditorTool.Arrow, new Point()).Thickness == 8 && s.NewObject(EditorTool.Arrow, new Point()).Color == arrow.Color, "Remember ignored the selected object's display size/colour");
            Require(JsonSerializer.Serialize(s.ExportDrawingDefaults().For(EditorTool.Rectangle)) == JsonSerializer.Serialize(rectangle) && s.ExportSession().Undo.Count == undo, "Remember changed another tool or the document");
        });
        check("Shared colours are reversible overlays, preserve widths and survive workspace and application settings round trips", () =>
        {
            var s = Surface(); s.Tool = EditorTool.Arrow; s.UpdateSelected(a => { a.Color = "#FFFF0000"; a.Thickness = 9; });
            s.Tool = EditorTool.Rectangle; s.UpdateSelected(a => { a.Color = "#FF0000FF"; a.Fill = "#804488AA"; });
            s.SetSharedToolColors(true); s.UpdateSelected(a => { a.Color = "#FF00FF00"; a.Fill = "#40667788"; a.Thickness = 3; });
            Require(s.NewObject(EditorTool.Arrow, new Point()).Color == "#FF00FF00" && s.NewObject(EditorTool.Arrow, new Point()).Fill == "#40667788" && s.NewObject(EditorTool.Arrow, new Point()).Thickness == 9, "Common colours merged widths or did not reach other tools");
            var workspace = new ScreenshotWorkspace(); var tab = workspace.Add(s.ExportSession(), "shared");
            var store = new Storage(Path.Combine(root, "independent-tool-roundtrip")); store.Workspace.Save(workspace.Tabs, tab.Id);
            store.SaveSettings(new AppSettings { DrawingDefaults = s.ExportDrawingDefaults() });
            var restored = Surface(); restored.RestoreSession(store.Workspace.Load().Tabs.Single().State);
            Require(restored.SharedToolColors && State(restored) == State(s), "Workspace lost common colours or independent profiles");
            var settings = Surface(); settings.ImportDrawingDefaults(store.LoadSettings().DrawingDefaults!);
            foreach (var surface in new[] { s, restored, settings })
            {
                surface.SetSharedToolColors(false);
                Require(surface.NewObject(EditorTool.Arrow, new Point()).Color == "#FFFF0000" && surface.NewObject(EditorTool.Rectangle, new Point()).Color == "#FF0000FF" && surface.NewObject(EditorTool.Rectangle, new Point()).Fill == "#804488AA" && surface.NewObject(EditorTool.Rectangle, new Point()).Thickness == 3, "Turning common colours off did not restore the independent profiles");
            }
        });
        check("Legacy session styles migrate to complete independent profiles and exported sessions do not share mutable settings", () =>
        {
            var old = new EditorSessionState { Document = new DocumentSnapshot { Image = SelfTest.MakeSample(320, 200) }, Tool = EditorTool.Text, Style = new Annotation { Color = "#FF123456", FontFamily = "Arial", FontSize = 31 }, ToolThickness = new() { [EditorTool.Arrow] = 12 } };
            var s = Surface(); s.RestoreSession(old); var snapshot = s.ExportSession();
            Require(s.NewObject(EditorTool.Arrow, new Point()).Thickness == 12 && s.NewObject(EditorTool.Rectangle, new Point()).Thickness == 2 && s.NewObject(EditorTool.Text, new Point()).FontSize == 31 && s.NewObject(EditorTool.Text, new Point()).Color == "#FF123456", "Legacy defaults were not migrated");
            s.UpdateSelected(a => { a.Color = "#FFABCDEF"; a.FontSize = 47; });
            Require(snapshot.ToolSettings!.For(EditorTool.Text).FontSize == 31 && !snapshot.ToolSettings.SharedColors, "Drawing changes mutated a previously exported session");
        });
        check("Saved presets contain every tool profile and apply mixed selected objects atomically without changing future defaults", () => Isolated(() =>
        {
            var source = Surface(); source.Tool = EditorTool.Arrow; source.UpdateSelected(a => { a.Color = "#FFFF0000"; a.Thickness = 11; });
            source.Tool = EditorTool.Rectangle; source.UpdateSelected(a => { a.Color = "#FF0000FF"; a.Fill = "#80446688"; a.Thickness = 3; });
            source.Tool = EditorTool.Blur; source.UpdateSelected(a => a.BlurRadius = 54);
            var saved = TextStyleService.SaveEdited(null, source.CaptureStyleSet("Independent"), true);
            var reloaded = App.Store.LoadSettings().TextStyles.Single();
            Require(reloaded.ToolSettings!.For(EditorTool.Arrow).Color == "#FFFF0000" && reloaded.ToolSettings.For(EditorTool.Rectangle).Color == "#FF0000FF" && reloaded.ToolSettings.For(EditorTool.Blur).BlurRadius == 54, "Style lost per-tool settings");
            var target = Surface(); var arrow = target.NewObject(EditorTool.Arrow, new Point(20, 20)); arrow.EndX = 140; arrow.EndY = 90; target.Add(arrow);
            var rectangle = target.NewObject(EditorTool.Rectangle, new Point(230, 30)); rectangle.EndX = 350; rectangle.EndY = 140; target.Add(rectangle); target.SelectAll();
            string defaults = State(target); int undo = target.ExportSession().Undo.Count;
            target.ApplySavedStyle(reloaded);
            Require(arrow.Thickness == 11 && arrow.Color == "#FFFF0000" && rectangle.Thickness == 3 && rectangle.Fill == "#80446688" && target.ExportSession().Undo.Count == undo + 1 && State(target) == defaults, "Applying a preset changed defaults or ignored individual profiles");
            target.Undo(); Require(target.Objects.Single(a => a.Id == arrow.Id).Thickness == 6, "Mixed preset application cannot be undone");
            target.ImportDrawingDefaults(reloaded.ToolSettings); Require(target.NewObject(EditorTool.Blur, new Point()).BlurRadius == 54, "Loading a preset lost effect settings");
        }));
        check("Toolbar colour editing identifies object/default scope, retains tool colours and disables shared switching for a selection", () => Isolated(() =>
        {
            var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Arrow);
                var s = (DrawingSurface)window.FindName("Surface"); var picker = (ColorChoice)window.FindName("ColorInput");
                void Tool(EditorTool tool) => ((StackPanel)window.FindName("ToolsPanel")).Children.OfType<ToggleButton>().Single(b => Equals(b.Tag, tool)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                picker.Choose("#FFFF0000"); Tool(EditorTool.Rectangle); picker.Choose("#FF0000FF"); Tool(EditorTool.Arrow);
                Require(picker.ColorHex == "#FFFF0000" && s.NewObject(EditorTool.Rectangle, new Point()).Color == "#FF0000FF", "Colour toolbar still acts globally");
                var scope = (TextBlock)window.FindName("EditingScopeText"); var shared = (CheckBox)window.FindName("SharedColorsInput");
                Require(scope.Text == L.T("Настройки инструмента") && shared.IsEnabled, "Tool-settings scope is unclear");
                var arrow = s.NewObject(EditorTool.Arrow, new Point(30, 40)); arrow.EndX = 200; arrow.EndY = 80; s.Add(arrow); picker.Choose("#FF22AA55");
                Require(scope.Text == L.T("Выбранный объект") && !shared.IsEnabled && arrow.Color == "#FF22AA55" && s.NewObject(EditorTool.Arrow, new Point()).Color == "#FFFF0000", "Selected colour editing changed future drawings");
                ((Button)window.FindName("RememberToolStyleButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(s.NewObject(EditorTool.Arrow, new Point()).Color == arrow.Color && s.NewObject(EditorTool.Rectangle, new Point()).Color == "#FF0000FF", "Remember command is unavailable or global");
                Tool(EditorTool.Arrow); Require(shared.IsEnabled && s.SelectionCount == 0, "Tool button did not return to new-object scope");
                foreach (string theme in new[] { "blue", "graphite", "light" })
                {
                    ThemeService.Apply(theme); var popup = (FrameworkElement)((Popup)window.FindName("ColorPopup")).Child;
                    popup.Measure(new Size(300, 900)); popup.Arrange(new Rect(new Point(), popup.DesiredSize)); popup.UpdateLayout();
                    var bounds = shared.TransformToAncestor(popup).TransformBounds(new Rect(shared.RenderSize));
                    Require(bounds.Left >= 0 && bounds.Right <= popup.ActualWidth && shared.ActualHeight >= 16, "Shared colour checkbox is clipped in " + theme);
                    var image = new RenderTargetBitmap((int)Math.Ceiling(popup.ActualWidth), (int)Math.Ceiling(popup.ActualHeight), 96, 96, PixelFormats.Pbgra32); image.Render(popup);
                    Storage.SaveImage(image, Path.Combine(root, "tool-colours-" + theme + ".png"));
                }
            }
            finally { window.DisposeRenderPreview(); ThemeService.Apply("blue"); }
        }));
        check("The style card edits fonts and effects per tool, keeps separate colours and recovers from invalid shared-colour toggling", () => Isolated(() =>
        {
            var defaults = DrawingDefaults.Create(); defaults.Tools[EditorTool.Text].Color = "#FFFF0000"; defaults.Tools[EditorTool.ProcessBlock].Color = "#FF0000FF";
            var style = new SavedTextStyle { Name = "Tool card", ToolSettings = defaults }; var dialog = new StyleEditorDialog(style, true);
            try
            {
                var content = (FrameworkElement)dialog.Content;
                void Layout() { content.Measure(new Size(670, 720)); content.Arrange(new Rect(0, 0, 670, 720)); content.UpdateLayout(); }
                Layout(); var tabs = Descendants(content).OfType<TabControl>().Single(); var picker = Descendants(content).OfType<ComboBox>().Single(n => n.Name == "StyleToolInput");
                var font = Descendants(content).OfType<TextBox>().Single(n => n.Name == "StyleFontSizeInput"); font.Text = "37";
                picker.SelectedValue = EditorTool.ProcessBlock; font.Text = "19"; picker.SelectedValue = EditorTool.Text;
                Require(font.Text == "37", "Changing a block font overwrote the text font");
                picker.SelectedValue = EditorTool.Blur; Layout(); var effect = Descendants(content).OfType<TextBox>().Single(n => n.Name == "StyleEffectInput"); effect.Text = "51";
                var shared = Descendants(content).OfType<CheckBox>().Single(n => n.Name == "StyleSharedColorsInput"); effect.Text = "0"; shared.IsChecked = true;
                Require(shared.IsChecked == false && !dialog.TrySave(), "Invalid effect toggled common mode or was saved");
                effect.Text = "51"; tabs.SelectedIndex = 0; picker.SelectedValue = EditorTool.ProcessBlock; Layout();
                var image = new RenderTargetBitmap(670, 720, 96, 96, PixelFormats.Pbgra32); image.Render(content); Storage.SaveImage(image, Path.Combine(root, "independent-style-card.png"));
                Require(dialog.TrySave(), "Valid per-tool card cannot save");
                var result = dialog.SavedStyle!.ToolSettings!;
                Require(result.For(EditorTool.Text).FontSize == 37 && result.For(EditorTool.ProcessBlock).FontSize == 19 && result.For(EditorTool.Blur).BlurRadius == 51 && result.For(EditorTool.Text).Color == "#FFFF0000" && result.For(EditorTool.ProcessBlock).Color == "#FF0000FF", "Card merged profiles or lost colour/effect settings");
            }
            finally { dialog.Close(); }
        }));
    }
}
