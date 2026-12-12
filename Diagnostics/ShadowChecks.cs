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
using System.Windows.Threading;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

internal static class ShadowChecks
{
    internal static void Run(string root, Action<string, Action> check)
    {
        check("Shape shadows use the silhouette, colour, alpha and offsets with independent spread and blur", () =>
        {
            var surface = new DrawingSurface();
            surface.SetDocument(ImageOperations.Render(220, 160, _ => { }));
            surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = 26, Y = 28, EndX = 56, EndY = 58,
                Color = "#FF245BE0", Fill = "#00000000", Thickness = 2 });
            var rect = surface.Selected!;
            var handles = surface.Bounds(rect);
            var unstyled = surface.RenderBitmap();
            var shadow = new ShadowSettings { Enabled = true, Color = "#80FA3008", OffsetX = 44, OffsetY = 24, Blur = 0 };
            surface.UpdateSelected(a => a.Shadow = shadow);
            var hard = surface.RenderBitmap();
            var edge = Pixel(hard, 70, 62);
            Require(edge.A is >= 120 and <= 128 && edge.R > 240 && edge.G < 59, $"Expected a translucent red shadow, got {edge}");
            Require(Pixel(hard, 84, 65).A == 0 && Pixel(hard, 26, 40) == Pixel(unstyled, 26, 40), "The shadow filled a hollow shape or changed its outline");
            Require(surface.Bounds(rect) == handles && surface.PaintBounds(rect).Right > handles.Right + 40, "Shadow changed the object handles or clipped the visual bounds");

            surface.UpdateSelected(a => a.Shadow = shadow with { Spread = 6 });
            var expanded = surface.RenderBitmap();
            Require(Pixel(expanded, 65, 62).A > 100 && Pixel(hard, 65, 62).A == 0, "Spread did not extend the shadow");
            surface.UpdateSelected(a => a.Shadow = shadow with { Spread = 6, Blur = 8 });
            var blurred = surface.RenderBitmap();
            Require(Pixel(blurred, 62, 62).A > 0 && Pixel(expanded, 62, 62).A == 0 && Pixel(blurred, 65, 62).A < Pixel(expanded, 65, 62).A,
                "Blur did not soften and extend the shadow edge");
            surface.UpdateSelected(a => a.Shadow = shadow with { OffsetX = -20, OffsetY = 42, Color = "#FF22BB44" });
            var moved = surface.RenderBitmap();
            Require(Pixel(moved, 6, 82).G > 165 && Pixel(moved, 70, 62).A == 0, "Moving or recolouring left pixels from the old shadow");
        });

        check("Outlined text retains its shadow through a transform, clipboard, project reload and export", () =>
        {
            var surface = new DrawingSurface();
            surface.SetDocument(ImageOperations.Render(360, 220, _ => { }));
            var shadow = new ShadowSettings { Enabled = true, Color = "#DDEF3A20", OffsetX = 41, OffsetY = 28, Blur = 2, Spread = 3 };
            var turn = Matrix.Identity;
            turn.RotateAt(14, 58, 43);
            surface.Add(new Annotation { Tool = EditorTool.Text, Text = "Aa", X = 58, Y = 43, FontFamily = "Arial", FontSize = 42,
                Color = "#FFFFFFFF", TextOutline = true, TextOutlineWidth = 3, TextOutlineColor = "#FF1857D2",
                Transform = AffineTransform.From(turn), Shadow = shadow });
            var composite = surface.RenderBitmap();
            Require(HasRedShadow(composite) && Pixels(composite).Any(b => b == 255), "The text shadow was not visible with an outline");
            var copy = surface.CopySelection();
            using var data = EditorClipboard.Package(copy, composite);
            var payload = data.Data.GetData(EditorClipboard.Format) ?? throw new InvalidOperationException("Copy did not include editable objects");
            var objects = EditorClipboard.ReadObjects(payload);
            Require(objects.Objects.Single().Shadow == shadow && HasRedShadow(copy.Image), "Copy lost the shadow or clipped its pixels");
            string path = Path.Combine(root, "shadow-text.shot");
            DocumentOutput.Save(path, surface.Snapshot(), surface.RenderBitmap, 90);
            var document = ProjectFile.Load(path);
            var reopened = new DrawingSurface(); reopened.SetDocument(document.Image, document.Objects);
            Require(document.Objects.Single().Shadow == shadow && Pixels(composite).SequenceEqual(Pixels(reopened.RenderBitmap())), "Opening the project altered the text shadow");
            string png = Path.Combine(root, "shadow-text.png");
            DocumentOutput.Save(png, surface.Snapshot(), surface.RenderBitmap, 90);
            Require(HasRedShadow(Storage.LoadImage(png)), "PNG export lost the text shadow");
            Require(JsonSerializer.Deserialize<Annotation>("{\"Tool\":4}")!.Shadow == null, "A legacy figure gained a shadow");
        });

        check("The shape inspector previews shadow edits, cancels them, and applies one undo step", () =>
        {
            var editor = new MainWindow(true, true);
            try
            {
                var canvas = ImageOperations.Render(420, 260, dc => dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, 420, 260)));
                editor.PrepareRenderPreview(canvas, EditorTool.Rectangle);
                var surface = (DrawingSurface)editor.FindName("Surface");
                surface.Add(new Annotation { Tool = EditorTool.Rectangle, X = 60, Y = 42, EndX = 235, EndY = 126, Fill = "#FFE3F2FC", Color = "#FF2964A0" });
                var options = (ShadowEditor)editor.FindName("ShapeShadowOptions");
                var checkbox = Descendants(options).OfType<CheckBox>().Single();
                var dial = Descendants(options).OfType<ShadowOffsetDial>().Single();
                var sliders = Descendants(options).OfType<Slider>().ToArray();
                var before = Pixels(surface.RenderBitmap());
                int undo = surface.ExportSession().Undo.Count;
                void Click(string name) => ((ButtonBase)editor.FindName(name)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                void Open()
                {
                    Click("ToolOptionsButton");
                    var button = (ButtonBase)editor.FindName("ToolOptionsButton");
                    var shape = button.ContextMenu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, L.T("Форма")));
                    shape.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                    var popup = (Popup)editor.FindName("ShapePopup");
                    Require(Equals(popup.ReadLocalValue(Popup.IsOpenProperty), true), "The shape options did not open");
                }

                Open();
                Require(checkbox.IsChecked == false, "New shapes have an enabled shadow");
                checkbox.IsChecked = true;
                options.Measure(new Size(250, 400));
                options.Arrange(new Rect(options.DesiredSize));
                dial.PickAt(new Point(dial.ActualWidth, 0));
                Require(surface.Selected!.Shadow is { OffsetX: 48, OffsetY: -48 }, "The dial did not reach both offset limits");
                dial.PickAt(new Point(dial.ActualWidth / 2, dial.ActualHeight / 2));
                Require(surface.Selected!.Shadow is { OffsetX: 0, OffsetY: 0 }, "The centre of the dial did not clear the offset");
                dial.PickAt(new Point(dial.ActualWidth * .7, dial.ActualHeight * .8));
                Require(surface.Selected!.Shadow is { OffsetX: > 0, OffsetY: > 0 }, "The dial did not move the shadow down and right");
                sliders[2].Value = 0;
                Require(before.SequenceEqual(Pixels(surface.RenderBitmap())), "Zero opacity left a visible shadow");
                sliders[2].Value = 60;
                options.ColorPicker.Choose("#FFAA2408");
                Require(surface.Selected!.Shadow?.Color == "#99AA2408" &&
                    !before.SequenceEqual(Pixels(surface.RenderBitmap())) && surface.ExportSession().Undo.Count == undo,
                    "Opacity did not preview independently of colour without committing");
                Click("CancelShapeOptionsButton");
                Require(surface.Selected!.Shadow == null && before.SequenceEqual(Pixels(surface.RenderBitmap())), "Cancel kept the preview shadow");
                Open();
                checkbox.IsChecked = true;
                sliders[1].Value = 9;
                Click("ApplyShapeOptionsButton");
                Require(surface.Selected!.Shadow is { Enabled: true, Spread: 9 } && surface.ExportSession().Undo.Count == undo + 1, "Apply did not commit one shadow edit");
                surface.Undo();
                Require(surface.Selected!.Shadow == null && before.SequenceEqual(Pixels(surface.RenderBitmap())), "Undo did not restore the original appearance");
                surface.Select(null);
                Open();
                checkbox.IsChecked = true;
                Click("CancelShapeOptionsButton");
                Require(surface.CurrentStyle.Shadow == null, "Cancel kept the preview shadow in the tool defaults");
            }
            finally { editor.DisposeRenderPreview(); }
        });

        check("The style card previews the full shadow and saves separate settings for text and figures", () =>
        {
            var original = App.Settings;
            App.Settings = new AppSettings();
            var dialog = new StyleEditorDialog(new SavedTextStyle { Name = "Shadow preview", ToolSettings = DrawingDefaults.Create() }, true);
            try
            {
                var content = (FrameworkElement)dialog.Content;
                content.Measure(new Size(670, 690)); content.Arrange(new Rect(0, 0, 670, 690)); content.UpdateLayout();
                var picker = Descendants(content).OfType<ComboBox>().Single(control => control.Name == "StyleToolInput");
                var preview = Descendants(content).OfType<Image>().Single(control => control.Name == "StylePreview");
                var options = Descendants(content).OfType<ShadowEditor>().Single();
                var checkbox = Descendants(options).OfType<CheckBox>().Single();
                var dial = Descendants(options).OfType<ShadowOffsetDial>().Single();
                var sliders = Descendants(options).OfType<Slider>().ToArray();
                var before = Pixels((BitmapSource)preview.Source);
                checkbox.IsChecked = true;
                options.ColorPicker.Choose("#FFEF3A20");
                dial.Offset = new Vector(42, 48);
                sliders[0].Value = 14;
                sliders[1].Value = 24;
                sliders[2].Value = 80;
                var withShadow = (BitmapSource)preview.Source;
                Require(!before.SequenceEqual(Pixels(withShadow)) && HasRedShadow(withShadow), "Changing the shadow did not update the style preview");
                Color corner = Pixel(withShadow, 0, 0);
                Require(Enumerable.Range(0, withShadow.PixelWidth).All(x => Pixel(withShadow, x, withShadow.PixelHeight - 1) == corner), "The style preview clipped the shadow at the bottom edge");
                Storage.SaveImage(withShadow, Path.Combine(root, "shadow-style-sample.png"));
                picker.SelectedValue = EditorTool.Ellipse;
                Require(checkbox.IsChecked == false, "A shadow on text leaked into another tool");
                checkbox.IsChecked = true;
                sliders[0].Value = 7;
                Require(dialog.TrySave(), "The style card could not save shadow settings");
                var saved = App.Store.LoadSettings().TextStyles.Single().ToolSettings!;
                Require(saved.For(EditorTool.Text).Shadow is { Enabled: true, Color: "#CCEF3A20", OffsetX: 42, OffsetY: 48, Blur: 14, Spread: 24 } &&
                    saved.For(EditorTool.Ellipse).Shadow is { Enabled: true, Blur: 7 }, "Saved style lost a tool's shadow settings");
                var applied = new Annotation { Tool = EditorTool.Text };
                TextStyleService.Apply(dialog.SavedStyle!, applied);
                Require(applied.Shadow == saved.For(EditorTool.Text).Shadow, "Applying a style did not restore a text shadow");
            }
            finally { dialog.Close(); App.Settings = original; App.Store.SaveSettings(original); }
        });

        check("Text options expand without scrolling when there is room and fit above a low tool island", () =>
        {
            var editor = new MainWindow(true, true);
            string previousTheme = ThemeService.CurrentId;
            try
            {
                editor.PrepareRenderPreview(ImageOperations.Render(640, 480, _ => { }), EditorTool.Text);
                var surface = (DrawingSurface)editor.FindName("Surface");
                surface.Add(new Annotation { Tool = EditorTool.Text, Text = "Example", TextOutline = true,
                    Shadow = ShadowSettings.Default with { Enabled = true, OffsetX = 16, OffsetY = 24 } });
                var popup = (Popup)editor.FindName("TextOptionsPopup");
                var card = (Border)popup.Child;
                var scroll = (ScrollViewer)card.Child;
                void Layout(double above, double below)
                {
                    PopupSizing.Fit(popup, new PopupSizing.Room(above, below));
                    card.Measure(new Size(310, double.PositiveInfinity));
                    card.Arrange(new Rect(card.DesiredSize));
                    card.UpdateLayout();
                }
                foreach (var theme in ThemeService.Choices)
                {
                    ThemeService.Apply(theme.Id);
                    Layout(120, 700);
                    var screenshot = new RenderTargetBitmap((int)Math.Ceiling(card.DesiredSize.Width), (int)Math.Ceiling(card.DesiredSize.Height), 96, 96, PixelFormats.Pbgra32);
                    screenshot.Render(card);
                    Storage.SaveImage(screenshot, Path.Combine(root, "text-options-shadow-" + theme.Id + ".png"));
                    Require(card.MaxHeight > 540 && scroll.ComputedVerticalScrollBarVisibility == Visibility.Collapsed && scroll.ScrollableHeight < 1,
                        $"Text options scroll despite available space. Card {card.DesiredSize.Height}/{card.MaxHeight}, extent {scroll.ExtentHeight}, viewport {scroll.ViewportHeight}");
                }
                Layout(100, 290);
                Require(card.DesiredSize.Height <= 290 && scroll.ScrollableHeight > 0, "Text options overflow when both sides have little space");
                Layout(720, 180);
                var placement = popup.CustomPopupPlacementCallback(card.DesiredSize, new Size(44, 32), new Point()).Single();
                Require(scroll.ComputedVerticalScrollBarVisibility == Visibility.Collapsed && scroll.ScrollableHeight < 1 &&
                    placement.Point.Y == -card.DesiredSize.Height,
                    $"Text options did not use the additional space above the island. Card {card.DesiredSize.Height}, placement {placement.Point.Y}, scroll {scroll.ScrollableHeight}");
            }
            finally { ThemeService.Apply(previousTheme); editor.DisposeRenderPreview(); }
        });
    }

    private static byte[] Pixels(BitmapSource image) => PrototypeService.Pixels(image);
    private static bool HasRedShadow(BitmapSource image)
    {
        var pixels = Pixels(image);
        for (int i = 0; i < pixels.Length; i += 4)
            if (pixels[i + 3] > 64 && pixels[i + 2] > 170 && pixels[i + 2] - pixels[i + 1] > 60 && pixels[i + 2] - pixels[i] > 60) return true;
        return false;
    }

    private static Color Pixel(BitmapSource image, int x, int y)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixel = new byte[4];
        converted.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
