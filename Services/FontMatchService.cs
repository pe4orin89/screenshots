using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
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
    private sealed record InkSample(Rect Bounds, Rect Target, int Width, int Height, double[] Pixels);

    internal static async Task<(string Text, IReadOnlyList<FontSuggestion> Matches)> MatchSelectionAsync(BitmapSource image,
        OcrSelection ocr, Color background, Color ink, IEnumerable<string> installed, CancellationToken token)
    {
        var families = installed.ToArray();
        var primary = MatchAsync(image, ocr, background, ink, families, token);
        var alternative = OcrService.RecognizeLatinIdentifierAlternativeAsync(image, ocr, token);
        await Task.WhenAll(primary, alternative).ConfigureAwait(false);
        var matches = await primary.ConfigureAwait(false);
        string? latin = await alternative.ConfigureAwait(false);
        if (latin != null)
        {
            var latinMatches = await MatchAsync(image, ocr with { Text = latin }, background, ink, families, token).ConfigureAwait(false);
            if (latinMatches.Count != 0 && (matches.Count == 0 || latinMatches[0].Score < .8 * matches[0].Score))
            {
                ocr = ocr with { Text = latin };
                matches = latinMatches;
            }
        }
        if (matches.Count == 0) return (ocr.Text, matches);
        return await OnFontThread(() => RefineSelection(image, ocr, background, ink, families, matches, token), token).ConfigureAwait(false);
    }

    public static Task<IReadOnlyList<FontSuggestion>> MatchAsync(BitmapSource image, OcrSelection ocr, Color background, Color ink, IEnumerable<string> installed, CancellationToken token)
    {
        var families = installed.ToArray();
        return OnFontThread(() => Match(image, ocr, background, ink, families, token), token);
    }

    private static Task<T> OnFontThread<T>(Func<T> work, CancellationToken token)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { completion.TrySetResult(work()); }
            catch (OperationCanceledException) { completion.TrySetCanceled(token); }
            catch (Exception ex) { completion.TrySetException(ex); }
        }) { IsBackground = true, Name = "Screenshots font matching" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); return completion.Task;
    }
    internal static IReadOnlyList<FontSuggestion> Match(BitmapSource image, OcrSelection ocr, Color background, Color ink, IEnumerable<string> installed, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(ocr.Text) || ocr.Bounds.IsEmpty) return Array.Empty<FontSuggestion>();
        token.ThrowIfCancellationRequested();
        var sample = SampleInk(image, ocr.Bounds, background, ink);
        if (sample == null) return Array.Empty<FontSuggestion>();

        var available = installed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var families = CommonFamilies.Where(available.Contains).Concat(available.Except(CommonFamilies, StringComparer.OrdinalIgnoreCase)).ToArray();
        string text = ocr.Text.Normalize();
        var codePoints = text.EnumerateRunes()
            .Where(r => !Rune.IsWhiteSpace(r) && Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control or UnicodeCategory.Format))
            .Select(r => r.Value).Distinct().ToArray();
        var candidates = MeasureCandidates(families, text, sample.Bounds, codePoints, token).ToArray();
        if (candidates.Length == 0)
            candidates = MeasureCandidates(families.Take(6), text, sample.Bounds, Array.Empty<int>(), token).ToArray();

        var matches = new List<FontSuggestion>();
        // Width is a cheap way to shortlist faces before rendering and comparing their ink.
        foreach (var candidate in candidates.OrderBy(c => .25 * c.WidthError + c.StylePenalty).Take(96))
        {
            token.ThrowIfCancellationRequested();
            double score = ScoreOutline(candidate.Outline, sample) + .25 * candidate.WidthError + candidate.StylePenalty;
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
                var (size, widthError) = SizeFromInk(bounds, inkBounds);
                double stylePenalty = familyPenalty + (face == null || face.StyleSimulations == StyleSimulations.None ? 0 : .045);
                yield return new(family, bold, italic, size, outline, widthError, stylePenalty);
            }
        }
    }

    private static InkSample? SampleInk(BitmapSource image, Rect bounds, Color background, Color ink)
    {
        bounds.Intersect(new Rect(0, 0, image.PixelWidth, image.PixelHeight));
        if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1) return null;
        int left = (int)Math.Floor(bounds.Left), top = (int)Math.Floor(bounds.Top);
        var crop = new CroppedBitmap(image, new Int32Rect(left, top,
            (int)Math.Ceiling(bounds.Right) - left, (int)Math.Ceiling(bounds.Bottom) - top));
        double scale = Math.Min(1, Math.Min(512.0 / crop.PixelWidth, 120.0 / crop.PixelHeight));
        int width = Math.Max(1, (int)Math.Round(crop.PixelWidth * scale));
        int height = Math.Max(1, (int)Math.Round(crop.PixelHeight * scale));
        double scaleX = width / (double)crop.PixelWidth, scaleY = height / (double)crop.PixelHeight;
        var target = new Rect((bounds.X - left) * scaleX, (bounds.Y - top) * scaleY, bounds.Width * scaleX, bounds.Height * scaleY);
        var source = PrototypeService.Pixels(scale == 1 ? crop : ImageOperations.Resize(crop, width, height));
        var expected = new double[width * height];
        double inkDistance = Math.Max(10, PrototypeService.Distance(background, ink));
        for (int i = 0; i < expected.Length; i++)
        {
            int offset = i * 4;
            var pixel = Color.FromArgb(source[offset + 3], source[offset + 2], source[offset + 1], source[offset]);
            expected[i] = Math.Clamp(PrototypeService.Distance(pixel, background) / inkDistance, 0, 1);
        }
        return new InkSample(bounds, target, width, height, expected);
    }

    private static (double Size, double WidthError) SizeFromInk(Rect outline, Rect observed)
    {
        double heightSize = SampleFontSize * observed.Height / outline.Height;
        double widthRatio = Math.Log(observed.Width * outline.Height / (observed.Height * outline.Width));
        // Width adds evidence, but spacing and a clipped glyph can skew it more than height.
        double size = heightSize * Math.Exp(.4 * Math.Clamp(widthRatio, -.22, .22));
        return (Math.Clamp(size, 6, 600), Math.Abs(widthRatio));
    }

    private static double ScoreOutline(Geometry outline, InkSample sample)
    {
        var bounds = outline.Bounds;
        if (bounds.IsEmpty || bounds.Height < 1 || bounds.Width < 1) return double.PositiveInfinity;
        var rendered = ImageOperations.Render(sample.Width, sample.Height, dc =>
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, sample.Width, sample.Height));
            dc.PushTransform(new TranslateTransform(sample.Target.X, sample.Target.Y));
            dc.PushTransform(new ScaleTransform(sample.Target.Width / bounds.Width, sample.Target.Height / bounds.Height));
            dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
            dc.DrawGeometry(Brushes.White, null, outline);
            dc.Pop(); dc.Pop(); dc.Pop();
        });
        return CompareInk(sample.Pixels, PrototypeService.Pixels(rendered), sample.Width, sample.Height);
    }

    private static (string Text, IReadOnlyList<FontSuggestion> Matches) RefineSelection(BitmapSource image, OcrSelection ocr,
        Color background, Color ink, string[] installed, IReadOnlyList<FontSuggestion> matches, CancellationToken token)
    {
        var tokens = Regex.Matches(ocr.Text, @"\S+");
        var boxes = tokens.Count == 1 ? new[] { ocr.Bounds } : ocr.WordBounds;
        if (tokens.Count != boxes.Count) return (ocr.Text, matches);

        var typefaces = matches.Select(match => new Typeface(new FontFamily(match.Family), match.Italic ? FontStyles.Italic : FontStyles.Normal,
            match.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal)).ToArray();
        var revised = new StringBuilder(ocr.Text.Length);
        var fittedWords = new List<(string Text, Rect Bounds)>();
        int next = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var word = tokens[i];
            if (SampleInk(image, boxes[i], WordBackground(image, boxes[i], background), ink) is not { } sample) continue;
            string value = MatchCase(word.Value, sample, typefaces, token);
            revised.Append(ocr.Text, next, word.Index - next);
            revised.Append(value);
            next = word.Index + word.Length;
            fittedWords.Add((value, sample.Bounds));
        }
        revised.Append(ocr.Text, next, ocr.Text.Length - next);
        string text = revised.ToString();
        if (text != ocr.Text)
        {
            var revisedMatches = Match(image, ocr with { Text = text }, background, ink, installed, token);
            if (revisedMatches.Count != 0) matches = revisedMatches;
        }
        return (text, matches.Select(match => match with { Size = FitWordSize(match, fittedWords) }).ToArray());
    }

    private static Color WordBackground(BitmapSource image, Rect word, Color fallback)
    {
        if (word.IsEmpty || word.Width * word.Height > 200_000) return fallback;
        var context = word;
        context.Inflate(4, 4);
        var area = ImageOperations.PixelRect(context, image);
        if (area.IsEmpty) return fallback;
        var crop = new CroppedBitmap(image, area);
        word.Offset(-area.X, -area.Y);
        var pixels = ImageOperations.PixelRect(word, crop);
        if (pixels.IsEmpty) return fallback;
        var estimate = PrototypeService.EstimateBackground(crop, pixels);
        return estimate.Uniformity >= .65 ? estimate.Color : fallback;
    }

    private static string MatchCase(string text, InkSample ink, Typeface[] typefaces, CancellationToken token)
    {
        string lower = text.ToLowerInvariant(), upper = text.ToUpperInvariant();
        if (lower == upper) return text;

        double Score(string candidate)
        {
            double best = double.PositiveInfinity;
            foreach (var typeface in typefaces)
            {
                token.ThrowIfCancellationRequested();
                var outline = PrototypeService.Measure(candidate, typeface, SampleFontSize).BuildGeometry(new Point());
                var fit = ScoreOutline(outline, ink);
                if (double.IsFinite(fit)) best = Math.Min(best, fit + .25 * SizeFromInk(outline.Bounds, ink.Bounds).WidthError);
            }
            return best;
        }

        string bestText = text;
        double original = Score(text), best = original;
        void Compare(string candidate)
        {
            double score = Score(candidate);
            if (score < best) { best = score; bestText = candidate; }
        }
        string title = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(lower);
        foreach (var candidate in new[] { lower, upper, title }.Distinct(StringComparer.Ordinal))
            if (candidate != text) Compare(candidate);

        // Check a possible case error inside a short word when the full-word variants still fit poorly.
        if (best > .16 && bestText.Length is >= 2 and <= 16)
        {
            var seed = bestText.ToCharArray();
            for (int i = 0; i < seed.Length; i++)
            {
                char before = seed[i];
                char after = char.IsUpper(before) ? char.ToLowerInvariant(before) : char.ToUpperInvariant(before);
                if (after == before) continue;
                seed[i] = after;
                Compare(new string(seed));
                seed[i] = before;
            }
        }

        // Some upper and lower case glyphs look alike at this scale. Keep OCR's choice if the evidence is close.
        return original - best >= Math.Max(.04, original * .15) ? bestText : text;
    }

    private static double FitWordSize(FontSuggestion match, List<(string Text, Rect Bounds)> words)
    {
        var sizes = new List<double>();
        foreach (var word in words)
        {
            if (word.Text.Count(char.IsLetterOrDigit) < 2) continue;
            var outline = PrototypeService.Measure(word.Text, match.Family, SampleFontSize, match.Bold, match.Italic).BuildGeometry(new Point()).Bounds;
            if (!outline.IsEmpty && outline.Width >= 1 && outline.Height >= 1) sizes.Add(SizeFromInk(outline, word.Bounds).Size);
        }
        if (sizes.Count == 0) return match.Size;
        sizes.Sort();
        // Per-word measurements keep inter-line spacing and large gaps out of the size estimate.
        return Math.Round((sizes[(sizes.Count - 1) / 2] + sizes[sizes.Count / 2]) / 2, 1);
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
