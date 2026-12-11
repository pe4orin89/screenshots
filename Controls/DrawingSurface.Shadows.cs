using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private sealed record ShadowRaster((Color Color, double Spread, double Blur) Appearance, BitmapSource Image, Rect Bounds);
    private readonly ConditionalWeakTable<Annotation, ShadowRaster> _shadowRasters = new();

    internal Rect PaintBounds(Annotation annotation)
    {
        var shadow = annotation.Shadow;
        if (shadow?.Enabled != true || !ShadowSettings.Supports(annotation.Tool) || Brush(shadow.Color).Color.A == 0)
            return Bounds(annotation);

        var bounds = LocalBounds(annotation);
        if (bounds.IsEmpty) return bounds;
        if (annotation.Tool == EditorTool.Text) bounds.Inflate(4, 2);
        if (annotation.Tool is EditorTool.ProcessBlock or EditorTool.Step)
        {
            double margin = annotation.Tool == EditorTool.Step ? 1 : Math.Clamp(annotation.Thickness, 1, 80) / 2;
            bounds.Inflate(margin, margin);
        }

        shadow = shadow.Normalized();
        var cast = bounds;
        double padding = ShadowPadding(shadow);
        cast.Inflate(padding, padding);
        cast.Offset(shadow.OffsetX, shadow.OffsetY);
        bounds.Union(cast);
        return new MatrixTransform(AnnotationTransforms.Full(annotation)).TransformBounds(bounds);
    }

    private void DrawShadow(DrawingContext dc, Annotation annotation)
    {
        if (annotation.Shadow is not { Enabled: true } settings || !ShadowSettings.Supports(annotation.Tool)) return;
        var color = Brush(settings.Color).Color;
        if (color.A == 0) return;

        var shadow = settings.Normalized();
        var appearance = (color, shadow.Spread, shadow.Blur);
        if (!_shadowRasters.TryGetValue(annotation, out var raster) || raster.Appearance != appearance)
        {
            var drawing = new DrawingGroup();
            using (var context = drawing.Open()) DrawAnnotationCore(context, annotation, showEditingText: true);
            raster = RasterizeShadow(drawing, shadow, color);
            _shadowRasters.Remove(annotation);
            if (raster == null) return;
            _shadowRasters.Add(annotation, raster);
        }

        var bounds = raster.Bounds;
        bounds.Offset(shadow.OffsetX, shadow.OffsetY);
        dc.DrawImage(raster.Image, bounds);
    }

    private static double ShadowPadding(ShadowSettings shadow) => Math.Ceiling(shadow.Spread + 2 * shadow.Blur + 2);

    private static ShadowRaster? RasterizeShadow(DrawingGroup drawing, ShadowSettings shadow, Color color)
    {
        var bounds = drawing.Bounds;
        if (bounds.IsEmpty || !double.IsFinite(bounds.Width * bounds.Height)) return null;
        double padding = ShadowPadding(shadow);
        bounds.Inflate(padding, padding);
        // Keep large figures responsive and avoid allocating a bitmap the size of the document.
        double scale = Math.Min(1, Math.Min(4096 / Math.Max(bounds.Width, bounds.Height), Math.Sqrt(2_000_000 / (bounds.Width * bounds.Height))));
        double left = Math.Floor(bounds.Left * scale), top = Math.Floor(bounds.Top * scale);
        int width = Math.Max(1, (int)(Math.Ceiling(bounds.Right * scale) - left));
        int height = Math.Max(1, (int)(Math.Ceiling(bounds.Bottom * scale) - top));
        var mask = ImageOperations.Render(width, height, dc =>
        {
            dc.PushTransform(new MatrixTransform(scale, 0, 0, scale, -left, -top));
            dc.DrawDrawing(drawing);
            dc.Pop();
        });
        var pixels = new byte[width * height * 4];
        mask.CopyPixels(pixels, width * 4, 0);
        int spread = (int)Math.Round(shadow.Spread * scale, MidpointRounding.AwayFromZero);
        if (spread > 0) ExpandShadow(pixels, width, height, spread);

        for (int p = 0; p < pixels.Length; p += 4)
        {
            int alpha = (pixels[p + 3] * color.A + 127) / 255;
            pixels[p] = (byte)((color.B * alpha + 127) / 255);
            pixels[p + 1] = (byte)((color.G * alpha + 127) / 255);
            pixels[p + 2] = (byte)((color.R * alpha + 127) / 255);
            pixels[p + 3] = (byte)alpha;
        }

        var image = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, width * 4);
        image.Freeze();
        if (shadow.Blur > 0) image = ImageOperations.Obscure(image, new Int32Rect(0, 0, width, height), true, shadow.Blur * scale);
        return new((color, shadow.Spread, shadow.Blur), image, new Rect(left / scale, top / scale, width / scale, height / scale));
    }

    private static void ExpandShadow(byte[] pixels, int width, int height, int radius)
    {
        // Dilate the alpha mask in two passes with a sliding maximum for each row and column.
        var horizontal = new byte[width * height];
        var queue = new int[Math.Max(width, height)];
        for (int y = 0; y < height; y++)
            SpreadLine(pixels, y * width * 4 + 3, 4, horizontal, y * width, 1, width, radius, queue);
        for (int x = 0; x < width; x++)
            SpreadLine(horizontal, x, width, pixels, x * 4 + 3, width * 4, height, radius, queue);
    }

    private static void SpreadLine(byte[] source, int sourceStart, int sourceStep, byte[] target, int targetStart, int targetStep,
        int length, int radius, int[] queue)
    {
        int read = 0, head = 0, tail = 0;
        for (int i = 0; i < length; i++)
        {
            while (read < Math.Min(length, i + radius + 1))
            {
                byte value = source[sourceStart + read * sourceStep];
                while (head < tail && source[sourceStart + queue[tail - 1] * sourceStep] <= value) tail--;
                queue[tail++] = read++;
            }
            while (queue[head] < i - radius) head++;
            target[targetStart + i * targetStep] = source[sourceStart + queue[head] * sourceStep];
        }
    }
}
