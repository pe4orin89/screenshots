using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class RevisionNineChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Pinned image sets the actual Windows topmost flag and its switch updates the native window", () =>
        {
            var pin = new PinWindow(SelfTest.MakeSample(600, 400));
            try
            {
                // Create only the test window handle; never show or activate a window over the user's desktop.
                IntPtr handle = new WindowInteropHelper(pin).EnsureHandle(); Require(pin.Topmost && Native.IsAlwaysOnTop(handle), "Pinned image does not have WS_EX_TOPMOST");
                var content = (FrameworkElement)pin.Content; Layout(content, new Size(700, 500)); var toggle = Descendants(content).OfType<ToggleButton>().Single(x => x.Name == "PinOnTopButton");
                toggle.IsChecked = false; Require(!pin.Topmost && !Native.IsAlwaysOnTop(handle), "Turning pinning off left the window topmost");
                toggle.IsChecked = true; Require(pin.Topmost && Native.IsAlwaysOnTop(handle), "Turning pinning back on did not reach Windows");
            }
            finally { pin.Close(); }
        });
        check("Font-size slider updates the selected text and one drag is a single undo operation", () =>
        {
            var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(900, 600), EditorTool.Text); var s = (DrawingSurface)window.FindName("Surface"); s.Add(new Annotation { Tool = EditorTool.Text, X = 60, Y = 70, Text = "Размер", FontSize = 28 });
                var slider = (Slider)window.FindName("FontSizeSlider"); int history = s.ExportSession().Undo.Count;
                s.BeginPropertyEdit(); slider.Value = Math.Log(48.0 / 6) / Math.Log(100); slider.Value = Math.Log(72.0 / 6) / Math.Log(100); s.EndPropertyEdit();
                Require(s.Selected!.FontSize == 72 && ((TextBox)window.FindName("FontSizeInput")).Text == "72" && s.ExportSession().Undo.Count == history + 1, "Slider did not synchronise font size or added an undo for every tick");
                s.Undo(); Require(s.Selected!.FontSize == 28, "Font slider undo lost the original size"); s.Redo(); Require(s.Selected!.FontSize == 72, "Font slider redo failed");
                s.Add(new Annotation { Tool = EditorTool.Rectangle, X = 150, Y = 170, EndX = 250, EndY = 240 }); Require(!((Button)window.FindName("FontSizeMenuButton")).IsEnabled && ((TextBox)window.FindName("FontSizeInput")).Text == "", "Font slider stayed enabled for a shape");
            }
            finally { window.DisposeRenderPreview(); }
        });
        check("Popup close glyphs are centred on their backgrounds and hover uses a red fill without an outline", () =>
        {
            try
            {
                foreach (string theme in ThemeService.Choices.Select(c => c.Id))
                {
                    ThemeService.Apply(theme); var window = new MainWindow(true, true);
                    try
                    {
                        foreach (string name in new[] { "ColorPopup", "ShapePopup", "StylesPopup", "TransformPopup", "LayersPopup", "CanvasPopup", "FontSizePopup" })
                        {
                            var popup = (Popup)window.FindName(name); var child = (FrameworkElement)popup.Child; Layout(child, new Size(310, 540));
                            var button = Descendants(child).OfType<Button>().First(b => Equals(b.Content, "×")); var chrome = (Border)button.Template.FindName("CloseChrome", button); var glyph = (System.Windows.Shapes.Path)button.Template.FindName("CloseGlyph", button);
                            Rect bounds = glyph.TransformToAncestor(chrome).TransformBounds(new Rect(glyph.RenderSize));
                            Require(Math.Abs(bounds.Left + bounds.Width / 2 - chrome.ActualWidth / 2) <= .5 && Math.Abs(bounds.Top + bounds.Height / 2 - chrome.ActualHeight / 2) <= .5 && chrome.BorderThickness == new Thickness(0), "Popup close is off centre: " + name);
                            var hover = button.Template.Triggers.OfType<Trigger>().Single(t => t.Property == UIElement.IsMouseOverProperty);
                            Require(hover.Setters.OfType<Setter>().Any(s => s.TargetName == "CloseChrome" && s.Property == Border.BackgroundProperty && s.Value is SolidColorBrush b && b.Color.R > b.Color.G) && hover.Setters.OfType<Setter>().All(s => s.Property != Border.BorderBrushProperty), "Close hover does not use the red fill");
                        }
                    }
                    finally { window.DisposeRenderPreview(); }
                }
            }
            finally { ThemeService.Apply("blue"); }
        });
        check("Stitch gap label, input and action buttons share the same vertical centre", () =>
        {
            var window = new StitchWindow();
            try
            {
                var content = (FrameworkElement)window.Content;
                foreach (double font in new[] { 13.0, 18.0 })
                {
                    window.FontSize = font; Layout(content, new Size(950, 690)); var label = Descendants(content).OfType<TextBlock>().Single(x => x.Name == "StitchGapLabel"); var gap = Descendants(content).OfType<TextBox>().Single(x => x.Name == "StitchGapInput"); var direction = Descendants(content).OfType<ComboBox>().Single(x => x.Name == "StitchDirection");
                    double Center(FrameworkElement x) => x.TranslatePoint(new Point(0, x.ActualHeight / 2), content).Y;
                    Require(Math.Abs(Center(label) - Center(gap)) <= .6 && Math.Abs(Center(direction) - Center(gap)) <= .6, "Stitch gap label is not centred");
                    if (font == 13) { var image = new RenderTargetBitmap(950, 690, 96, 96, PixelFormats.Pbgra32); image.Render(content); Storage.SaveImage(image, System.IO.Path.Combine(root, "stitch-alignment.png")); }
                }
            }
            finally { window.Close(); }
        });
    }
    private static void Layout(FrameworkElement element, Size size) { element.Measure(size); element.Arrange(new Rect(size)); element.UpdateLayout(); }
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    { for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) { var child = VisualTreeHelper.GetChild(parent, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; } }
}
