using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private sealed record SoftTextKey(string Text, string Font, double Size, int Weight, bool Italic, bool Outline, string OutlineColor,
        double OutlineWidth, string Color, double Radius, double MaxWidth, double MaxHeight, TextAlignment Alignment, TextTrimming Trimming,
        Point Phase);
    private sealed record SoftTextRaster(SoftTextKey Key, BitmapSource Image, Rect Bounds);
    private readonly Dictionary<Guid, SoftTextRaster> _softText = new();
    internal static double TextSoftness(Annotation a) => double.IsFinite(a.TextBlurRadius) ? Math.Clamp(a.TextBlurRadius, 0, 4) : 0;
    internal static double OutlineWidth(Annotation a) => !a.TextOutline ? 0 : double.IsFinite(a.TextOutlineWidth) && a.TextOutlineWidth > 0 ? Math.Clamp(a.TextOutlineWidth, .25, 12) : Math.Max(1.5, a.FontSize / 16);
    private static Pen OutlinePen(Annotation a) => new(Brush(a.TextOutlineColor), OutlineWidth(a)) { LineJoin = a.TextOutlineWidth > 0 && double.IsFinite(a.TextOutlineWidth) ? PenLineJoin.Round : PenLineJoin.Miter };
    private void DrawTextGlyphs(DrawingContext dc, Annotation a, FormattedText formatted, Point start, double? fittedFontSize = null)
    {
        double radius = TextSoftness(a);
        if (radius <= 0) { DrawSharpText(dc, a, formatted, start); return; }
        var phase = new Point(start.X - Math.Floor(start.X), start.Y - Math.Floor(start.Y));
        var key = new SoftTextKey(a.Text, a.FontFamily, fittedFontSize ?? a.FontSize, a.TextWeight, a.Italic, a.TextOutline, a.TextOutlineColor, OutlineWidth(a),
            a.Color, radius, formatted.MaxTextWidth, formatted.MaxTextHeight, formatted.TextAlignment, formatted.Trimming, phase);
        if (!_softText.TryGetValue(a.Id, out var raster) || raster.Key != key)
        {
            var bounds = formatted.BuildGeometry(new Point()).Bounds; if (bounds.IsEmpty) return;
            double padding = Math.Ceiling(radius * 2 + OutlineWidth(a) + 2);
            bounds.Offset(phase.X, phase.Y);
            bounds.Inflate(padding, padding);
            bounds = new Rect(Math.Floor(bounds.X), Math.Floor(bounds.Y), Math.Ceiling(bounds.Right) - Math.Floor(bounds.X), Math.Ceiling(bounds.Bottom) - Math.Floor(bounds.Y));
            int width = (int)bounds.Width, height = (int)bounds.Height;
            ImageOperations.ValidateSize(width, height);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen()) DrawSharpText(context, a, formatted, new Point(phase.X - bounds.X, phase.Y - bounds.Y));
            var image = RenderSoftText(visual, width, height, radius);
            bounds.Offset(-phase.X, -phase.Y);
            raster = new(key, image, bounds); _softText[a.Id] = raster;
        }
        var target = raster.Bounds; target.Offset(start.X, start.Y); dc.DrawImage(raster.Image, target);
    }

    private static BitmapSource RenderSoftText(DrawingVisual visual, int width, int height, double radius)
    {
        // WPF quantizes blur radii. Interpolate premultiplied pixels to keep colour and transparency intact.
        RenderTargetBitmap Render(double blurRadius)
        {
            visual.Effect = blurRadius == 0 ? null : new BlurEffect
            {
                Radius = blurRadius, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality
            };
            var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            bitmap.Freeze();
            return bitmap;
        }

        double lowerRadius = Math.Floor(radius), fraction = radius - lowerRadius;
        var lower = Render(lowerRadius);
        if (fraction == 0) return lower;
        var upper = Render(lowerRadius + 1);

        int stride = width * 4;
        var pixels = new byte[stride * height];
        var row = new byte[stride];
        lower.CopyPixels(pixels, stride, 0);
        for (int y = 0; y < height; y++)
        {
            upper.CopyPixels(new Int32Rect(0, y, width, 1), row, stride, 0);
            int start = y * stride;
            for (int x = 0; x < stride; x++)
                pixels[start + x] = (byte)Math.Round(pixels[start + x] * (1 - fraction) + row[x] * fraction);
        }
        var blended = BitmapSource.Create(width, height, 96, 96, PixelFormats.Pbgra32, null, pixels, stride);
        blended.Freeze();
        return blended;
    }
    private static void DrawSharpText(DrawingContext dc, Annotation a, FormattedText formatted, Point start)
    {
        if (!a.TextOutline) { dc.DrawText(formatted, start); return; }
        var geometry = formatted.BuildGeometry(start);
        if (a.TextOutlineWidth > 0 && double.IsFinite(a.TextOutlineWidth))
        {
            // Keep the letter interiors readable even with a thick custom outline.
            dc.DrawGeometry(null, OutlinePen(a), geometry); dc.DrawGeometry(Brush(a.Color), null, geometry);
        }
        else dc.DrawGeometry(Brush(a.Color), OutlinePen(a), geometry);
    }
}
