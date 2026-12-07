using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace Screenshots.Services;

public static class ImageOperations
{
    public static void ValidateSize(int width, int height)
    {
        if (width < 1 || height < 1 || width > 24000 || height > 24000 || (long)width * height > 90_000_000)
            throw new InvalidOperationException(L.T("Допустимый размер: от 1 до 24 000 пикселей по стороне, не более 90 млн пикселей всего."));
    }
    public static BitmapSource Render(int width, int height, Action<DrawingContext> draw)
    {
        ValidateSize(width, height);
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) draw(dc);
        var result = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        result.Render(visual);
        result.Freeze();
        return result;
    }
    public static BitmapSource Resize(BitmapSource image, int width, int height) => Render(width, height, dc => dc.DrawImage(image, new Rect(0, 0, width, height)));
    public static BitmapSource RotateClockwise(BitmapSource image) => Render(image.PixelHeight, image.PixelWidth, dc =>
    {
        dc.PushTransform(new TranslateTransform(image.PixelHeight, 0));
        dc.PushTransform(new RotateTransform(90));
        dc.DrawImage(image, new Rect(0, 0, image.PixelWidth, image.PixelHeight));
        dc.Pop(); dc.Pop();
    });
    internal static Int32Rect VisiblePixelBounds(BitmapSource image)
    {
        int width = image.PixelWidth, height = image.PixelHeight;
        if (IsOpaqueFormat(image.Format))
            return new Int32Rect(0, 0, width, height);

        var pixels = WithAlphaBytes(image);
        int stride = width * 4;
        var row = new byte[stride];
        int left = width, top = -1, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        {
            pixels.CopyPixels(new Int32Rect(0, y, width, 1), row, stride, 0);
            int first = 0;
            while (first < width && row[first * 4 + 3] == 0) first++;
            if (first == width) continue;
            int last = width - 1;
            while (last > first && row[last * 4 + 3] == 0) last--;
            left = Math.Min(left, first);
            right = Math.Max(right, last);
            if (top < 0) top = y;
            bottom = y;
        }
        return top < 0 ? Int32Rect.Empty : new Int32Rect(left, top, right - left + 1, bottom - top + 1);
    }
    internal static bool IsFullyOpaque(BitmapSource image)
    {
        if (IsOpaqueFormat(image.Format)) return true;

        var pixels = WithAlphaBytes(image);
        int stride = image.PixelWidth * 4;
        var row = new byte[stride];
        for (int y = 0; y < image.PixelHeight; y++)
        {
            pixels.CopyPixels(new Int32Rect(0, y, image.PixelWidth, 1), row, stride, 0);
            for (int index = 3; index < stride; index += 4)
                if (row[index] != 255) return false;
        }
        return true;
    }
    private static bool IsOpaqueFormat(PixelFormat format)
        => format == PixelFormats.Bgr24 || format == PixelFormats.Bgr32 || format == PixelFormats.Rgb24;
    private static BitmapSource WithAlphaBytes(BitmapSource image)
        => image.Format == PixelFormats.Bgra32 || image.Format == PixelFormats.Pbgra32
            ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
    public static Int32Rect PixelRect(Rect rectangle, BitmapSource image)
    {
        rectangle.Intersect(new Rect(0, 0, image.PixelWidth, image.PixelHeight));
        if (rectangle.IsEmpty || rectangle.Width < 1 || rectangle.Height < 1) return Int32Rect.Empty;
        int x = Math.Max(0, (int)Math.Floor(rectangle.X)), y = Math.Max(0, (int)Math.Floor(rectangle.Y));
        return new Int32Rect(x, y, Math.Min(image.PixelWidth - x, Math.Max(1, (int)Math.Ceiling(rectangle.Width))), Math.Min(image.PixelHeight - y, Math.Max(1, (int)Math.Ceiling(rectangle.Height))));
    }
    public static BitmapSource Obscure(BitmapSource image, Int32Rect rectangle, bool blur, double strength = double.NaN)
    {
        var crop = new CroppedBitmap(image, rectangle);
        if (!blur)
        {
            int block = (int)Math.Round(double.IsFinite(strength) ? Math.Clamp(strength, 2, 200) : 14);
            int w = Math.Max(1, rectangle.Width / block), h = Math.Max(1, rectangle.Height / block);
            var small = Resize(crop, w, h);
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            using (var dc = visual.RenderOpen()) dc.DrawImage(small, new Rect(0, 0, rectangle.Width, rectangle.Height));
            var result = new RenderTargetBitmap(rectangle.Width, rectangle.Height, 96, 96, PixelFormats.Pbgra32);
            result.Render(visual); result.Freeze(); return result;
        }
        double radius = double.IsFinite(strength) ? Math.Clamp(strength, 1, 100) : 16;
        var blurredVisual = new DrawingVisual { Effect = new BlurEffect { Radius = radius, RenderingBias = RenderingBias.Quality, KernelType = KernelType.Gaussian } };
        var brush = new ImageBrush(crop) { TileMode = TileMode.FlipXY, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, rectangle.Width, rectangle.Height), ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, rectangle.Width, rectangle.Height), Stretch = Stretch.Fill };
        double padding = Math.Ceiling(radius * 2 + 2);
        using (var dc = blurredVisual.RenderOpen()) dc.DrawRectangle(brush, null, new Rect(-padding, -padding, rectangle.Width + padding * 2, rectangle.Height + padding * 2));
        var output = new RenderTargetBitmap(rectangle.Width, rectangle.Height, 96, 96, PixelFormats.Pbgra32);
        output.Render(blurredVisual); output.Freeze(); return output;
    }
    public static BitmapSource Combine(IReadOnlyList<BitmapSource> images, IReadOnlyList<string>? captions, bool horizontal, int gap)
    {
        if (images.Count == 0) throw new InvalidOperationException(L.T("Добавьте изображения для склейки."));
        gap = Math.Clamp(gap, 0, 100);
        bool labels = captions != null && captions.Any(t => !string.IsNullOrWhiteSpace(t));
        int labelHeight = labels ? 34 : 0;
        int width = horizontal ? images.Sum(i => i.PixelWidth) + gap * (images.Count - 1) : images.Max(i => i.PixelWidth);
        int height = horizontal ? images.Max(i => i.PixelHeight) + labelHeight : images.Sum(i => i.PixelHeight + labelHeight) + gap * (images.Count - 1);
        return Render(width, height, dc =>
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, width, height));
            double offset = 0;
            for (int index = 0; index < images.Count; index++)
            {
                var image = images[index];
                double x = horizontal ? offset : (width - image.PixelWidth) / 2.0;
                double y = horizontal ? 0 : offset;
                dc.DrawImage(image, new Rect(x, y, image.PixelWidth, image.PixelHeight));
                if (labels && !string.IsNullOrWhiteSpace(captions![index]))
                {
                    var text = new FormattedText(captions[index], CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 15, Brushes.Black, 1) { MaxTextWidth = Math.Max(1, image.PixelWidth - 16), MaxTextHeight = 30, Trimming = TextTrimming.CharacterEllipsis };
                    dc.DrawText(text, new Point(x + 8, y + image.PixelHeight + 7));
                }
                offset += (horizontal ? image.PixelWidth : image.PixelHeight + labelHeight) + gap;
            }
        });
    }
    public static BitmapSource RemoveStrip(BitmapSource image, Rect region)
    {
        var strip = PixelRect(region, image);
        if (strip.IsEmpty) return image;
        bool horizontal = strip.Width >= strip.Height;
        int width = image.PixelWidth - (horizontal ? 0 : strip.Width), height = image.PixelHeight - (horizontal ? strip.Height : 0);
        return Render(width, height, dc =>
        {
            if (horizontal)
            {
                if (strip.Y > 0) dc.DrawImage(new CroppedBitmap(image, new Int32Rect(0, 0, width, strip.Y)), new Rect(0, 0, width, strip.Y));
                int remaining = image.PixelHeight - strip.Y - strip.Height;
                if (remaining > 0) dc.DrawImage(new CroppedBitmap(image, new Int32Rect(0, strip.Y + strip.Height, width, remaining)), new Rect(0, strip.Y, width, remaining));
            }
            else
            {
                if (strip.X > 0) dc.DrawImage(new CroppedBitmap(image, new Int32Rect(0, 0, strip.X, height)), new Rect(0, 0, strip.X, height));
                int remaining = image.PixelWidth - strip.X - strip.Width;
                if (remaining > 0) dc.DrawImage(new CroppedBitmap(image, new Int32Rect(strip.X + strip.Width, 0, remaining, height)), new Rect(strip.X, 0, remaining, height));
            }
        });
    }
}
