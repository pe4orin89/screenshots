using Screenshots.Mac.Core;
using SkiaSharp;

namespace Screenshots.Mac;

public static partial class RenderEngine
{
    internal static byte[] ComposeDisplays(IReadOnlyList<(ScreenRegion Bounds, byte[] Png)> displays)
    {
        int left = displays.Min(display => display.Bounds.X);
        int top = displays.Min(display => display.Bounds.Y);
        double width = displays.Max(display => (double)display.Bounds.X + display.Bounds.Width) - left;
        double height = displays.Max(display => (double)display.Bounds.Y + display.Bounds.Height) - top;
        double scale = displays.Max(display => ImageSize(display.Png).Width / (double)display.Bounds.Width);
        scale = Math.Min(scale, Math.Min(16000 / Math.Max(width, height), Math.Sqrt(80_000_000 / (width * height))));
        Document result = new() { Width = (int)Math.Floor(width * scale), Height = (int)Math.Floor(height * scale), CanvasColor = null };
        Document.ValidateSize(result.Width, result.Height);
        using var surface = Create(result);
        surface.Canvas.Clear(SKColors.Transparent);
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.High };
        foreach (var (bounds, png) in displays)
        {
            using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidDataException("The display image cannot be decoded.");
            float x = (float)((bounds.X - left) * scale), y = (float)((bounds.Y - top) * scale);
            surface.Canvas.DrawBitmap(bitmap,
                new SKRect(x, y, x + (float)(bounds.Width * scale), y + (float)(bounds.Height * scale)), paint);
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }
}
