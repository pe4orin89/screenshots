using SkiaSharp;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public static partial class RenderEngine
{
    internal sealed record TextSample(Box Area, byte[] Png, string Background, string Ink, Pt InkOrigin, double InkHeight);

    internal static TextSample SampleText(Document document, Box region)
    {
        int left = Math.Clamp((int)Math.Floor(region.X), 0, document.Width - 1);
        int top = Math.Clamp((int)Math.Floor(region.Y), 0, document.Height - 1);
        int right = Math.Clamp((int)Math.Ceiling(region.X + region.Width), left + 1, document.Width);
        int bottom = Math.Clamp((int)Math.Ceiling(region.Y + region.Height), top + 1, document.Height);
        using var surface = Create(document);
        Draw(surface, document);
        using var image = surface.Snapshot();
        using var pixels = surface.PeekPixels();
        var border = new List<SKColor>();
        int step = Math.Max(1, (right - left + bottom - top) / 500);
        void Sample(int x, int y)
        {
            if (x >= 0 && x < document.Width && y >= 0 && y < document.Height) border.Add(pixels.GetPixelColor(x, y));
        }
        for (int offset = 1; offset <= 3; offset++)
        {
            for (int x = left; x < right; x += step) { Sample(x, top - offset); Sample(x, bottom - 1 + offset); }
            for (int y = top; y < bottom; y += step) { Sample(left - offset, y); Sample(right - 1 + offset, y); }
        }
        if (border.Count == 0)
        {
            for (int x = left; x < right; x += step) { Sample(x, top); Sample(x, bottom - 1); }
            for (int y = top; y < bottom; y += step) { Sample(left, y); Sample(right - 1, y); }
        }
        SKColor background = Dominant(border);
        var inkSamples = new List<SKColor>();
        int inkLeft = right, inkTop = bottom, inkBottom = top;
        int sampleStep = Math.Max(1, (int)Math.Sqrt((right - left) * (long)(bottom - top) / 120_000d));
        for (int y = top; y < bottom; y += sampleStep)
            for (int x = left; x < right; x += sampleStep)
            {
                var c = pixels.GetPixelColor(x, y);
                if (c.Alpha < 128 || Math.Abs(c.Red - background.Red) + Math.Abs(c.Green - background.Green) + Math.Abs(c.Blue - background.Blue) < 100) continue;
                inkSamples.Add(c);
                inkLeft = Math.Min(inkLeft, x); inkTop = Math.Min(inkTop, y); inkBottom = Math.Max(inkBottom, y);
            }
        bool foundInk = inkSamples.Count > 0;
        SKColor ink = foundInk ? Dominant(inkSamples) : background.Red + background.Green + background.Blue > 380 ? SKColors.Black : SKColors.White;
        using var subset = image.Subset(new SKRectI(left, top, right, bottom));
        using var png = subset.Encode(SKEncodedImageFormat.Png, 100);
        return new(new Box(left, top, right - left, bottom - top), png.ToArray(), background.ToString(), ink.ToString(),
            new Pt(foundInk ? inkLeft : left, foundInk ? inkTop : top), foundInk ? inkBottom - inkTop + 1 : bottom - top);
    }

    private static SKColor Dominant(IEnumerable<SKColor> samples) => samples
        .GroupBy(c => (c.Alpha / 16, c.Red / 16, c.Green / 16, c.Blue / 16))
        .MaxBy(group => group.Count())!.First();

    internal static Mark ReplacementPatch(Box area, string background)
    {
        // A one-pixel image gives an editable, exact replacement, including transparent fills.
        var pixel = new Document { Width = 1, Height = 1, CanvasColor = background };
        return new Mark
        {
            Tool = Tool.Image, ReplacesUnderlay = true, ImagePng = Png(pixel),
            X = area.X, Y = area.Y, EndX = area.X + area.Width, EndY = area.Y + area.Height
        };
    }
}
