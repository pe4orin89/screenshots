using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    public event Action<Rect>? RegionSelected;
    public PrototypeInput PrototypeInput(Rect selection)
    {
        if (Image == null) throw new InvalidOperationException(L.T("Сначала откройте снимок."));
        var area = ImageOperations.PixelRect(selection, Image); if (area.IsEmpty) throw new ArgumentException(L.T("Выделите область изображения."));
        var context = new Rect(area.X, area.Y, area.Width, area.Height); context.Inflate(24, 24); var crop = ImageOperations.PixelRect(context, Image);
        return new(RenderPrototypeCrop(crop), new Int32Rect(area.X - crop.X, area.Y - crop.Y, area.Width, area.Height), new Point(crop.X, crop.Y));
    }
    private BitmapSource RenderPrototypeCrop(Int32Rect crop) => ImageOperations.Render(crop.Width, crop.Height, dc => DrawPrototypeCrop(dc, crop));

    private void DrawPrototypeCrop(DrawingContext dc, Int32Rect crop)
    {
        dc.PushTransform(new TranslateTransform(-crop.X, -crop.Y));
        DrawDocument(dc);
        dc.Pop();
    }

    internal DrawingImage PrototypeDrawing(Int32Rect crop)
    {
        var bounds = new Rect(0, 0, crop.Width, crop.Height);
        var drawing = new DrawingGroup { ClipGeometry = new RectangleGeometry(bounds) };
        using (var dc = drawing.Open())
        {
            dc.DrawRectangle(Brushes.Transparent, null, bounds);
            DrawPrototypeCrop(dc, crop);
        }
        // Retain the same drawing commands as the canvas so the crop is composited at display scale.
        return new DrawingImage(drawing);
    }

    private static bool IsPrototypePatch(Annotation a) => a is { Tool: EditorTool.Image, ReplacesUnderlay: true, ImagePng: not null };
    internal (Annotation Patch, Annotation Text)? SelectedTextReplacement()
    {
        if (SelectionCount != 1 || Selected is not { } selected) return null;
        int index = _objects.IndexOf(selected);
        if (selected.Tool == EditorTool.Text)
        {
            if (selected.TextReplacementPatchId is Guid id)
            {
                var patch = _objects.FirstOrDefault(a => a.Id == id && IsPrototypePatch(a));
                return patch == null ? null : (patch, selected);
            }
            return index > 0 ? LegacyReplacement(_objects[index - 1], selected) : null;
        }
        if (!IsPrototypePatch(selected)) return null;
        var text = _objects.FirstOrDefault(a => a.Tool == EditorTool.Text && a.TextReplacementPatchId == selected.Id);
        if (text != null) return (selected, text);
        return index + 1 < _objects.Count ? LegacyReplacement(selected, _objects[index + 1]) : null;
    }

    private (Annotation Patch, Annotation Text)? LegacyReplacement(Annotation patch, Annotation text)
    {
        // Versions without a link created the patch immediately below the overlapping label.
        if (!IsPrototypePatch(patch) || text is not { Tool: EditorTool.Text, TextReplacementPatchId: null } ||
            _objects.Any(a => a.TextReplacementPatchId == patch.Id) || !Bounds(patch).IntersectsWith(Bounds(text))) return null;
        return (patch, text);
    }

    internal PrototypeEdit OpenTextReplacement(Annotation patch, Annotation text)
    {
        var image = Image ?? throw new InvalidOperationException(L.T("Сначала откройте снимок."));
        var area = ImageOperations.PixelRect(Bounds(patch), image);
        if (area.IsEmpty) throw new ArgumentException(L.T("Выделите область изображения."));
        var context = new Rect(area.X, area.Y, area.Width, area.Height);
        context.Union(PaintBounds(text));
        context.Inflate(24, 24);
        var crop = ImageOperations.PixelRect(context, image);

        var preview = new DrawingSurface();
        preview.SetDocument(image, _objects.Where(a => a.Id != patch.Id && a.Id != text.Id), CanvasColor);
        var original = preview.RenderPrototypeCrop(crop);
        preview.SetDocument(image, _objects, CanvasColor);
        var bitmap = GetLayerBitmap(patch.ImagePng!).Source;
        var converted = new FormatConvertedBitmap(bitmap, PixelFormats.Bgra32, null, 0);
        var pixel = new byte[4];
        converted.CopyPixels(new Int32Rect(bitmap.PixelWidth / 2, bitmap.PixelHeight / 2, 1, 1), pixel, 4, 0);
        var color = Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
        var input = new PrototypeInput(original, new Int32Rect(area.X - crop.X, area.Y - crop.Y, area.Width, area.Height),
            new Point(crop.X, crop.Y));
        return new PrototypeEdit(input, bitmap, color, text.Clone(), change =>
        {
            preview.UpdatePrototypeLayers(patch.Id, text.Id, change, remember: false);
            return preview.PrototypeDrawing(crop);
        });
    }

    internal bool UpdateTextReplacement(Guid patchId, Guid textId, PrototypeChange change)
    {
        FinishInlineText(true);
        EndPropertyEdit();
        CancelGesture();
        return UpdatePrototypeLayers(patchId, textId, change, remember: true);
    }

    private bool UpdatePrototypeLayers(Guid patchId, Guid textId, PrototypeChange change, bool remember)
    {
        var patch = _objects.FirstOrDefault(a => a.Id == patchId && IsPrototypePatch(a));
        int textIndex = _objects.FindIndex(a => a.Id == textId && a.Tool == EditorTool.Text);
        if (patch == null || textIndex < 0) return false;
        var bytes = patch.ImagePng!;
        if (!ReferenceEquals(GetLayerBitmap(bytes).Source, change.Patch))
        {
            bytes = AnnotationAssets.Encode(change.Patch);
            _imageObjects[bytes] = new LayerBitmap(change.Patch);
        }
        var updated = change.Text?.Clone() ?? _objects[textIndex].Clone();
        if (change.Text == null) updated.Text = "";
        updated.Id = textId;
        updated.TextReplacementPatchId = patchId;
        if (remember) Remember();
        if (!ReferenceEquals(bytes, patch.ImagePng)) patch.ImageAsset = null;
        patch.ImagePng = bytes;
        _objects[textIndex] = updated;
        InvalidateSelectionFrame();
        Changed(publish: remember);
        SelectionChanged?.Invoke();
        return true;
    }

    public void ApplyPrototypeChange(PrototypeChange change)
    {
        if (Image == null) return;
        FinishInlineText(true); EndPropertyEdit(); CancelGesture(); Remember();
        var patch = new Annotation { Tool = EditorTool.Image, X = change.Area.X, Y = change.Area.Y, EndX = change.Area.Right, EndY = change.Area.Bottom, ImagePng = AnnotationAssets.Encode(change.Patch), ReplacesUnderlay = true };
        _objects.Add(patch);
        if (change.Text != null)
        {
            var text = change.Text.Clone();
            text.Id = Guid.NewGuid();
            text.TextReplacementPatchId = patch.Id;
            _objects.Add(text);
            Selected = text;
        }
        else Selected = patch;
        RegionSelection = Rect.Empty; Changed(); SelectionChanged?.Invoke();
    }
}
