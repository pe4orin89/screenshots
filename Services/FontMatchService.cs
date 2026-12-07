using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;

namespace Screenshots.Services;

public static class FontMatchService
{
    private const double SampleFontSize = 64;
    private static readonly string[] CommonFamilies =
    {
        "Segoe UI", "Arial", "Calibri", "Aptos", "Tahoma", "Verdana", "Roboto", "Inter", "Microsoft Sans Serif", "Lucida Sans",
        "Lucida Sans Unicode", "Trebuchet MS", "Times New Roman", "Georgia", "Consolas", "Courier New", "Cambria", "Segoe UI Variable"
    };

    private static readonly (bool Bold, bool Italic)[] Styles = { (false, false), (true, false), (false, true), (true, true) };

    private sealed record Candidate(string Family, bool Bold, bool Italic, double Size, Geometry Outline, double WidthError, double StylePenalty);

    internal static async Task<(string Text, IReadOnlyList<FontSuggestion> Matches)> MatchSelectionAsync(BitmapSource image,
        OcrSelection ocr, Color background, Color ink, IEnumerable<string> installed, CancellationToken token)
    {
        var primary = MatchAsync(image, ocr, background, ink, installed, token);
        var alternative = OcrService.RecognizeLatinIdentifierAlternativeAsync(image, ocr, token);
        await Task.WhenAll(primary, alternative).ConfigureAwait(false);
        var matches = await primary.ConfigureAwait(false);
        string? latin = await alternative.ConfigureAwait(false);
        if (latin != null)
        {
            var latinMatches = await MatchAsync(image, ocr with { Text = latin }, background, ink, installed, token).ConfigureAwait(false);
            if (latinMatches.Count != 0 && (matches.Count == 0 || latinMatches[0].Score < .8 * matches[0].Score))
                return (latin, latinMatches);
        }
        return (ocr.Text, matches);
    }

