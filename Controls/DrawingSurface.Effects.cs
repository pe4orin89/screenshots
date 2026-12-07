using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private readonly Dictionary<string, BitmapSource> _effectUnderlays = new();
    private bool _effectExportMode;
    internal int EffectRasterizations { get; private set; }
    private void ResetEffectPass() { _effectUnderlays.Clear(); _obscured.Clear(); }
    private void EnsureEffectPass()
    {
        if (_effectExportMode == _exporting) return;
        ResetEffectPass(); _effectExportMode = _exporting;
    }
    private BitmapSource ContentBelow(Annotation effect, Rect localArea)
    {
        string key = effect.Id + ":" + localArea;
        if (_effectUnderlays.TryGetValue(key, out var cached)) return cached;
        int count = _objects.FindIndex(a => a.Id == effect.Id); if (count < 0) count = 0;
        int width = Math.Max(1, (int)Math.Ceiling(localArea.Width)), height = Math.Max(1, (int)Math.Ceiling(localArea.Height));
        var inverse = AnnotationTransforms.Outer(effect); if (inverse.HasInverse) inverse.Invert(); else inverse = Matrix.Identity;
        EffectRasterizations++;
        var image = ImageOperations.Render(width, height, dc =>
        {
            dc.PushTransform(new TranslateTransform(-localArea.X, -localArea.Y));
            dc.PushTransform(new MatrixTransform(inverse));
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, Image!.PixelWidth, Image.PixelHeight)));
            DrawLayerStack(dc, _objects, count, true, new Rect(0, 0, Image.PixelWidth, Image.PixelHeight));
            dc.Pop(); dc.Pop(); dc.Pop();
        });
        _effectUnderlays[key] = image; return image;
    }
    private void DrawRedaction(DrawingContext dc, Annotation annotation, Rect area)
    {
        if (Image == null || area.Width < 1 || area.Height < 1) return;
        dc.DrawImage(GetRedactionBitmap(annotation, area).Source, area);
    }
    private LayerBitmap GetRedactionBitmap(Annotation annotation, Rect area)
    {
        double strength = annotation.Tool == EditorTool.Blur ? (double.IsFinite(annotation.BlurRadius) ? Math.Clamp(annotation.BlurRadius, 1, 100) : 16) : (double.IsFinite(annotation.PixelSize) ? Math.Clamp(annotation.PixelSize, 2, 200) : 14);
        string key = annotation.Id + ":" + annotation.Tool + ":" + area + ":" + strength;
        if (!_obscured.TryGetValue(key, out var obscured))
        {
            var source = ContentBelow(annotation, area);
            obscured = new LayerBitmap(ImageOperations.Obscure(source, new Int32Rect(0, 0, source.PixelWidth, source.PixelHeight), annotation.Tool == EditorTool.Blur, strength));
            _obscured[key] = obscured;
        }
        return obscured;
    }
    private void DrawMagnification(DrawingContext dc, Annotation annotation, Rect area, Pen pen)
    {
        if (Image == null || area.Width < 2 || area.Height < 2) return;
        double factor = Math.Clamp(annotation.Magnification, 1, 8);
        var sourceArea = new Rect(area.X + area.Width * (1 - 1 / factor) / 2, area.Y + area.Height * (1 - 1 / factor) / 2, area.Width / factor, area.Height / factor);
        dc.DrawImage(ContentBelow(annotation, sourceArea), area); dc.DrawRectangle(null, pen, area);
    }
}
