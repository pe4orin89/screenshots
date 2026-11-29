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

namespace Screenshots.Diagnostics;

public static class PaletteAndStartupChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private sealed class Registration : AutostartService.IRegistration
    {
        public string? Command { get; set; }
        public bool DisabledInWindows { get; set; }
        public bool Denied { get; set; }
        public bool Legacy { get; set; }
        public int Writes { get; private set; }
        public void Write(string command) { if (Denied) throw new UnauthorizedAccessException("Denied in test store"); Command = command; Writes++; }
        public void Remove() { if (Denied) throw new UnauthorizedAccessException("Denied in test store"); Command = null; Legacy = false; }
        public void RemoveLegacy() => Legacy = false;
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Startup repairs missing and moved registrations without changing the desired checkbox or touching real Windows startup", () =>
        {
            var registry = new Registration { Legacy = true }; string data = Path.Combine(root, "profile with spaces");
            string first = Path.Combine(root, "old folder", "Screenshots.exe"), moved = Path.Combine(root, "new folder", "Screenshots.exe");
            Require(AutostartService.Reconcile(true, first, data, registry) && registry.Writes == 1 && !registry.Legacy, "Startup was not registered or old duplicate remains");
            AutostartService.Reconcile(true, first, data, registry); Require(registry.Writes == 1, "Correct registration was rewritten");
            registry.Command = null; AutostartService.Reconcile(true, first, data, registry); Require(registry.Writes == 2, "Missing registration required toggling the checkbox");
            AutostartService.Reconcile(true, moved, data, registry); Require(registry.Command == AutostartService.ExpectedCommand(moved, data), "Moving the EXE kept the old startup path");
            registry.DisabledInWindows = true; string previous = registry.Command!;
            Require(!AutostartService.Reconcile(true, first, data, registry) && registry.Command == previous, "Explicit Windows disablement was bypassed");
            AutostartService.Reconcile(false, moved, data, registry); Require(registry.Command == null, "Disabling did not remove our registration");
            registry.DisabledInWindows = false; registry.Denied = true;
            try { AutostartService.Reconcile(true, first, data, registry); throw new InvalidOperationException("Denied registration was reported as successful"); } catch (UnauthorizedAccessException) { }
        });
        check("Background and independent diagram arrow colours persist through style update, restart, drawing, undo and project reload", () =>
        {
            var old = App.Settings; App.Settings = new AppSettings();
            try
            {
                var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(700, 400));
                var style = TextStyleService.Create("Three colours", new Annotation { Color = "#FF123456", Fill = "#804488AA", ConnectorColor = "#FF22CC66" });
                style = TextStyleService.Update(style.Id, new Annotation { Color = style.Color, Fill = "#A03377BB", ConnectorColor = "#FF9933CC" }, remember: true);
                App.Settings = App.Store.LoadSettings(); var reloaded = App.Settings.TextStyles.Single();
                Require(reloaded.Fill == "#A03377BB" && reloaded.ConnectorColor == "#FF9933CC" && TextStyleService.Remembered?.Id == style.Id, "Restart lost a style colour");
                surface.ApplyStyleDefaults(reloaded);
                var a = surface.NewObject(EditorTool.ProcessBlock, new Point(30, 50)); a.EndX = 240; a.EndY = 160;
                var b = surface.NewObject(EditorTool.ProcessBlock, new Point(400, 50)); b.EndX = 620; b.EndY = 160;
                surface.Add(a); surface.Add(b); var edge = surface.ConnectBlocks(a.Id, b.Id);
                Require(a.Fill == reloaded.Fill && edge.Color == reloaded.ConnectorColor && a.Color == reloaded.Color, "Drawing replaced the saved background or mixed arrow/text colours");
                surface.Select(a); int undo = surface.ExportSession().Undo.Count;
                surface.SetConnectorColor("#FF0088AA"); Require(edge.Color == "#FF0088AA" && a.Color == style.Color && a.Fill == reloaded.Fill && surface.ExportSession().Undo.Count == undo + 1, "Arrow change affected text/fill or was not one undo action");
                surface.Undo(); edge = surface.Objects.Single(x => x.Tool == EditorTool.ProcessConnector); Require(edge.Color == reloaded.ConnectorColor, "Undo lost the old arrow colour");
                surface.Select(surface.Objects.Single(x => x.Id == edge.SourceBlockId));
                var transparent = TextStyleService.Copy(reloaded); transparent.Fill = "#00000000"; transparent.ConnectorColor = "#FF55AA00";
                undo = surface.ExportSession().Undo.Count; surface.ApplySavedStyle(transparent);
                Require(surface.Objects.Single(x => x.Tool == EditorTool.ProcessConnector).Color == transparent.ConnectorColor && surface.ExportSession().Undo.Count == undo + 1, "Applying a block style did not update its arrows atomically");
                var next = surface.NewObject(EditorTool.ProcessBlock, new Point(20, 250)); Require(next.Fill == reloaded.Fill, "Restyling a selected block overwrote new-object defaults"); surface.ApplyStyleDefaults(transparent); next = surface.NewObject(EditorTool.ProcessBlock, new Point(20, 250)); Require(next.Fill == "#00000000", "Transparent style was replaced by a forced white fill");
                string file = Path.Combine(root, "three-colours.shot"); ProjectFile.Save(file, surface.Snapshot());
                var doc = ProjectFile.Load(file); Require(doc.Objects.Single(x => x.Id == a.Id).ConnectorColor == transparent.ConnectorColor, "Project dropped the separate colour");
                var legacy = JsonSerializer.Deserialize<SavedTextStyle>("{\"Color\":\"#FF556677\"}")!; var annotation = new Annotation { Tool = EditorTool.ProcessConnector }; TextStyleService.Apply(legacy, annotation);
                Require(annotation.Color == legacy.Color && legacy.ConnectorColor == null, "Old styles changed appearance");
            }
            finally { App.Settings = old; App.Store.SaveSettings(old); }
        });
        check("Quick colour controls expose swatches and current selection without duplicate HEX fields in every theme", () =>
        {
            foreach (string theme in new[] { "blue", "graphite", "light" })
            {
                ThemeService.Apply(theme); var window = new MainWindow(true, true);
                try
                {
                    window.PrepareRenderPreview(SelfTest.MakeSample(700, 400), EditorTool.ProcessBlock);
                    foreach (string name in new[] { "ColorInput", "FillInput", "ConnectorColorInput", "CanvasColourInput" })
                    {
                        var choice = (ColorChoice)window.FindName(name); Require(choice.Swatches.Children.Count == ColorPalette.Colors.Length && !Descendants(choice).OfType<TextBox>().Any(), "Quick selector has no palette or still has an inline HEX input");
                        choice.ColorHex = ColorPalette.Colors[2]; Require(choice.SelectedSwatchCount >= 1, "Current preset is not marked");
                        choice.ColorHex = "#802A9BCD"; Require(choice.SelectedSwatchCount == 0, "Custom colour leaves a stale selected preset");
                    }
                    var popup = (Popup)window.FindName("ColorPopup"); var child = (FrameworkElement)popup.Child; child.Measure(new Size(300, 570)); child.Arrange(new Rect(0, 0, 300, 570)); child.UpdateLayout();
                    var bitmap = new RenderTargetBitmap(300, 570, 96, 96, PixelFormats.Pbgra32); bitmap.Render(child); Storage.SaveImage(bitmap, Path.Combine(root, "quick-colours-" + theme + ".png"));
                    byte[] pixels = new byte[300 * 570 * 4]; bitmap.CopyPixels(pixels, 300 * 4, 0); int red = 0;
                    for (int i = 0; i < pixels.Length; i += 4) if (pixels[i + 2] > 180 && pixels[i + 2] > pixels[i] * 1.4 && pixels[i + 1] < 150) red++;
                    Require(red > 40, "Preset colours were not actually painted");
                    var fill = (ColorChoice)window.FindName("FillInput"); var surface = (DrawingSurface)window.FindName("Surface"); fill.Choose("#8077AA22"); Require(surface.CurrentStyle.Fill == "#8077AA22", "Fill swatch did not reach drawing defaults");
                }
                finally { window.DisposeRenderPreview(); }
            }
            ThemeService.Apply("blue");
        });
    }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
}
