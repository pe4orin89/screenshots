using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class ClipboardContextChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static T Data<T>(DataObject data, string format) where T : class => data.GetData(format) as T ?? throw new InvalidOperationException("Missing clipboard format: " + format);
    private static void Equal(BitmapSource actual, BitmapSource expected)
    {
        Require(actual.PixelWidth == expected.PixelWidth && actual.PixelHeight == expected.PixelHeight, "Public clipboard dimensions differ from the full document");
        Require(PrototypeService.Pixels(actual).Zip(PrototypeService.Pixels(expected), (a, b) => Math.Abs(a - b)).Max() <= 1, "Public clipboard pixels differ from the full document");
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Clipboard exposes the full composite as standard bitmap and PNG while retaining only selected editable objects privately", () =>
        {
            var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(640, 400)); surface.Add(new Annotation { Tool = EditorTool.Text, X = 30, Y = 40, Text = "Selected", FontSize = 28, TextOutline = true, TextOutlineWidth = 1 }); surface.Add(new Annotation { Tool = EditorTool.Arrow, X = 110, Y = 140, EndX = 290, EndY = 180, Thickness = 6 }); var selected = surface.Selected!; var selection = surface.CopySelection(); var whole = surface.RenderBitmap();
            using var package = EditorClipboard.Package(selection, whole); Equal(Data<BitmapSource>(package.Data, DataFormats.Bitmap), whole); var png = Data<MemoryStream>(package.Data, "PNG"); Equal(AnnotationAssets.Decode(png.ToArray()), whole);
            var editor = EditorClipboard.ReadObjects(Data<object>(package.Data, EditorClipboard.Format)); Require(editor.Objects.Count == 1 && editor.Objects[0].Id == selected.Id && editor.Objects[0].Tool == EditorTool.Arrow && editor.Objects[0].Thickness == 6 && editor.PreviewPng != null, "Private clipboard includes unselected objects or lost editable properties");
            var preview = AnnotationAssets.Decode(editor.PreviewPng!); Equal(preview, selection.Image); Require(preview.PixelWidth < whole.PixelWidth && preview.PixelHeight < whole.PixelHeight, "Selection preview was replaced by the full document");
            var target = new DrawingSurface(); target.SetDocument(SelfTest.MakeSample(640, 400)); var pasted = target.PasteObjects(editor.Objects, editor.Frame).Single(); Require(pasted.Id != selected.Id && pasted.Tool == EditorTool.Arrow && target.Objects.Count == 1, "Internal paste flattened or duplicated the whole document");
            Storage.SaveImage(whole, Path.Combine(root, "clipboard-external.png")); Storage.SaveImage(preview, Path.Combine(root, "clipboard-internal.png"));
        });
        check("Copied regions stay regions inside the editor while unselected copies and external formats contain the whole image", () =>
        {
            var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(300, 200)); surface.SetRegionSelection(new Rect(20, 30, 80, 60)); var selection = surface.CopySelection();
            using (var package = EditorClipboard.Package(selection, surface.RenderBitmap()))
            {
                Equal(Data<BitmapSource>(package.Data, DataFormats.Bitmap), surface.RenderBitmap()); var editor = EditorClipboard.ReadObjects(Data<object>(package.Data, EditorClipboard.Format)); Require(editor.Objects.Single().Tool == EditorTool.Image && AnnotationAssets.Decode(editor.Objects[0].ImagePng!).PixelWidth == 80 && AnnotationAssets.Decode(editor.PreviewPng!).PixelHeight == 60, "Region paste expanded to a full screenshot");
            }
            surface.ClearRegionSelection(); using var whole = EditorClipboard.Package(surface.CopySelection(), surface.RenderBitmap()); Require(!whole.Data.GetDataPresent(EditorClipboard.Format), "Copy without selection contains stale editable data"); Equal(Data<BitmapSource>(whole.Data, DataFormats.Bitmap), surface.RenderBitmap());
        });
        check("Pasting into an editor retains object editability and pasting into a new tab uses the selected preview instead of the external full image", () =>
        {
            var source = new DrawingSurface(); source.SetDocument(SelfTest.MakeSample(600, 350)); source.Add(new Annotation { Tool = EditorTool.Text, X = 30, Y = 35, Text = "Object copy", FontSize = 26 }); var selection = source.CopySelection(); using var package = EditorClipboard.Package(selection, source.RenderBitmap()); var copied = Data<object>(package.Data, EditorClipboard.Format); var window = new MainWindow(true, true);
            try
            {
                window.PrepareRenderPreview(SelfTest.MakeSample(600, 350), EditorTool.Select); var target = (DrawingSurface)window.FindName("Surface"); int tabs = window.HostedTabs.Count; Require(window.TryPasteEditableData(copied, false) && target.Objects.Single().Text == "Object copy" && target.Objects.Single().Tool == EditorTool.Text && window.HostedTabs.Count == tabs, "Regular editor paste did not preserve editable text");
                Require(window.TryPasteEditableData(copied, true) && window.HostedTabs.Count == tabs + 1 && target.Image!.PixelWidth == selection.Image.PixelWidth && target.Image.PixelHeight == selection.Image.PixelHeight && target.Objects.Count == 0, "New-tab paste picked the external full-image representation"); Equal(target.Image!, selection.Image);
            }
            finally { window.DisposeRenderPreview(); }
        });
    }
}