    public static Task<IReadOnlyList<FontSuggestion>> MatchAsync(BitmapSource image, OcrSelection ocr, Color background, Color ink, IEnumerable<string> installed, CancellationToken token)
    {
        var families = installed.ToArray(); var completion = new TaskCompletionSource<IReadOnlyList<FontSuggestion>>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.TrySetResult(Match(image, ocr, background, ink, families, token)); }
            catch (OperationCanceledException) { completion.TrySetCanceled(token); }
            catch (Exception ex) { completion.TrySetException(ex); }
        }) { IsBackground = true, Name = "Screenshots font matching" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
    }
    internal static IReadOnlyList<FontSuggestion> Match(BitmapSource image, OcrSelection ocr, Color background, Color ink, IEnumerable<string> installed, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(ocr.Text) || ocr.Bounds.IsEmpty) return Array.Empty<FontSuggestion>();
        token.ThrowIfCancellationRequested();
        var inkBounds = Rect.Intersect(ocr.Bounds, new Rect(0, 0, image.PixelWidth, image.PixelHeight));
        var cropRect = ImageOperations.PixelRect(inkBounds, image);
        if (cropRect.IsEmpty) return Array.Empty<FontSuggestion>();

        var crop = new CroppedBitmap(image, cropRect);
        double scale = Math.Min(1, Math.Min(512.0 / crop.PixelWidth, 120.0 / crop.PixelHeight));
        int width = Math.Max(1, (int)Math.Round(crop.PixelWidth * scale));
        int height = Math.Max(1, (int)Math.Round(crop.PixelHeight * scale));
        double scaleX = width / (double)crop.PixelWidth;
        double scaleY = height / (double)crop.PixelHeight;
        var target = new Rect((inkBounds.X - cropRect.X) * scaleX, (inkBounds.Y - cropRect.Y) * scaleY,
            inkBounds.Width * scaleX, inkBounds.Height * scaleY);
        var source = PrototypeService.Pixels(scale == 1 ? crop : ImageOperations.Resize(crop, width, height));
        var expected = new double[width * height];
        double inkDistance = Math.Max(45, PrototypeService.Distance(background, ink));
        for (int i = 0; i < expected.Length; i++)
        {
            int offset = i * 4;
            var pixel = Color.FromArgb(source[offset + 3], source[offset + 2], source[offset + 1], source[offset]);
            expected[i] = Math.Clamp(PrototypeService.Distance(pixel, background) / inkDistance, 0, 1);
        }

        var available = installed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var families = CommonFamilies.Where(available.Contains).Concat(available.Except(CommonFamilies, StringComparer.OrdinalIgnoreCase)).ToArray();
        string text = ocr.Text.Normalize();
        var codePoints = text.EnumerateRunes()
            .Where(r => !Rune.IsWhiteSpace(r) && Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control or UnicodeCategory.Format))
            .Select(r => r.Value).Distinct().ToArray();
        var candidates = MeasureCandidates(families, text, inkBounds, codePoints, token).ToArray();
        if (candidates.Length == 0)
            candidates = MeasureCandidates(families.Take(6), text, inkBounds, Array.Empty<int>(), token).ToArray();

        var matches = new List<FontSuggestion>();
        // Width is a cheap way to shortlist faces before rendering and comparing their ink.
        foreach (var candidate in candidates.OrderBy(c => .25 * c.WidthError + c.StylePenalty).Take(96))
        {
            token.ThrowIfCancellationRequested();
            var bounds = candidate.Outline.Bounds;
            var rendered = ImageOperations.Render(width, height, dc =>
            {
                dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, width, height));
                dc.PushTransform(new TranslateTransform(target.X, target.Y));
                dc.PushTransform(new ScaleTransform(target.Width / bounds.Width, target.Height / bounds.Height));
                dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
                dc.DrawGeometry(Brushes.White, null, candidate.Outline);
                dc.Pop(); dc.Pop(); dc.Pop();
            });
            double score = CompareInk(expected, PrototypeService.Pixels(rendered), width, height) + .25 * candidate.WidthError + candidate.StylePenalty;
            matches.Add(new(candidate.Family, Math.Round(candidate.Size, 1), candidate.Bold, candidate.Italic, score));
        }
        return matches.GroupBy(c => c.Family).Select(g => g.MinBy(c => c.Score)!).OrderBy(c => c.Score).Take(3).ToArray();
    }

    private static IEnumerable<Candidate> MeasureCandidates(IEnumerable<string> families, string text, Rect inkBounds, int[] codePoints, CancellationToken token)
    {
        foreach (string family in families)
        {
            var font = new FontFamily(family);
            // Prefer a common face or a genuine font style when the rendered shapes almost tie.
            double familyPenalty = CommonFamilies.Contains(family, StringComparer.OrdinalIgnoreCase) ? 0 : .025;
            foreach (var (bold, italic) in Styles)
            {
                token.ThrowIfCancellationRequested();
                var typeface = new Typeface(font, italic ? FontStyles.Italic : FontStyles.Normal,
                    bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                typeface.TryGetGlyphTypeface(out var face);
                if (codePoints.Length != 0 && (face == null || codePoints.Any(c => !face.CharacterToGlyphMap.ContainsKey(c))))
                    continue;

                var outline = PrototypeService.Measure(text, typeface, SampleFontSize).BuildGeometry(new Point());
                var bounds = outline.Bounds;
                if (bounds.IsEmpty || bounds.Height < 1 || bounds.Width < 1) continue;
                double size = Math.Clamp(SampleFontSize * inkBounds.Height / bounds.Height, 6, 600);
                double actualWidth = bounds.Width * size / SampleFontSize;
                double stylePenalty = familyPenalty + (face == null || face.StyleSimulations == StyleSimulations.None ? 0 : .045);
                yield return new(family, bold, italic, size, outline, Math.Abs(Math.Log(actualWidth / inkBounds.Width)), stylePenalty);
            }
        }
    }

    private static double CompareInk(double[] expected, byte[] rendered, int width, int height)
    {
        double ink = 0, pixelError = 0, rowError = 0;
        int bands = Math.Min(6, width);
        for (int y = 0; y < height; y++)
        for (int band = 0; band < bands; band++)
        {
            double sourceRow = 0, candidateRow = 0;
            for (int x = band * width / bands; x < (band + 1) * width / bands; x++)
            {
                int index = y * width + x;
                double source = expected[index], candidate = rendered[index * 4] / 255.0;
                pixelError += Math.Abs(source - candidate);
                sourceRow += source;
                candidateRow += candidate;
            }
            ink += sourceRow + candidateRow;
            rowError += Math.Abs(sourceRow - candidateRow);
        }
        // Compare local rows too, so differences in numeral height and baseline affect the ranking.
        return (.7 * pixelError + .3 * rowError) / Math.Max(1, ink);
    }
}
