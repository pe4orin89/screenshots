using System.Runtime.InteropServices;
using SkiaSharp;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public static partial class RenderEngine
{
    internal sealed record FontSuggestion(string Family, double Size, bool Bold, bool Italic, Pt Origin, double Score)
    {
        public override string ToString() => $"{Family} · {Size:0.#} px" +
            (Bold ? " · " + Words.T("Bold") : "") + (Italic ? " · " + Words.T("Italic") : "");
    }

    internal static (byte[] Png, double ScaleX, double ScaleY) PrepareOcrSelection(byte[] png)
    {
        using var bitmap = SKBitmap.Decode(png) ?? throw new InvalidDataException("The image cannot be decoded.");
        double scale = Math.Min(3, Math.Min(2400d / bitmap.Width, 1200d / bitmap.Height));
        int width = Math.Max(1, (int)Math.Round(bitmap.Width * scale));
        int height = Math.Max(1, (int)Math.Round(bitmap.Height * scale));
        if (width == bitmap.Width && height == bitmap.Height) return (png, 1, 1);
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        using var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium };
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawBitmap(bitmap, new SKRect(0, 0, width, height), paint);
        using var image = surface.Snapshot();
        using var output = image.Encode(SKEncodedImageFormat.Png, 100);
        return (output.ToArray(), width / (double)bitmap.Width, height / (double)bitmap.Height);
    }

    internal static FontSuggestion[] MatchFonts(TextSample sample, RecognizedText recognized, IEnumerable<string> installed)
    {
        if (recognized.Bounds is not Box bounds || string.IsNullOrWhiteSpace(recognized.Text)) return [];
        using var original = SKBitmap.Decode(sample.Png) ?? throw new InvalidDataException("The image cannot be decoded.");
        var crop = new SKRect((float)bounds.X, (float)bounds.Y, (float)(bounds.X + bounds.Width), (float)(bounds.Y + bounds.Height));
        crop.Intersect(new SKRect(0, 0, original.Width, original.Height));
        if (crop.Width < 1 || crop.Height < 1) return [];

        var scale = Math.Min(1f, Math.Min(512 / crop.Width, 160 / crop.Height));
        int width = Math.Max(1, (int)Math.Round(crop.Width * scale));
        int height = Math.Max(1, (int)Math.Round(crop.Height * scale));
        using var source = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(source))
        using (var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium })
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawBitmap(original, crop, new SKRect(0, 0, width, height), paint);
        }
        var background = Color(sample.Background);
        double contrast = Math.Max(45, Distance(background, Color(sample.Ink)));
        var expected = source.Pixels.Select(pixel => Math.Clamp(Distance(pixel, background) / contrast, 0, 1)).ToArray();

        var lines = recognized.Text.Split('\n');
        using var candidate = new SKBitmap(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var candidateCanvas = new SKCanvas(candidate);
        var pixels = new int[expected.Length];
        var suggestions = new List<FontSuggestion>();
        (bool Bold, bool Italic)[] styles = [(false, false), (true, false), (false, true), (true, true)];
        foreach (string family in installed.Where(name => !name.StartsWith('.')).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            FontSuggestion? best = null;
            foreach (var (bold, italic) in styles)
            {
                using var typeface = TextTypeface(family, bold, italic);
                using var paint = new SKPaint { Typeface = typeface, TextSize = 64, Color = SKColors.White, IsAntialias = true };
                if (lines.Any(line => !paint.ContainsGlyphs(line))) continue;
                SKRect ink = TextInkBounds(paint, lines);
                if (ink.Width < 1 || ink.Height < 1) continue;
                double fitWidth = crop.Width / ink.Width, fitHeight = crop.Height / ink.Height;
                double size = Math.Clamp(64 * Math.Sqrt(fitWidth * fitHeight), 6, 600);
                float ratio = (float)(size / 64);
                candidateCanvas.Clear(SKColors.Black);
                candidateCanvas.Save();
                // Compare letter shapes at the same extent. Penalize the stretch separately.
                candidateCanvas.Scale(width / ink.Width, height / ink.Height);
                candidateCanvas.Translate(-ink.Left, -ink.Top);
                for (int row = 0; row < lines.Length; row++)
                    candidateCanvas.DrawText(lines[row], 0, row * paint.FontSpacing, paint);
                candidateCanvas.Restore();
                candidateCanvas.Flush();
                Marshal.Copy(candidate.GetPixels(), pixels, 0, pixels.Length);
                double error = 0;
                for (int index = 0; index < pixels.Length; index++)
                    error += Math.Abs(expected[index] - (pixels[index] & 255) / 255d);
                double score = error / pixels.Length + .25 * Math.Abs(Math.Log(fitWidth / fitHeight));
                if (best == null || score < best.Score)
                {
                    var origin = new Pt(sample.Area.X + crop.Left - ink.Left * ratio,
                        sample.Area.Y + crop.Top + (paint.FontMetrics.Ascent - ink.Top) * ratio);
                    best = new(family, Math.Round(size, 1), bold, italic, origin, score);
                }
            }
            if (best != null) suggestions.Add(best);
        }
        return suggestions.OrderBy(match => match.Score).Take(3).ToArray();
    }

    private static SKRect TextInkBounds(SKPaint paint, string[] lines)
    {
        var ink = SKRect.Empty;
        float spacing = paint.FontSpacing;
        for (int index = 0; index < lines.Length; index++)
        {
            var line = SKRect.Empty;
            paint.MeasureText(lines[index], ref line);
            if (line.IsEmpty) continue;
            line.Offset(0, index * spacing);
            ink = ink.IsEmpty ? line : SKRect.Union(ink, line);
        }
        return ink;
    }

    private static int Distance(SKColor a, SKColor b) => Math.Abs(a.Red - b.Red) + Math.Abs(a.Green - b.Green) +
        Math.Abs(a.Blue - b.Blue) + Math.Abs(a.Alpha - b.Alpha);
}
