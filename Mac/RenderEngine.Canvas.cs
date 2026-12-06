using SkiaSharp;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public static partial class RenderEngine
{
    internal readonly record struct ScreenshotContent(int PixelWidth, int PixelHeight, SKRectI Area, bool IsTransparent = false)
    {
        internal bool HasPadding => Area != new SKRectI(0, 0, PixelWidth, PixelHeight);

        internal Box VisibleBounds(Box imageBounds)
        {
            double sx = imageBounds.Width / PixelWidth, sy = imageBounds.Height / PixelHeight;
            return new Box(imageBounds.X + Area.Left * sx, imageBounds.Y + Area.Top * sy, Area.Width * sx, Area.Height * sy);
        }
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
        return new(width, height, right < 0 ? full : new SKRectI(left, top, right + 1, bottom + 1), right < 0);
    }

    private static byte[] CropScreenshot(byte[] source, SKRectI area)
    {
        using var bitmap = SKBitmap.Decode(source) ?? throw new InvalidDataException("The image cannot be decoded.");
        using var cropped = new SKBitmap();
        if (!bitmap.ExtractSubset(cropped, area)) throw new InvalidDataException("The screenshot bounds are invalid.");
        using var data = cropped.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    internal static byte[] SelectionPreview(Document document, Mark[] selected)
    {
        var preview = new Document
        {
            Width = document.Width, Height = document.Height, CanvasColor = null,
            Objects = selected.ToList()
        };
        byte[] png = Png(preview);
        var content = GetScreenshotContent(png);
        return content.HasPadding ? CropScreenshot(png, content.Area) : png;
    }

    internal static Mark CreateScreenshotLayer(byte[] image, ScreenshotContent content)
    {
        var area = content.Area;
        return new Mark
        {
            Tool = Tool.Image, IsScreenshotLayer = true,
            X = area.Left, Y = area.Top, EndX = area.Right, EndY = area.Bottom,
            ImagePng = content.HasPadding ? CropScreenshot(image, area) : image
        };
    }

    internal static Document LoadProject(string path)
    {
        var document = ShotFile.Load(path, ImageSize);
        if (document.ScreenshotLayer is { ImagePng: byte[] raster } screenshot)
        {
            var info = GetScreenshotContent(raster);
            if (info.HasPadding)
            {
                var visible = info.VisibleBounds(screenshot.Bounds());
                if (screenshot.Angle != 0)
                {
                    screenshot.Transform = screenshot.FullTransform();
                    screenshot.Angle = 0;
                }
                screenshot.SetImageBounds(visible);
                screenshot.ImagePng = CropScreenshot(raster, info.Area);
            }
        }
        if (document.ImagePng is not byte[] image) return document;

        // Older projects stored the screenshot in image.png, or used a transparent image for the canvas dimensions.
        var content = GetScreenshotContent(image);
        if (!content.IsTransparent)
        {
            var layer = CreateScreenshotLayer(image, content);
            layer.IsScreenshotLayer = document.ScreenshotLayer == null;
            document.Objects.Insert(0, layer);
        }
        document.ImagePng = null;
        return document;
    }

    internal static Mark CreateScreenshotLayer(Document document, ScreenshotContent content)
    {
        var existing = document.ScreenshotLayer;
        byte[] source = existing?.ImagePng ?? document.ImagePng ?? throw new InvalidDataException("The screenshot is missing.");
        var layer = existing?.Clone() ?? new Mark { Tool = Tool.Image, IsScreenshotLayer = true };
        if (content.HasPadding) layer.ImagePng = CropScreenshot(source, content.Area);
        else layer.ImagePng = source;
        layer.Angle = 0;
        return layer;
    }

    internal static void TransformScreenshot(Document document, Mark layer)
    {
        var bounds = layer.CanvasBounds();
        double left = Math.Min(0, Math.Floor(bounds.X + .000001));
        double top = Math.Min(0, Math.Floor(bounds.Y + .000001));
        double right = Math.Max(document.Width, Math.Ceiling(bounds.X + bounds.Width - .000001));
        double bottom = Math.Max(document.Height, Math.Ceiling(bounds.Y + bounds.Height - .000001));
        if (!double.IsFinite(right + left + bottom + top) || right - left > 16000 || bottom - top > 16000)
            throw new InvalidDataException("Canvas size is outside supported limits.");
        Document.ValidateSize((int)(right - left), (int)(bottom - top));
        document.Remember();

        int index = document.Objects.FindIndex(mark => mark.Id == layer.Id);
        if (index < 0)
        {
            document.Objects.Insert(0, layer);
            document.ImagePng = null;
        }
        else document.Objects[index] = layer;

        if (left != 0 || top != 0)
            foreach (var mark in document.Objects) mark.Move(-left, -top);

        document.Width = (int)(right - left);
        document.Height = (int)(bottom - top);
        document.SelectedId = layer.Id;
    }

    internal static bool RemoveStrip(Document document, Box selection)
    {
        int x = (int)Math.Clamp(Math.Floor(selection.X), 0, document.Width);
        int y = (int)Math.Clamp(Math.Floor(selection.Y), 0, document.Height);
        int stripWidth = (int)Math.Clamp(Math.Ceiling(selection.X + selection.Width), 0, document.Width) - x;
        int stripHeight = (int)Math.Clamp(Math.Ceiling(selection.Y + selection.Height), 0, document.Height) - y;
        if (stripWidth < 2 || stripHeight < 2) return false;
        bool horizontal = stripWidth >= stripHeight;
        int width = document.Width - (horizontal ? 0 : stripWidth);
        int height = document.Height - (horizontal ? stripHeight : 0);
        Document.ValidateSize(width, height);

        using var original = Create(document);
        Draw(original, document);
        using var image = original.Snapshot();
        var result = new Document { Width = width, Height = height, CanvasColor = null };
        using var surface = Create(result);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        if (horizontal)
        {
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, width, y));
            canvas.DrawImage(image, 0, 0);
            canvas.Restore();
            canvas.ClipRect(new SKRect(0, y, width, height));
            canvas.DrawImage(image, 0, -stripHeight);
        }
        else
        {
            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, x, height));
            canvas.DrawImage(image, 0, 0);
            canvas.Restore();
            canvas.ClipRect(new SKRect(x, 0, width, height));
            canvas.DrawImage(image, -stripWidth, 0);
        }
        using var output = surface.Snapshot();
        using var encoded = output.Encode(SKEncodedImageFormat.Png, 100);
        byte[] resultPng = encoded.ToArray();
        var layer = CreateScreenshotLayer(resultPng, GetScreenshotContent(resultPng));
        document.Remember();
        document.Width = width;
        document.Height = height;
        document.CanvasColor = null;
        document.ImagePng = null;
        document.Objects.Clear();
        document.Objects.Add(layer);
        document.SelectedId = null;
        return true;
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
