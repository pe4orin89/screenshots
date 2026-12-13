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

public static partial class FontMatchService
{
    private const double SampleFontSize = 64;
    private static readonly string[] CommonFamilies =
    {
        "Segoe UI", "Segoe UI Variable Text", "Segoe UI Variable Small", "Segoe UI Variable Display",
        "Arial", "Calibri", "Aptos", "Tahoma", "Verdana", "Roboto", "Inter", "Microsoft Sans Serif", "Lucida Sans",
        "Lucida Sans Unicode", "Trebuchet MS", "Times New Roman", "Georgia", "Consolas", "Courier New", "Cambria", "Segoe UI Variable"
    };

    private static readonly (int Weight, bool Italic)[] Styles =
    {
        (TextWeights.Regular, false), (TextWeights.Medium, false), (TextWeights.SemiBold, false), (TextWeights.Bold, false),
        (TextWeights.Regular, true), (TextWeights.Medium, true), (TextWeights.SemiBold, true), (TextWeights.Bold, true)
    };

    private sealed record Candidate(string Family, Typeface Typeface, int Weight, bool Italic, double Size, Geometry Outline, double WidthError, double StylePenalty);
    private sealed record InkSample(Rect Bounds, Rect Target, int Width, int Height, byte[] Pixels, Int32Rect Strokes);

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
        var words = SampleSeparateWords(image, ocr, background, ink, token);
        string text = words.Length > 0 ? words[0].Text : ocr.Text.Normalize();
        var sample = words.Length > 0 ? words[0].Ink :
            SampleInk(image, ocr.Bounds, ocr.WordBounds.Count <= 1 ? WordBackground(image, ocr.Bounds, background) : background, ink);
        if (sample == null) return Array.Empty<FontSuggestion>();

        var available = installed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var families = CommonFamilies.Where(available.Contains).Concat(available.Except(CommonFamilies, StringComparer.OrdinalIgnoreCase)).ToArray();
        var codePoints = ocr.Text.Normalize().EnumerateRunes()
            .Where(r => !Rune.IsWhiteSpace(r) && Rune.GetUnicodeCategory(r) is not (UnicodeCategory.Control or UnicodeCategory.Format))
            .Select(r => r.Value).Distinct().ToArray();
        var candidates = MeasureCandidates(families, text, sample.Bounds, codePoints, token).ToArray();
        if (candidates.Length == 0)
            candidates = MeasureCandidates(families.Take(6), text, sample.Bounds, Array.Empty<int>(), token).ToArray();

