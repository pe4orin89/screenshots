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
    private sealed record SoftTextKey(string Text, string Font, double Size, bool Bold, bool Italic, bool Outline, string OutlineColor,
        double OutlineWidth, string Color, double Radius, double MaxWidth, double MaxHeight, TextAlignment Alignment, TextTrimming Trimming);
    private sealed record SoftTextRaster(SoftTextKey Key, BitmapSource Image, Rect Bounds);
    private readonly Dictionary<Guid, SoftTextRaster> _softText = new();
    internal static double TextSoftness(Annotation a) => double.IsFinite(a.TextBlurRadius) ? Math.Clamp(a.TextBlurRadius, 0, 4) : 0;
    internal static double OutlineWidth(Annotation a) => !a.TextOutline ? 0 : double.IsFinite(a.TextOutlineWidth) && a.TextOutlineWidth > 0 ? Math.Clamp(a.TextOutlineWidth, .25, 12) : Math.Max(1.5, a.FontSize / 16);
    private static Pen OutlinePen(Annotation a) => new(Brush(a.TextOutlineColor), OutlineWidth(a)) { LineJoin = a.TextOutlineWidth > 0 && double.IsFinite(a.TextOutlineWidth) ? PenLineJoin.Round : PenLineJoin.Miter };
    private void DrawTextGlyphs(DrawingContext dc, Annotation a, FormattedText formatted, Point start, double? fittedFontSize = null)
    {
        double radius = TextSoftness(a);
        if (radius <= 0) { DrawSharpText(dc, a, formatted, start); return; }
        var key = new SoftTextKey(a.Text, a.FontFamily, fittedFontSize ?? a.FontSize, a.Bold, a.Italic, a.TextOutline, a.TextOutlineColor, OutlineWidth(a),
            a.Color, radius, formatted.MaxTextWidth, formatted.MaxTextHeight, formatted.TextAlignment, formatted.Trimming);
        if (!_softText.TryGetValue(a.Id, out var raster) || raster.Key != key)
        {
            var bounds = formatted.BuildGeometry(new Point()).Bounds; if (bounds.IsEmpty) return;
            double padding = Math.Ceiling(radius * 2 + OutlineWidth(a) + 2);
            bounds.Inflate(padding, padding);
            bounds = new Rect(Math.Floor(bounds.X), Math.Floor(bounds.Y), Math.Ceiling(bounds.Right) - Math.Floor(bounds.X), Math.Ceiling(bounds.Bottom) - Math.Floor(bounds.Y));
            ImageOperations.ValidateSize((int)bounds.Width, (int)bounds.Height);
            var visual = new DrawingVisual { Effect = new BlurEffect { Radius = radius, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality } };
            using (var context = visual.RenderOpen()) DrawSharpText(context, a, formatted, new Point(-bounds.X, -bounds.Y));
            var image = new RenderTargetBitmap((int)bounds.Width, (int)bounds.Height, 96, 96, PixelFormats.Pbgra32); image.Render(visual); image.Freeze();
            raster = new(key, image, bounds); _softText[a.Id] = raster;
        }
        var target = raster.Bounds; target.Offset(start.X, start.Y); dc.DrawImage(raster.Image, target);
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
