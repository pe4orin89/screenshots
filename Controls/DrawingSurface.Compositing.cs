using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private bool ReplacesLowerPixels(Annotation layer)
    {
        // Opaque images can cover their underlay normally, including at a fractional edge.
        if (layer.Tool == EditorTool.Image && layer.ReplacesUnderlay)
            return layer.ImagePng is not byte[] png || !GetLayerBitmap(png).IsOpaque;
        if (layer.Tool is not (EditorTool.Pixelate or EditorTool.Blur)) return false;
        var area = PrimitiveBounds(layer);
        return area.Width >= 1 && area.Height >= 1 && !GetRedactionBitmap(layer, area).IsOpaque;
    }

    private void DrawLayerStack(DrawingContext dc, IReadOnlyList<Annotation> layers, int count, bool drawBase, Rect canvas)
    {
        var masks = new bool[count];
        int lastMask = -1;
        for (int i = 0; i < count; i++)
        {
            masks[i] = ReplacesLowerPixels(layers[i]);
            if (masks[i]) lastMask = i;
        }
        if (lastMask < 0)
        {
            if (drawBase) DrawBaseImage(dc);
            for (int i = 0; i < count; i++) DrawAnnotation(dc, layers[i]);
            return;
        }

        // A replacement supplies the entire RGBA value of its area, including zero
        // alpha. Exclude that area from lower layers instead of painting over them.
        var clips = new Geometry?[lastMask + 1];
        Geometry? covered = null, visible = null;
        for (int i = lastMask; i >= 0; i--)
        {
            clips[i] = visible;
            if (!masks[i]) continue;
            var layer = layers[i];
            var region = new RectangleGeometry(new Rect(new Point(layer.X, layer.Y), new Point(layer.EndX, layer.EndY))) { Transform = new MatrixTransform(AnnotationTransforms.Full(layer)) };
            covered = covered == null ? region : new CombinedGeometry(GeometryCombineMode.Union, covered, region);
            visible = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(canvas), covered); visible.Freeze();
        }
        if (drawBase) DrawWithReplacementClip(dc, visible, false, DrawBaseImage);
        for (int i = 0; i <= lastMask; i++)
        {
            var layer = layers[i];
            DrawWithReplacementClip(dc, clips[i], masks[i], context => DrawAnnotation(context, layer));
        }
        for (int i = lastMask + 1; i < count; i++) DrawAnnotation(dc, layers[i]);
    }

    private static void DrawWithReplacementClip(DrawingContext dc, Geometry? clip, bool mask, Action<DrawingContext> draw)
    {
        if (clip == null && !mask)
        {
            draw(dc);
            return;
        }
        var drawing = new DrawingGroup();
        using (var context = drawing.Open()) draw(context);
        if (drawing.Bounds.IsEmpty) return;
        bool clipped = clip != null && !clip.FillContains(new RectangleGeometry(drawing.Bounds));
        if (mask || clipped)
        {
            // The replacement and the lower clip must make the same pixel coverage decision.
            // Smoothing the two edges separately leaves a translucent line where they meet.
            RenderOptions.SetEdgeMode(drawing, EdgeMode.Aliased);
            if (clipped) drawing.ClipGeometry = clip;
        }
        dc.DrawDrawing(drawing);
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