        // Width is a cheap way to shortlist faces before rendering and comparing their ink.
        var measured = new List<(Candidate Face, double Difference)>();
        foreach (var candidate in candidates.OrderBy(c => .25 * c.WidthError + c.StylePenalty).Take(96))
        {
            token.ThrowIfCancellationRequested();
            double difference = ScoreOutline(candidate.Outline, sample) + .25 * candidate.WidthError;
            measured.Add((candidate, difference));
        }
        bool small = CanMatchNative(sample, text);
        using var raster = small ? new NativeTextRaster(sample) : null;
        var nativeMeasurable = measured.Where(m => m.Face.Weight is TextWeights.Regular or TextWeights.Bold);
        var rasterCandidates = small ? nativeMeasurable.OrderBy(m => m.Difference + m.Face.StylePenalty).Take(22)
            .Concat(nativeMeasurable.Where(m => CommonFamilies.Contains(m.Face.Family, StringComparer.OrdinalIgnoreCase)).Take(24))
            .Select(m => m.Face).ToHashSet() : null;
        var preliminary = new List<(Candidate Face, double Outline, (double Size, double Difference)? Native, double Penalty, double Rank)>();
        foreach (var (candidate, difference) in measured)
        {
            token.ThrowIfCancellationRequested();
            var native = rasterCandidates?.Contains(candidate) == true
                ? raster!.Match(text, candidate.Family, candidate.Size, candidate.Weight == TextWeights.Bold, candidate.Italic, token) : null;
            // A few anti-aliased edge pixels should not determine a different weight or slant.
            double ambiguityPenalty = small ? (candidate.Italic ? .028 : 0) + (candidate.Weight - TextWeights.Regular) * .00004 : 0;
            double penalty = candidate.StylePenalty + ambiguityPenalty;
            double rank = Math.Min(difference, native?.Difference + .018 ?? double.PositiveInfinity) + penalty;
            preliminary.Add((candidate, difference, native, penalty, rank));
        }
        var matches = new List<FontSuggestion>();
        foreach (var (face, outline, native, penalty, _) in preliminary.OrderBy(item => item.Rank).Take(20))
        {
            token.ThrowIfCancellationRequested();
            var fit = words.Length > 0
                ? MatchWordShapes(face, words, outline, native, token)
                : BestRasterFit(FitOutlineSize(face.Outline, sample, face.Size), outline, native);
            matches.Add(new FontSuggestion(face.Family, Math.Round(fit.Size, 2), face.Weight == TextWeights.Bold, face.Italic, fit.Difference + penalty)
            { FontWeightOverride = TextWeights.Override(face.Weight) });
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
            foreach (var (weight, italic) in Styles)
            {
                token.ThrowIfCancellationRequested();
                var typeface = new Typeface(font, italic ? FontStyles.Italic : FontStyles.Normal,
                    FontWeight.FromOpenTypeWeight(weight), FontStretches.Normal);
                typeface.TryGetGlyphTypeface(out var face);
                // Some families resolve an intermediate weight to their regular or bold face.
                if (TextWeights.Override(weight) != null && face?.Weight.ToOpenTypeWeight() != weight) continue;
                if (codePoints.Length != 0 && (face == null || codePoints.Any(c => !face.CharacterToGlyphMap.ContainsKey(c))))
                    continue;

                var outline = PrototypeService.Measure(text, typeface, SampleFontSize).BuildGeometry(new Point());
                var bounds = outline.Bounds;
                if (bounds.IsEmpty || bounds.Height < 1 || bounds.Width < 1) continue;
                var (size, widthError) = SizeFromInk(bounds, inkBounds);
                double stylePenalty = familyPenalty + (face == null || face.StyleSimulations == StyleSimulations.None ? 0 : .045);
                yield return new(family, typeface, weight, italic, size, outline, widthError, stylePenalty);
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
        var expected = new byte[width * height];
        double backRed = background.R * background.A / 255.0, backGreen = background.G * background.A / 255.0;
        double backBlue = background.B * background.A / 255.0;
        double alpha = ink.A - background.A;
        double red = ink.R * ink.A / 255.0 - backRed, green = ink.G * ink.A / 255.0 - backGreen, blue = ink.B * ink.A / 255.0 - backBlue;
        double redWeight = red * .2126, greenWeight = green * .7152, blueWeight = blue * .0722;
        double strength = alpha * alpha + red * redWeight + green * greenWeight + blue * blueWeight;
        for (int i = 0; i < expected.Length; i++)
        {
            int offset = i * 4;
            byte pixelAlpha = source[offset + 3];
            double opacity = pixelAlpha / 255.0;
            // Project toward the ink colour rather than counting colour fringes as solid strokes.
            double coverage = strength >= 64
                ? ((pixelAlpha - background.A) * alpha +
                    (source[offset + 2] * opacity - backRed) * redWeight +
                    (source[offset + 1] * opacity - backGreen) * greenWeight +
                    (source[offset] * opacity - backBlue) * blueWeight) / strength
                : PrototypeService.Distance(Color.FromArgb(pixelAlpha, source[offset + 2], source[offset + 1], source[offset]), background) / 10;
            expected[i] = (byte)Math.Round(255 * Math.Clamp(coverage, 0, 1));
        }
        var strokes = StrokeBounds(expected, width, height);
        if (!strokes.IsEmpty)
        {
            // OCR boxes can include several empty pixels around a word. Fit the visible ink when that padding is significant.
            var tight = StrokeTarget(strokes);
            if (tight.Width >= 2 && target.Width - tight.Width >= 2)
            {
                target.X = tight.X;
                target.Width = tight.Width;
            }
            if (tight.Height >= 2 && target.Height - tight.Height >= 2)
            {
                target.Y = tight.Y;
                target.Height = tight.Height;
            }
            bounds = new Rect(left + target.X / scaleX, top + target.Y / scaleY, target.Width / scaleX, target.Height / scaleY);
        }
        return new InkSample(bounds, target, width, height, expected, strokes);
    }

    private static (double Size, double WidthError) SizeFromInk(Rect outline, Rect observed)
    {
        double heightSize = SampleFontSize * observed.Height / outline.Height;
        double widthRatio = Math.Log(observed.Width * outline.Height / (observed.Height * outline.Width));
        // Width adds evidence, but spacing and a clipped glyph can skew it more than height.
        double widthWeight = observed.Height <= 16 && observed.Width >= 4 * observed.Height ? .6 : .4;
        double size = heightSize * Math.Exp(widthWeight * Math.Clamp(widthRatio, -.22, .22));
        return (Math.Clamp(size, 6, 600), Math.Abs(widthRatio));
    }

    private static double ScoreOutline(Geometry outline, InkSample sample)
    {
        var bounds = outline.Bounds;
        if (bounds.IsEmpty || bounds.Height < 1 || bounds.Width < 1) return double.PositiveInfinity;
        return CompareOutline(outline, bounds, sample, sample.Target);
    }

    private static double CompareOutline(Geometry outline, Rect bounds, InkSample sample, Rect target)
    {
        var rendered = ImageOperations.Render(sample.Width, sample.Height, dc =>
        {
            dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, sample.Width, sample.Height));
            dc.PushTransform(new TranslateTransform(target.X, target.Y));
            dc.PushTransform(new ScaleTransform(target.Width / bounds.Width, target.Height / bounds.Height));
            dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y));
            dc.DrawGeometry(Brushes.White, null, outline);
            dc.Pop(); dc.Pop(); dc.Pop();
        });
        return CompareInk(sample.Pixels, PrototypeService.Pixels(rendered), sample.Width, sample.Height, 4);
    }

    private static (string Text, IReadOnlyList<FontSuggestion> Matches) RefineSelection(BitmapSource image, OcrSelection ocr,
        Color background, Color ink, string[] installed, IReadOnlyList<FontSuggestion> matches, CancellationToken token)
    {
        var tokens = Regex.Matches(ocr.Text, @"\S+");
        var boxes = tokens.Count == 1 ? new[] { ocr.Bounds } : ocr.WordBounds;
        if (tokens.Count != boxes.Count) return (ocr.Text, matches);

        var typefaces = matches.Select(match => new Typeface(new FontFamily(match.Family), match.Italic ? FontStyles.Italic : FontStyles.Normal,
            FontWeight.FromOpenTypeWeight(match.Weight), FontStretches.Normal)).ToArray();
        var revised = new StringBuilder(ocr.Text.Length);
        int next = 0;
        for (int i = 0; i < tokens.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var word = tokens[i];
            if (SampleInk(image, boxes[i], WordBackground(image, boxes[i], background), ink) is not { } sample) continue;
            string value = MatchCase(word.Value, sample, typefaces, matches[0], token);
            revised.Append(ocr.Text, next, word.Index - next);
            revised.Append(value);
            next = word.Index + word.Length;
        }
        revised.Append(ocr.Text, next, ocr.Text.Length - next);
        string text = revised.ToString();
        if (text != ocr.Text)
        {
            var revisedMatches = Match(image, ocr with { Text = text }, background, ink, installed, token);
            if (revisedMatches.Count != 0) matches = revisedMatches;
        }
        return (text, matches);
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

    private static string MatchCase(string text, InkSample ink, Typeface[] typefaces, FontSuggestion leading, CancellationToken token)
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
        if (original - best < Math.Max(.04, original * .15)) return text;
        if (leading.FontWeightOverride == null && CanMatchNative(ink, text))
        {
            using var raster = new NativeTextRaster(ink);
            (double Size, double Difference)? CompareNative(string candidate)
            {
                var outline = PrototypeService.Measure(candidate, typefaces[0], SampleFontSize).BuildGeometry(new Point()).Bounds;
                if (outline.IsEmpty || outline.Width < 1 || outline.Height < 1) return null;
                double size = SizeFromInk(outline, ink.Bounds).Size;
                return raster.Match(candidate, leading.Family, size, leading.Bold, leading.Italic, token);
            }
            // A size-specific raster can settle case differences that are ambiguous in stretched outlines.
            if (CompareNative(text) is { Difference: < .24 } confirmed && CompareNative(bestText) is { } revised &&
                confirmed.Difference - revised.Difference < .035) return text;
        }
        return bestText;
    }

    private static double CompareInk(byte[] expected, byte[] rendered, int width, int height, int step)
    {
        double ink = 0, pixelError = 0, rowError = 0, coverageDifference = 0;
        int bands = Math.Min(6, width);
        for (int y = 0; y < height; y++)
        for (int band = 0; band < bands; band++)
        {
            double sourceRow = 0, candidateRow = 0;
            for (int x = band * width / bands; x < (band + 1) * width / bands; x++)
            {
                int index = y * width + x;
                double source = expected[index], candidate = rendered[index * step];
                pixelError += Math.Abs(source - candidate);
                sourceRow += source;
                candidateRow += candidate;
            }
            ink += sourceRow + candidateRow;
            rowError += Math.Abs(sourceRow - candidateRow);
            coverageDifference += sourceRow - candidateRow;
        }
        // Local rows capture baseline differences. Overall coverage adds evidence about stroke weight.
        return (.7 * pixelError + .2 * rowError + .1 * Math.Abs(coverageDifference)) / Math.Max(255, ink);
    }
}
