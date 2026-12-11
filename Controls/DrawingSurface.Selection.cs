using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private sealed class LayerBitmap(BitmapSource source)
    {
        private bool? _opaque;
        private Int32Rect? _visiblePixels;
        public BitmapSource Source { get; } = source;
        public Int32Rect VisiblePixels => _visiblePixels ??= ImageOperations.VisiblePixelBounds(Source);
        public bool IsOpaque => _opaque ??= ImageOperations.IsFullyOpaque(Source);
    }

    private readonly Dictionary<byte[], LayerBitmap> _imageObjects = new();
    private LayerBitmap GetLayerBitmap(byte[] bytes)
    {
        if (!_imageObjects.TryGetValue(bytes, out var layer))
        {
            layer = new LayerBitmap(AnnotationAssets.Decode(bytes));
            _imageObjects.Add(bytes, layer);
        }
        return layer;
    }
    public Rect RegionSelection { get; private set; } = Rect.Empty;
    internal Annotation NewObject(EditorTool tool, Point point)
    {
        var annotation = AppearanceFor(tool); annotation.Id = Guid.NewGuid(); annotation.Tool = tool;
        annotation.Thickness = ThicknessFor(tool);
        annotation.X = annotation.EndX = point.X; annotation.Y = annotation.EndY = point.Y; annotation.Angle = 0;
        annotation.Transform = null;
        annotation.ReplacesUnderlay = false;
        annotation.TextReplacementPatchId = null;
        annotation.SourceBlockId = annotation.TargetBlockId = null;
        annotation.ArrowControl1 = annotation.ArrowControl2 = null;
        if (tool == EditorTool.Arrow) { annotation.ArrowCurve = 0; }
        if (tool == EditorTool.ProcessBlock) { annotation.Text = L.T("Шаг процесса"); }
        if (tool == EditorTool.Pen) annotation.Points = new() { point };
        if (tool == EditorTool.Step) annotation.Number = _objects.Where(a => a.Tool == EditorTool.Step).Select(a => a.Number).DefaultIfEmpty(0).Max() + 1;
        return annotation;
    }
    public void ClearRegionSelection() { RegionSelection = Rect.Empty; InvalidateVisual(); }
    public void SetRegionSelection(Rect selection)
    {
        if (Image == null) return;
        var pixels = ImageOperations.PixelRect(selection, Image);
        RegionSelection = pixels.IsEmpty || pixels.Width < 2 || pixels.Height < 2 ? Rect.Empty : new Rect(pixels.X, pixels.Y, pixels.Width, pixels.Height);
        Selected = null; InvalidateVisual(); SelectionChanged?.Invoke();
        if (!RegionSelection.IsEmpty) RegionSelected?.Invoke(RegionSelection);
    }
    public EditorClipboardSelection CopySelection()
    {
        if (Image == null) throw new InvalidOperationException(L.T("Сначала откройте снимок."));
        ResetEffectPass();
        if (SelectionCount > 0)
        {
            var annotations = CopyObjectsWithConnections().Select(a => a.Clone()).ToList(); Rect bounds = Rect.Empty;
            foreach (var annotation in annotations) bounds.Union(PaintBounds(annotation));
            double padding = annotations.Max(a => a.Thickness * AnnotationTransforms.Scale(a)) + 2;
            bounds.Inflate(Math.Max(3, padding), Math.Max(3, padding));
            int width = Math.Max(1, (int)Math.Ceiling(bounds.Width)), height = Math.Max(1, (int)Math.Ceiling(bounds.Height));
            var preview = ImageOperations.Render(width, height, dc => { dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y)); DrawLayerStack(dc, annotations, annotations.Count, false, bounds); dc.Pop(); });
            return new EditorClipboardSelection { Object = annotations.Count == 1 ? annotations[0] : null, Objects = annotations, Frame = annotations.Count == SelectionCount ? CaptureSelectionFrame() : null, Image = preview };
        }
        var document = RenderBitmap();
        if (!RegionSelection.IsEmpty)
        {
            var pixels = ImageOperations.PixelRect(RegionSelection, document);
            var region = new CroppedBitmap(document, pixels); region.Freeze();
            return new EditorClipboardSelection { Image = region, Object = new Annotation { Tool = EditorTool.Image, X = pixels.X, Y = pixels.Y, EndX = pixels.X + pixels.Width, EndY = pixels.Y + pixels.Height, ImagePng = AnnotationAssets.Encode(region) } };
        }
        return new EditorClipboardSelection { Image = document };
    }
    public Annotation PasteObject(Annotation source)
        => PasteObjects(new[] { source }).Single();
    public IReadOnlyList<Annotation> PasteObjects(IEnumerable<Annotation> sources, SelectionFrameState? frame = null)
    {
        if (Image == null) throw new InvalidOperationException(L.T("Сначала откройте снимок."));
        var copies = sources.Select(a => a.Clone()).ToList(); if (copies.Count == 0) return copies;
        var nodeIds = copies.Where(a => a.Tool == EditorTool.ProcessBlock).Select(a => a.Id).ToHashSet();
        copies.RemoveAll(a => a.Tool == EditorTool.ProcessConnector && (!a.SourceBlockId.HasValue || !a.TargetBlockId.HasValue || !nodeIds.Contains(a.SourceBlockId.Value) || !nodeIds.Contains(a.TargetBlockId.Value)));
        if (copies.Count == 0) return copies;
        var newIds = copies.ToDictionary(a => a.Id, _ => Guid.NewGuid());
        Rect bounds = Rect.Empty;
        foreach (var copy in copies)
        {
            copy.ImageAsset = null;
            copy.IsScreenshotLayer = false;
            if (copy.TextReplacementPatchId is Guid patchId)
                copy.TextReplacementPatchId = newIds.TryGetValue(patchId, out var newPatchId) ? newPatchId : null;
            if (copy.Transform != null && !copy.Transform.IsValid) throw new InvalidOperationException(L.T("Некорректное преобразование объекта."));
            if (copy.Tool == EditorTool.Image) { if (copy.ImagePng == null) throw new InvalidOperationException(L.T("Нет изображения в буфере.")); AnnotationAssets.Decode(copy.ImagePng); }
            if (copy.Tool == EditorTool.ProcessConnector) continue;
            var itemBounds = Bounds(copy);
            if (itemBounds.IsEmpty || !double.IsFinite(itemBounds.X + itemBounds.Y + itemBounds.Width + itemBounds.Height)) throw new InvalidOperationException(L.T("Некорректный объект в буфере."));
            bounds.Union(itemBounds);
        }
        foreach (var copy in copies)
        {
            copy.Id = newIds[copy.Id];
            if (copy.Tool == EditorTool.ProcessConnector) { copy.SourceBlockId = newIds[copy.SourceBlockId!.Value]; copy.TargetBlockId = newIds[copy.TargetBlockId!.Value]; }
        }
        double dx = bounds.Right + 18 <= Image.PixelWidth ? 18 : -18, dy = bounds.Bottom + 18 <= Image.PixelHeight ? 18 : -18;
        if (bounds.X + dx < 0) dx = -bounds.X; if (bounds.Y + dy < 0) dy = -bounds.Y;
        Remember(); foreach (var copy in copies) copy.Move(dx, dy); RegionSelection = Rect.Empty;
        _objects.AddRange(copies); SetSelectionCore(copies.Select(a => a.Id), copies[^1].Id); Tool = EditorTool.Select;
        if (frame?.IsValid == true) { var translated = frame.Clone(); var matrix = translated.Transform.ToMatrix(); matrix.Translate(dx, dy); translated.Transform = AffineTransform.From(matrix); RestoreSelectionFrame(translated); }
        Changed(); SelectionChanged?.Invoke(); return copies;
    }
    public Annotation PasteImage(BitmapSource image)
    {
        if (Image == null) throw new InvalidOperationException(L.T("Сначала откройте снимок."));
        ImageOperations.ValidateSize(image.PixelWidth, image.PixelHeight);
        double scale = Math.Min(1, Math.Min(Math.Max(1, Image.PixelWidth - 24) / (double)image.PixelWidth, Math.Max(1, Image.PixelHeight - 24) / (double)image.PixelHeight));
        double width = image.PixelWidth * scale, height = image.PixelHeight * scale;
        return PasteObject(new Annotation { Tool = EditorTool.Image, ImagePng = AnnotationAssets.Encode(image), X = (Image.PixelWidth - width) / 2 - 18, Y = (Image.PixelHeight - height) / 2 - 18, EndX = (Image.PixelWidth + width) / 2 - 18, EndY = (Image.PixelHeight + height) / 2 - 18 });
    }
    public void ResizeSelected(double width, double height)
    {
        TransformSelection(width, height, SelectionAngle);
    }
    public void RotateSelected()
    {
        var size = SelectionSize; TransformSelection(size.Width, size.Height, SelectionAngle + 90);
    }
}
