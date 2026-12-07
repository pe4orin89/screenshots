using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    // Opaque patches cover their underlay. Clipping underneath creates a seam at antialiased edges.
    private bool ReplacesLowerPixels(Annotation layer)
        => layer.Tool == EditorTool.Image && layer.ReplacesUnderlay &&
            (layer.ImagePng is not byte[] png || !GetLayerBitmap(png).IsOpaque)
            || (layer.Tool is EditorTool.Pixelate or EditorTool.Blur)
                && System.Math.Abs(layer.EndX - layer.X) >= 1 && System.Math.Abs(layer.EndY - layer.Y) >= 1;
    private void DrawLayerStack(DrawingContext dc, IReadOnlyList<Annotation> layers, int count, bool drawBase, Rect canvas)
    {
        bool replacements = false;
        for (int i = 0; i < count; i++) if (ReplacesLowerPixels(layers[i])) { replacements = true; break; }
        if (!replacements)
        {
            if (drawBase) DrawBaseImage(dc);
            for (int i = 0; i < count; i++) DrawAnnotation(dc, layers[i]);
            return;
        }
        // A replacement supplies the entire RGBA value of its area, including zero
        // alpha. Exclude that area from lower layers instead of painting over them.
        var clips = new Geometry?[count + 1]; Geometry? covered = null, visible = null;
        for (int i = count - 1; i >= 0; i--)
        {
            clips[i + 1] = visible; var layer = layers[i];
            if (!ReplacesLowerPixels(layer)) continue;
            var region = new RectangleGeometry(new Rect(new Point(layer.X, layer.Y), new Point(layer.EndX, layer.EndY))) { Transform = new MatrixTransform(AnnotationTransforms.Full(layer)) };
            covered = covered == null ? region : new CombinedGeometry(GeometryCombineMode.Union, covered, region);
            visible = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(canvas), covered); visible.Freeze();
        }
        clips[0] = visible;
        if (drawBase)
        {
            var baseClip = clips[0]; if (baseClip != null) dc.PushClip(baseClip);
            try { DrawBaseImage(dc); }
            finally { if (baseClip != null) dc.Pop(); }
        }
        for (int i = 0; i < count; i++)
        {
            var clip = clips[i + 1]; if (clip != null) dc.PushClip(clip);
            try { DrawAnnotation(dc, layers[i]); }
            finally { if (clip != null) dc.Pop(); }
        }
    }

    private void DrawBaseImage(DrawingContext dc)
    {
        var bounds = new Rect(0, 0, Image!.PixelWidth, Image.PixelHeight);
        if (!_exporting && _canvasBackgroundPreview != null)
        {
            dc.DrawRectangle(_canvasBackgroundPreview, null, bounds);
            if (CanvasColor != null) return;
        }
        dc.DrawImage(Image, bounds);
    }
}
