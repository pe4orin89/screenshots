using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

public static class StyleLifecycleChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static void Isolated(Action action) { var previous = App.Settings; App.Settings = new(); try { action(); } finally { App.Settings = previous; App.Store.SaveSettings(previous); } }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var next in Descendants(child)) yield return next; } }
    private static void Layout(FrameworkElement content, Size size) { content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout(); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("The last chosen style survives settings reload and seeds restored and new tabs without restyling saved objects or resetting manual tab settings", () => Isolated(() =>
        {
            var backup = App.Store.Workspace.Load(); var widths = ToolStyleDefaults.Complete(); widths[EditorTool.Arrow] = 12; var saved = TextStyleService.Create("Remember me", new Annotation { FontFamily = "Arial", FontSize = 41, Color = "#FFCC3344", TextOutlineWidth = 1 }, widths);
            var first = new MainWindow(true, true); MainWindow? restarted = null;
            try
            {
                first.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Text); var surface = (DrawingSurface)first.FindName("Surface"); ((ComboBox)first.FindName("StylesInput")).SelectedItem = saved; Require(App.Store.LoadSettings().LastSelectedStyleId == saved.Id, "Choosing a preset was not persisted");
                var original = new Annotation { Tool = EditorTool.Text, X = 30, Y = 35, Text = "Keep this appearance", FontSize = 17, Color = "#FF22AA55" }; surface.Add(original); surface.UpdateSelected(a => { a.FontSize = 17; a.Color = "#FF22AA55"; }); var expected = PrototypeService.Pixels(surface.RenderBitmap()); var workspace = new ScreenshotWorkspace(); var tab = workspace.Add(surface.ExportSession(), "Saved document"); App.Store.Workspace.Save(workspace.Tabs, tab.Id);
                App.Settings = App.Store.LoadSettings(); restarted = new MainWindow(true, true); var restored = (DrawingSurface)restarted.FindName("Surface"); var selected = (ComboBox)restarted.FindName("StylesInput"); Require(selected.SelectedItem is SavedTextStyle s && s.Id == saved.Id && restored.CurrentStyle.FontSize == 41 && restored.NewObject(EditorTool.Arrow, new Point()).Thickness == 12 && !restored.CanUndo, "Startup did not select or initialise the remembered preset");
                restarted.InitializeWorkspace(); Require(restored.Selected is { FontSize: 17, Color: "#FF22AA55" } && PrototypeService.Pixels(restored.RenderBitmap()).SequenceEqual(expected) && !restored.CanUndo && restored.CurrentStyle.FontSize == 41, "Restoring a preset altered saved text, pixels or undo");
                var apply = (Button)restarted.FindName("ApplyTextStyleButton"); Require(apply.IsEnabled, "An automatically selected preset cannot be explicitly applied"); apply.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Require(restored.Selected is { FontSize: 41, Color: "#FFCC3344" } && restored.CanUndo, "Apply did not work for the already selected preset"); restored.Undo(); Require(restored.Selected!.FontSize == 17, "Explicit style application cannot be undone");
                restarted.PrepareRenderPreview(SelfTest.MakeSample(350, 220), EditorTool.Arrow); Require(restored.Objects.Count == 0 && !restored.CanUndo && restored.NewObject(EditorTool.Arrow, new Point()).Thickness == 12 && restored.CurrentStyle.FontSize == 41, "A new screenshot does not use the remembered drawing defaults"); restored.SetStrokeThickness(19);
                var tabs = (StackPanel)restarted.FindName("TabsPanel"); Button TabButton(int index) => (Button)((StackPanel)((Border)tabs.Children[index]).Child).Children[0]; TabButton(0).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); TabButton(1).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Require(restored.NewObject(EditorTool.Arrow, new Point()).Thickness == 19, "Switching an existing tab reset a manual width to the preset");
                ((Button)restarted.FindName("AddTabButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Require(restored.CanvasColor == "#FFFFFFFF" && restored.NewObject(EditorTool.Arrow, new Point()).Thickness == 19 && restored.CurrentStyle.FontSize == 41, "A new sketch discarded the current drawing defaults");
            }
            finally { first.DisposeRenderPreview(); restarted?.DisposeRenderPreview(); App.Store.Workspace.Save(backup.Tabs, backup.ActiveId); }
        }));
        check("Deleting a style from its card clears every editor's preset selection and the remembered ID while preserving rendered objects", () => Isolated(() =>
        {
            var removed = TextStyleService.Create("Delete this", new Annotation { FontSize = 39 }); TextStyleService.Create("Keep this", new Annotation { FontSize = 24 }); TextStyleService.RememberSelection(removed.Id); var first = new MainWindow(true, true); var second = new MainWindow(true, true); var dialog = new StyleEditorDialog(removed, false);
            try
            {
                foreach (var window in new[] { first, second }) { window.PrepareRenderPreview(SelfTest.MakeSample(500, 300), EditorTool.Text); ((DrawingSurface)window.FindName("Surface")).Add(new Annotation { Tool = EditorTool.Text, X = 30, Y = 35, Text = "Unchanged", FontSize = 19 }); }
                var surfaces = new[] { (DrawingSurface)first.FindName("Surface"), (DrawingSurface)second.FindName("Surface") }; var pixels = surfaces.Select(s => PrototypeService.Pixels(s.RenderBitmap())).ToArray(); var undo = surfaces.Select(s => s.ExportSession().Undo.Count).ToArray(); var content = (FrameworkElement)dialog.Content; Layout(content, new Size(670, 650)); var nodes = Descendants(content).ToArray(); var delete = nodes.OfType<Button>().Single(n => n.Name == "StyleDeleteButton"); var save = nodes.OfType<Button>().Single(n => n.Name == "StyleSaveButton"); var cancel = nodes.OfType<Button>().Single(n => Equals(n.Content, L.T("Отмена"))); nodes.OfType<TextBox>().Single(n => n.Name == "StyleNameInput").Text = ""; Require(delete.IsEnabled && !save.IsEnabled, "Delete incorrectly depends on valid draft fields");
                foreach (string theme in new[] { "blue", "graphite", "light" }) foreach (double font in new[] { 13.0, 18.0 }) foreach (var size in new[] { new Size(540, 400), new Size(670, 650) })
                {
                    ThemeService.Apply(theme); dialog.FontSize = font; Layout(content, size); var d = delete.TransformToAncestor(content).TransformBounds(new Rect(delete.RenderSize)); var c = cancel.TransformToAncestor(content).TransformBounds(new Rect(cancel.RenderSize)); var b = save.TransformToAncestor(content).TransformBounds(new Rect(save.RenderSize)); Require(d.Left >= 0 && d.Bottom <= size.Height && d.Right + 8 <= c.Left && c.Right + 5 <= b.Left && b.Bottom <= size.Height && b.Right <= size.Width && delete.ActualHeight >= 28, "Delete, Cancel and Save overlap or are clipped");
                    var name = nodes.OfType<TextBox>().Single(n => n.Name == "StyleNameInput");
                    var tool = nodes.OfType<ComboBox>().Single(n => n.Name == "StyleToolInput");
                    Require(Math.Abs(name.ActualHeight - tool.ActualHeight) < .5 && name.ActualHeight is >= 27 and <= 29,
                        $"Unexpected field heights with {theme} at font size {font}: name {name.ActualHeight}, tool {tool.ActualHeight}");
                }
                ThemeService.Apply("blue"); dialog.FontSize = 13; Layout(content, new Size(670, 650)); var image = new RenderTargetBitmap(670, 650, 96, 96, PixelFormats.Pbgra32); image.Render(content); Storage.SaveImage(image, Path.Combine(root, "style-delete-card.png"));
                Require(dialog.TryDelete() && dialog.DeletedStyle?.Id == removed.Id && dialog.SavedStyle == null, "The card cannot delete its original preset"); var loaded = App.Store.LoadSettings(); Require(loaded.TextStyles.Single().Name == "Keep this" && loaded.LastSelectedStyleId == null, "Deleting the remembered preset left a dangling selection or removed another preset");
                for (int i = 0; i < surfaces.Length; i++) Require(PrototypeService.Pixels(surfaces[i].RenderBitmap()).SequenceEqual(pixels[i]) && surfaces[i].Selected!.FontSize == 19 && surfaces[i].ExportSession().Undo.Count == undo[i], "Deleting a preset changed a document or its undo history");
                foreach (var window in new[] { first, second }) Require(((ComboBox)window.FindName("StylesInput")).SelectedItem == null && !((Button)window.FindName("ApplyTextStyleButton")).IsEnabled && !((Button)window.FindName("EditTextStyleButton")).IsEnabled, "An editor still exposes the deleted preset");
                var newWindow = new MainWindow(true, true); try { Require(((ComboBox)newWindow.FindName("StylesInput")).SelectedItem == null && ((DrawingSurface)newWindow.FindName("Surface")).NewObject(EditorTool.Arrow, new Point()).Thickness == 6, "A deleted preset was chosen again at startup"); } finally { newWindow.DisposeRenderPreview(); }
                var newCard = new StyleEditorDialog(removed, true); try { Layout((FrameworkElement)newCard.Content, new Size(670, 650)); Require(Descendants((FrameworkElement)newCard.Content).OfType<Button>().Single(n => n.Name == "StyleDeleteButton").Visibility == Visibility.Collapsed && !newCard.TryDelete(), "A new unsaved card can delete a saved preset"); } finally { newCard.Close(); }
            }
            finally { dialog.Close(); first.DisposeRenderPreview(); second.DisposeRenderPreview(); ThemeService.Apply("blue"); }
        }));
        check("Remembered styles use stable IDs across renaming, deletion of other presets, card saves and stale settings", () => Isolated(() =>
        {
            var first = TextStyleService.Create("First", new Annotation()); var second = TextStyleService.Create("Second", new Annotation()); TextStyleService.RememberSelection(first.Id); var draft = TextStyleService.Copy(first); draft.Name = "Renamed"; TextStyleService.SaveEdited(first.Id, draft, true); var loaded = App.Store.LoadSettings(); Require(loaded.LastSelectedStyleId == first.Id && loaded.TextStyles.Single(s => s.Id == first.Id).Name == "Renamed", "Renaming invalidated the remembered preset");
            TextStyleService.RememberSelection(second.Id); TextStyleService.Delete(first.Id); Require(App.Store.LoadSettings().LastSelectedStyleId == second.Id && TextStyleService.Remembered?.Id == second.Id, "Deleting another preset reset the current choice");
            var card = new StyleEditorDialog(TextStyleService.Draft("Created in card", new Annotation { FontSize = 35 }), true); try { Require(card.TrySave() && card.SavedStyle != null && App.Store.LoadSettings().LastSelectedStyleId == card.SavedStyle.Id, "Saving a new card did not remember it"); } finally { card.Close(); }
            var stale = new AppSettings { TextStyles = App.Settings.TextStyles, LastSelectedStyleId = Guid.NewGuid() }; var store = new Storage(Path.Combine(root, "stale-style-selection")); store.SaveSettings(stale); Require(store.LoadSettings().LastSelectedStyleId == null && store.LoadSettings().TextStyles.Count == stale.TextStyles.Count, "A missing preset ID is not handled safely");
        }));
        check("Failed deletion and selection persistence restore both the preset list and remembered ID without notifying editors", () => Isolated(() =>
        {
            var first = TextStyleService.Create("Safe", new Annotation()); var second = TextStyleService.Create("Other", new Annotation()); TextStyleService.RememberSelection(first.Id); var list = App.Settings.TextStyles; string path = Path.Combine(App.Store.Root, "settings.json"); string before = File.ReadAllText(path); int events = 0; void OnChange() => events++; TextStyleService.Changed += OnChange;
            try
            {
                using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    foreach (Action action in new Action[] { () => TextStyleService.RememberSelection(second.Id), () => TextStyleService.Delete(first.Id) })
                    { bool failed = false; try { action(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { failed = true; } Require(failed && ReferenceEquals(App.Settings.TextStyles, list) && App.Settings.LastSelectedStyleId == first.Id && events == 0, "A failed save changed the remembered ID or preset list"); }
                }
                Require(File.ReadAllText(path) == before, "Failed operations changed the persisted settings"); TextStyleService.Delete(first.Id); Require(events == 1 && App.Settings.LastSelectedStyleId == null && App.Store.LoadSettings().TextStyles.Single().Id == second.Id, "Deletion cannot recover after a write failure");
            }
            finally { TextStyleService.Changed -= OnChange; }
        }));
    }
}
