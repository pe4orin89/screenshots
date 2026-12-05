using SkiaSharp;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public static partial class RenderEngine
{
    internal readonly record struct ScreenshotContent(int PixelWidth, int PixelHeight, SKRectI Area)
    {
        internal bool HasPadding => Area != new SKRectI(0, 0, PixelWidth, PixelHeight);
    }

    internal static ScreenshotContent GetScreenshotContent(byte[] image)
    {
        using var bitmap = SKBitmap.Decode(image) ?? throw new InvalidDataException("The image cannot be decoded.");
        int width = bitmap.Width, height = bitmap.Height;
        var full = new SKRectI(0, 0, width, height);
        if (bitmap.AlphaType == SKAlphaType.Opaque || bitmap.ColorType is not (SKColorType.Bgra8888 or SKColorType.Rgba8888))
            return new(width, height, full);

        var pixels = bitmap.GetPixelSpan();
        int left = width, right = -1, top = height, bottom = -1;
        for (int y = 0; y < height; y++)
        {
            var row = pixels.Slice(y * bitmap.RowBytes, width * 4);
            int first = 0;
            while (first < width && row[4 * first + 3] == 0) first++;
            if (first == width) continue;
            int last = width - 1;
            while (last > first && row[4 * last + 3] == 0) last--;
            left = Math.Min(left, first);
            right = Math.Max(right, last);
            top = Math.Min(top, y);
            bottom = y;
        }
        return new(width, height, right < 0 ? full : new SKRectI(left, top, right + 1, bottom + 1));
    }

    private static byte[] CropScreenshot(byte[] source, SKRectI area)
    {
        using var bitmap = SKBitmap.Decode(source) ?? throw new InvalidDataException("The image cannot be decoded.");
        using var cropped = new SKBitmap();
        if (!bitmap.ExtractSubset(cropped, area)) throw new InvalidDataException("The screenshot bounds are invalid.");
        using var data = cropped.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    internal static void TransformScreenshot(Document document, Box target, ScreenshotContent content)
    {
        var image = document.Objects.FirstOrDefault(mark => mark.Tool == Tool.Image && mark.IsScreenshotLayer);
        byte[]? source = image?.ImagePng ?? document.ImagePng;
        if (source == null) return;

        int left = Math.Min(0, (int)Math.Floor(target.X)), top = Math.Min(0, (int)Math.Floor(target.Y));
        int right = Math.Max(document.Width, (int)Math.Ceiling(target.X + target.Width));
        int bottom = Math.Max(document.Height, (int)Math.Ceiling(target.Y + target.Height));
        Document.ValidateSize(right - left, bottom - top);
        if (content.HasPadding) source = CropScreenshot(source, content.Area);
        document.Remember();
        if (image == null)
        {
            image = new Mark { Tool = Tool.Image, IsScreenshotLayer = true };
            document.Objects.Insert(0, image);
            document.ImagePng = null;
        }
        if (left != 0 || top != 0)
            foreach (var mark in document.Objects)
                if (mark != image) mark.Move(-left, -top);
        image.ImagePng = source;
        image.X = target.X - left;
        image.Y = target.Y - top;
        image.EndX = image.X + target.Width;
        image.EndY = image.Y + target.Height;
        document.Width = right - left;
        document.Height = bottom - top;
        document.SelectedId = image.Id;
    }

    internal static bool ResizeCanvas(Document document, int width, int height, int offsetX, int offsetY, string? colour)
    {
        Document.ValidateSize(width, height);
        if (width == document.Width && height == document.Height && offsetX == 0 && offsetY == 0 && colour == document.CanvasColor)
            return false;

        byte[]? image = document.ImagePng;
        if (image != null && (width != document.Width || height != document.Height || offsetX != 0 || offsetY != 0))
        {
            using var bitmap = SKBitmap.Decode(image) ?? throw new InvalidDataException("The image cannot be decoded.");
            using var resized = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
            resized.Canvas.Clear(SKColors.Transparent);
            resized.Canvas.DrawBitmap(bitmap, offsetX, offsetY);
            using var snapshot = resized.Snapshot();
            using var data = snapshot.Encode(SKEncodedImageFormat.Png, 100);
            image = data.ToArray();
        }

        document.Remember();
        document.Width = width;
        document.Height = height;
        document.CanvasColor = colour;
        document.ImagePng = image;
        if (offsetX != 0 || offsetY != 0)
            foreach (var mark in document.Objects) mark.Move(offsetX, offsetY);
        return true;
    }
}
