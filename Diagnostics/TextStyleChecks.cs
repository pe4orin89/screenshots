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

public static class TextStyleChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var next in Descendants(child)) yield return next; } }
    private static void Isolated(Action action)
    {
        var previous = App.Settings; App.Settings = new();
        try { action(); } finally { App.Settings = previous; App.Store.SaveSettings(previous); }
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Shared styles can be opened with no document and applied through the toolbar to arrows and mixed selections", () => Isolated(() =>
        {
            var widths = ToolStyleDefaults.Complete(); widths[EditorTool.Arrow] = 9; widths[EditorTool.Rectangle] = 2.5; var style = TextStyleService.Create("Shared", new Annotation { FontSize = 26 }, widths); var window = new MainWindow(true, true);
            try
            {
                var surface = (DrawingSurface)window.FindName("Surface"); var styles = (Button)window.FindName("StylesButton"); var input = (ComboBox)window.FindName("StylesInput"); var popup = (Popup)window.FindName("StylesPopup"); var content = (FrameworkElement)window.Content;
                void OpenStyles()
                {
                    content.Measure(new Size(1000, 560)); content.Arrange(new Rect(0, 0, 1000, 560)); content.UpdateLayout(); Require(styles.IsEnabled && styles.Visibility == Visibility.Visible && styles.ActualHeight > 20, "Styles action is unavailable in this context");
                    styles.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Require(Equals(popup.ReadLocalValue(Popup.IsOpenProperty), true), "Styles button did not request its popup"); var child = (FrameworkElement)popup.Child; child.Measure(new Size(278, 570)); child.Arrange(new Rect(new Point(), child.DesiredSize)); child.UpdateLayout(); Require(input.Visibility == Visibility.Visible && input.ActualHeight > 20 && input.Items.Count == 1, "Styles popup has no accessible preset selector");
                }
                Require(surface.Image == null, "Empty-editor scenario unexpectedly has an image"); OpenStyles(); input.SelectedItem = style; Require(surface.Image == null && !surface.CanUndo && ((Button)window.FindName("EditTextStyleButton")).IsEnabled && ((Button)window.FindName("NewTextStyleButton")).IsEnabled, "Managing styles requires a screenshot or changes an empty document"); popup.IsOpen = false;
                window.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Arrow); var arrow = new Annotation { Tool = EditorTool.Arrow, X = 20, Y = 30, EndX = 190, EndY = 80, Thickness = 3 }; surface.Add(arrow); OpenStyles(); input.SelectedItem = null; int before = surface.ExportSession().Undo.Count; input.SelectedItem = style; Require(arrow.Thickness == 3 && surface.ExportSession().Undo.Count == before, "Choosing drawing defaults restyled an existing arrow"); ((Button)window.FindName("ApplyTextStyleButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Require(arrow.Thickness == 9 && surface.ExportSession().Undo.Count == before + 1, "An arrow cannot receive its saved style through the toolbar"); popup.IsOpen = false;
                var rectangle = new Annotation { Tool = EditorTool.Rectangle, X = 230, Y = 40, EndX = 340, EndY = 150, Thickness = 14 }; surface.Add(rectangle); surface.SelectAll(); OpenStyles(); input.SelectedItem = null; before = surface.ExportSession().Undo.Count; input.SelectedItem = style; ((Button)window.FindName("ApplyTextStyleButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Require(arrow.Thickness == 9 && rectangle.Thickness == 2.5 && surface.ExportSession().Undo.Count == before + 1, "Mixed selection cannot receive a shared style in one action"); popup.IsOpen = false;
                surface.Select(null); var tools = (StackPanel)window.FindName("ToolsPanel"); tools.Children.OfType<ToggleButton>().Single(b => Equals(b.Tag, EditorTool.Select)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); OpenStyles(); popup.IsOpen = false;
                surface.ClearDocument(); OpenStyles(); popup.IsOpen = false;
            }
            finally { window.DisposeRenderPreview(); }
        }));
        check("Text style names reject duplicate case, whitespace and Unicode forms with recoverable inline validation", () => Isolated(() =>
        {
            TextStyleService.Create("  Мой   стиль ", new Annotation()); TextStyleService.Create("Café", new Annotation());
            foreach (string name in new[] { "мой стиль", "МОЙ   СТИЛЬ", "\tМой\u00a0стиль \r\n", "Cafe\u0301" })
            {
                Require(TextStyleService.ValidateName(name) != null, "Duplicate accepted: " + name); bool rejected = false;
                try { TextStyleService.Create(name, new Annotation()); } catch (ArgumentException) { rejected = true; }
                Require(rejected && App.Settings.TextStyles.Count == 2, "Duplicate create mutated presets");
            }
            Require(TextStyleService.ValidateName(" \t\r\n") != null && TextStyleService.SuggestName("Мой стиль") == "Мой стиль (2)", "Blank validation or name suggestion failed");
            var dialog = new InputDialog(L.T("Сохранить стиль"), L.T("Название стиля"), "мой стиль", n => TextStyleService.ValidateName(n));
            try
            {
                var content = (FrameworkElement)dialog.Content; content.Measure(new Size(460, 400)); content.Arrange(new Rect(new Point(), content.DesiredSize)); content.UpdateLayout(); var nodes = Descendants(content).ToArray();
                var input = nodes.OfType<TextBox>().Single(n => n.Name == "DialogValueInput"); var error = nodes.OfType<TextBlock>().Single(n => n.Name == "InputValidationText"); var save = nodes.OfType<Button>().Single(n => n.Name == "InputSaveButton");
                Require(!save.IsEnabled && error.Visibility == Visibility.Visible && error.Text.Contains("уже существует"), "Duplicate is not explained inline");
                input.Text = " Новый    стиль "; Require(dialog.ValidateInput() && save.IsEnabled && error.Visibility == Visibility.Collapsed, "Correcting a name does not enable Save");
                input.Text = " "; Require(!save.IsEnabled && error.Text == "Введите название стиля.", "Empty style name accepted");
            }
            finally { dialog.Close(); }
        }));
        check("Updating a saved text style retains identity and persists outline and softness without adding another preset", () => Isolated(() =>
        {
            var appearance = new Annotation { FontFamily = "Arial", FontSize = 22, Color = "#FF334455", Fill = "#55223344", Bold = true, TextOutline = true, TextOutlineColor = "#FF2288AA", TextOutlineWidth = 1, TextBlurRadius = .8, Thickness = 19 };
            var created = TextStyleService.Create("Body", appearance); appearance.FontSize = 39; appearance.Italic = true; appearance.TextOutlineWidth = 2.25; appearance.TextBlurRadius = 1.6;
            var updated = TextStyleService.Update(created.Id, appearance); var persisted = App.Store.LoadSettings().TextStyles.Single(); var applied = new Annotation { Thickness = 7 };
            TextStyleService.Apply(persisted, applied);
            Require(updated.Id == created.Id && updated.Name == "Body" && App.Settings.TextStyles.Count == 1 && persisted.Id == created.Id, "Update replaced identity or added a duplicate");
            Require(applied.FontFamily == "Arial" && applied.FontSize == 39 && applied.Bold && applied.Italic && applied.Color == appearance.Color && applied.Fill == appearance.Fill && applied.TextOutline && applied.TextOutlineColor == appearance.TextOutlineColor && applied.TextOutlineWidth == 2.25 && applied.TextBlurRadius == 1.6 && applied.Thickness == 7, "A text style lost appearance or changed a drawing-tool width");
        }));
        check("The editor updates the selected preset and synchronises other windows without reapplying it or creating undo entries", () => Isolated(() =>
        {
            var style = TextStyleService.Create("Caption", new Annotation { FontSize = 24, TextOutlineWidth = 1 });
            var first = new MainWindow(true, true); var second = new MainWindow(true, true);
            try
            {
                foreach (var window in new[] { first, second })
                {
                    window.PrepareRenderPreview(SelfTest.MakeSample(640, 400), EditorTool.Text); var surface = (DrawingSurface)window.FindName("Surface"); surface.Add(new Annotation { Tool = EditorTool.Text, X = 30, Y = 35, Text = "Saved style" }); ((ComboBox)window.FindName("StylesInput")).SelectedItem = style; ((Button)window.FindName("ApplyTextStyleButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                }
                var a = (DrawingSurface)first.FindName("Surface"); var b = (DrawingSurface)second.FindName("Surface");
                a.UpdateSelected(x => { x.FontSize = 42; x.TextOutline = true; x.TextOutlineWidth = 1.25; x.TextBlurRadius = .6; }); Require(a.NewObject(EditorTool.Text, new Point()).FontSize == 24, "Editing text overwrote future text defaults"); ((Button)first.FindName("RememberToolStyleButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); int undoA = a.ExportSession().Undo.Count, undoB = b.ExportSession().Undo.Count;
                var update = (Button)first.FindName("UpdateTextStyleButton"); Require(update.IsEnabled && update.ToolTip.ToString()!.Contains("Caption"), "Update action does not track preset selection"); update.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Require(App.Settings.TextStyles.Single().Id == style.Id && App.Store.LoadSettings().TextStyles.Single().FontSize == 42, "Update button did not persist the selected style");
                Require(((SavedTextStyle)((ComboBox)second.FindName("StylesInput")).SelectedItem).FontSize == 42 && b.Selected!.FontSize == 24 && a.ExportSession().Undo.Count == undoA && b.ExportSession().Undo.Count == undoB, "Refreshing styles changed a document or dropped another window's selection");
                ((ComboBox)second.FindName("StylesInput")).SelectedItem = null; Require(!((Button)second.FindName("UpdateTextStyleButton")).IsEnabled, "Update enabled without a saved style");
                foreach (string theme in new[] { "blue", "graphite", "light" })
                {
                    ThemeService.Apply(theme); var popup = (FrameworkElement)((Popup)first.FindName("StylesPopup")).Child; popup.Measure(new Size(310, 570)); popup.Arrange(new Rect(0, 0, 278, popup.DesiredSize.Height)); popup.UpdateLayout();
                    var create = (Button)first.FindName("NewTextStyleButton"); var updateBounds = update.TransformToAncestor(popup).TransformBounds(new Rect(update.RenderSize)); var createBounds = create.TransformToAncestor(popup).TransformBounds(new Rect(create.RenderSize));
                    Require(update.ActualHeight >= 28 && create.ActualHeight >= 28 && updateBounds.Bottom + 5 <= createBounds.Top && createBounds.Bottom <= popup.ActualHeight, "Preset actions overlap or are clipped");
                    var image = new RenderTargetBitmap(278, Math.Max(1, (int)Math.Ceiling(popup.ActualHeight)), 96, 96, PixelFormats.Pbgra32); image.Render(popup); Storage.SaveImage(image, Path.Combine(root, "styles-" + theme + ".png"));
                }
            }
            finally { first.DisposeRenderPreview(); second.DisposeRenderPreview(); ThemeService.Apply("blue"); }
        }));
        check("Legacy duplicate style names and identities are repaired without losing appearance or reserved suffix names", () =>
        {
            var id = Guid.NewGuid(); var legacy = new AppSettings { TextStyles = new List<SavedTextStyle> {
                new() { Id = id, Name = "  Body  ", FontSize = 14 }, new() { Id = id, Name = "BODY", FontSize = 25 }, new() { Id = Guid.Empty, Name = "Body (2)", FontSize = 31 }, new() { Id = Guid.Empty, Name = " ", FontSize = 42 } } };
            var store = new Storage(Path.Combine(root, "legacy-text-styles")); store.SaveSettings(legacy); var fixedSettings = store.LoadSettings(); var fixedStyles = fixedSettings.TextStyles;
            Require(fixedStyles.Select(s => s.Name).SequenceEqual(new[] { "Body", "BODY (3)", "Body (2)", "Мой стиль" }) && fixedStyles.Select(s => s.FontSize).SequenceEqual(new double[] { 14, 25, 31, 42 }), "Legacy repair lost presets, appearance or an existing suffix name");
            Require(fixedStyles.All(s => s.Id != Guid.Empty) && fixedStyles.Select(s => s.Id).Distinct().Count() == 4, "Legacy IDs are still ambiguous");
            store.SaveSettings(fixedSettings); Require(JsonSerializer.Serialize(fixedSettings) == JsonSerializer.Serialize(store.LoadSettings()), "Style repair is not stable on reload");
        });
        check("The style card validates names, edits per-tool widths, previews changes and saves a renamed preset without changing documents", () => Isolated(() =>
        {
            var saved = TextStyleService.Create("Primary", new Annotation { FontSize = 24, TextOutlineWidth = 1 }); TextStyleService.Create("Other", new Annotation()); var dialog = new StyleEditorDialog(saved, false);
            try
            {
                var content = (FrameworkElement)dialog.Content; void Layout(Size size) { content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout(); } Layout(new Size(670, 650)); var nodes = Descendants(content).ToArray(); var name = nodes.OfType<TextBox>().Single(n => n.Name == "StyleNameInput"); var font = nodes.OfType<TextBox>().Single(n => n.Name == "StyleFontSizeInput"); var save = nodes.OfType<Button>().Single(n => n.Name == "StyleSaveButton");
                name.Text = " OTHER "; Require(!save.IsEnabled && !dialog.TrySave() && App.Settings.TextStyles.Count == 2, "Card permits a duplicate name"); name.Text = "PRIMARY"; Require(save.IsEnabled, "Card rejects its own name"); name.Text = "  Updated   style  "; font.Text = "33";
                var tool = nodes.OfType<ComboBox>().Single(n => n.Name == "StyleToolInput");
                var width = nodes.OfType<TextBox>().Single(n => n.Name == "StyleThicknessInput");
                var widthRow = (Grid)VisualTreeHelper.GetParent(width);
                tool.SelectedValue = EditorTool.Highlight;
                Require(widthRow.Visibility == Visibility.Collapsed, "Highlighter exposes a stroke setting");
                tool.SelectedValue = EditorTool.Arrow;
                Require(widthRow.Visibility == Visibility.Visible, "Arrow stroke setting is missing");
                width.Text = "0"; Require(!save.IsEnabled, "Invalid stroke width accepted");
                width.Text = "14,5";
                tool.SelectedValue = EditorTool.Rectangle; width.Text = "1.5";
                tool.SelectedValue = EditorTool.Arrow;
                Require(width.Text == "14.5" && save.IsEnabled && saved.ToolThickness[EditorTool.Arrow] == 6, "Draft lost its per-tool thickness or mutated a saved style");
                foreach (double fontSize in new[] { 13.0, 18.0 }) foreach (var size in new[] { new Size(540, 400), new Size(670, 650) }) { dialog.FontSize = fontSize; Layout(size); var bounds = save.TransformToAncestor(content).TransformBounds(new Rect(save.RenderSize)); Require(bounds.Bottom <= size.Height && bounds.Right <= size.Width && save.ActualHeight >= 28, "Style card clipped its footer"); }
                Require(dialog.TrySave(), "Card cannot save valid edits"); var result = App.Store.LoadSettings().TextStyles.Single(s => s.Id == saved.Id); Require(result.Name == "Updated style" && result.FontSize == 33 && result.ToolThickness[EditorTool.Arrow] == 14.5 && result.ToolThickness[EditorTool.Rectangle] == 1.5 && App.Settings.TextStyles.Count == 2, "Card lost edited preset parameters");
                var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(600, 350)); var text = new Annotation { Tool = EditorTool.Text, Text = "Unchanged", FontSize = 18 }; surface.Add(text); var selected = new Annotation { Tool = EditorTool.Arrow, X = 10, Y = 10, EndX = 100, EndY = 50, Transform = AffineTransform.From(new Matrix(2, 0, 0, 2, 0, 0)) }; surface.Add(selected); int before = surface.ExportSession().Undo.Count; surface.ApplySavedStyle(result);
                Require(selected.Thickness == 7.25 && text.FontSize == 18 && surface.ExportSession().Undo.Count == before + 1 && surface.NewObject(EditorTool.Rectangle, new Point()).Thickness == 2, "Applying a style ignored widths, affected unselected objects/defaults or created extra undo entries");
                surface.Undo(); Require(surface.Objects.Single(a => a.Id == selected.Id).Thickness == 4, "Applying a style cannot be undone");
                Layout(new Size(670, 650)); var image = new RenderTargetBitmap(670, 650, 96, 96, PixelFormats.Pbgra32); image.Render(content); Storage.SaveImage(image, Path.Combine(root, "style-card.png"));
            }
            finally { dialog.Close(); }
        }));
        check("A failed style save rolls back memory, leaves persisted presets intact and emits no update event", () => Isolated(() =>
        {
            var created = TextStyleService.Create("Safe", new Annotation { FontSize = 24 }); string path = Path.Combine(App.Store.Root, "settings.json"); string before = File.ReadAllText(path); int events = 0; void OnChange() => events++; TextStyleService.Changed += OnChange;
            try
            {
                bool rejected = false; using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                { try { TextStyleService.Update(created.Id, new Annotation { FontSize = 66 }); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { rejected = true; } }
                Require(rejected && events == 0 && App.Settings.TextStyles.Single().FontSize == 24 && File.ReadAllText(path) == before, "Failed persistence changed the visible or stored preset");
            }
            finally { TextStyleService.Changed -= OnChange; }
        }));
    }
}
