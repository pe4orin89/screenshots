using SkiaSharp;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public static partial class RenderEngine
{
    internal sealed record StitchInput(string Path, string Caption);
    internal sealed record StitchedImage(byte[] Png, int Width, int Height);

    internal static StitchedImage Stitch(IReadOnlyList<StitchInput> inputs, bool horizontal, int gap, CancellationToken token = default)
    {
        if (inputs.Count == 0) throw new ArgumentException("Add images to stitch.");
        gap = Math.Clamp(gap, 0, 100);
        var sizes = new SKSizeI[inputs.Count];
        for (int index = 0; index < inputs.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            using var codec = SKCodec.Create(inputs[index].Path) ?? throw new InvalidDataException("The image cannot be decoded.");
            Document.ValidateSize(codec.Info.Width, codec.Info.Height);
            sizes[index] = new(codec.Info.Width, codec.Info.Height);
        }

        int labelHeight = inputs.Any(input => !string.IsNullOrWhiteSpace(input.Caption)) ? 34 : 0;
        long spacing = (long)gap * (inputs.Count - 1);
        long width = horizontal ? sizes.Sum(size => (long)size.Width) + spacing : sizes.Max(size => size.Width);
        long height = horizontal ? sizes.Max(size => size.Height) + labelHeight
            : sizes.Sum(size => (long)size.Height + labelHeight) + spacing;
        if (width > 16000 || height > 16000) throw new InvalidDataException("Canvas size is outside supported limits.");
        Document.ValidateSize((int)width, (int)height);

        using var surface = SKSurface.Create(new SKImageInfo((int)width, (int)height)) ?? throw new InvalidDataException("Could not create the stitched image.");
        using var typeface = SKTypeface.FromFamilyName("Helvetica Neue");
        using var text = new SKPaint { Typeface = typeface, TextSize = 15, Color = SKColors.Black, IsAntialias = true };
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        int offset = 0;
        for (int index = 0; index < inputs.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var input = inputs[index];
            using var bitmap = SKBitmap.Decode(input.Path) ?? throw new InvalidDataException("The image cannot be decoded.");
            if (bitmap.Width != sizes[index].Width || bitmap.Height != sizes[index].Height)
                throw new IOException("An image changed while stitching. Try again.");
            int x = horizontal ? offset : ((int)width - bitmap.Width) / 2;
            int y = horizontal ? 0 : offset;
            canvas.DrawBitmap(bitmap, x, y);
            if (!string.IsNullOrWhiteSpace(input.Caption) && bitmap.Width > 16)
            {
                canvas.Save();
                canvas.ClipRect(new SKRect(x + 8, y + bitmap.Height, x + bitmap.Width - 8, y + bitmap.Height + labelHeight));
                canvas.DrawText(input.Caption.Trim(), x + 8, y + bitmap.Height + 22, text);
                canvas.Restore();
            }
            offset += (horizontal ? bitmap.Width : bitmap.Height + labelHeight) + gap;
        }
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return new(data.ToArray(), (int)width, (int)height);
    }
}
