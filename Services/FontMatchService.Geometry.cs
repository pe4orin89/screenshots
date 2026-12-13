using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;

namespace Screenshots.Services;

public static partial class FontMatchService
{
    private sealed record WordSample(string Text, InkSample Ink, int Weight);

    private static Rect StrokeTarget(Int32Rect strokes) =>
        new(strokes.X + .25, strokes.Y + .25, Math.Max(1, strokes.Width - .5), Math.Max(1, strokes.Height - .5));

    private static WordSample[] SampleSeparateWords(BitmapSource image, OcrSelection ocr, Color background, Color ink, CancellationToken token)
    {
        var boxes = ocr.WordBounds;
        if (boxes.Count < 2) return Array.Empty<WordSample>();
        var tokens = Regex.Matches(ocr.Text.Normalize(), @"\S+");
        if (tokens.Count != boxes.Count) return Array.Empty<WordSample>();
        // OCR joins words with one space. Its text cannot reproduce a layout with columns or distant lines.
        bool separated = ocr.Text.Contains('\n') || Enumerable.Range(1, boxes.Count - 1).Any(i =>
            boxes[i].Left - boxes[i - 1].Right > Math.Max(4, .7 * Math.Min(boxes[i].Height, boxes[i - 1].Height)));
        if (!separated) return Array.Empty<WordSample>();

        var samples = new List<WordSample>();
        foreach (var word in tokens.Select((token, i) => (Text: token.Value, Box: boxes[i], Letters: token.Value.EnumerateRunes().Count(Rune.IsLetterOrDigit)))
            .Where(word => word.Letters > 0)
            .OrderByDescending(word => Math.Min(word.Letters, 12)).ThenByDescending(word => word.Box.Width))
        {
            token.ThrowIfCancellationRequested();
            if (SampleInk(image, word.Box, WordBackground(image, word.Box, background), ink) is { Strokes.IsEmpty: false } sample)
                samples.Add(new WordSample(word.Text, sample, Math.Min(word.Letters, 12)));
            if (samples.Count == 5) break;
        }
        return samples.ToArray();
    }

    private static (double Size, double Difference) MatchWordShapes(Candidate face, WordSample[] words, double firstOutline,
        (double Size, double Difference)? native, CancellationToken token)
    {
        var votes = new List<(double Size, double Difference, int Weight)>();
        for (int i = 0; i < words.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var word = words[i];
            var outline = i == 0 ? face.Outline : PrototypeService.Measure(word.Text, face.Typeface, SampleFontSize).BuildGeometry(new Point());
            var bounds = outline.Bounds;
            if (bounds.IsEmpty || bounds.Height < 1 || bounds.Width < 1) continue;
            var (size, widthError) = SizeFromInk(bounds, word.Ink.Bounds);
            double difference = i == 0 ? firstOutline : ScoreOutline(outline, word.Ink) + .25 * widthError;
            var fit = BestRasterFit(FitOutlineSize(outline, word.Ink, size), difference, i == 0 ? native : null);
            votes.Add((fit.Size, fit.Difference, word.Weight));
        }
        if (votes.Count == 0) return (face.Size, double.PositiveInfinity);
        votes.Sort((a, b) => a.Size.CompareTo(b.Size));
        int totalWeight = votes.Sum(vote => vote.Weight), seen = 0;
        double median = votes.First(vote => (seen += vote.Weight) * 2 >= totalWeight).Size;
        double score = votes.Sum(vote => vote.Weight * (vote.Difference + .16 * Math.Abs(Math.Log(vote.Size / median)))) / totalWeight;
        return (median, score);
    }

    private static (double Size, double Difference) BestRasterFit((double Size, double Difference) geometry, double normalizedOutline,
        (double Size, double Difference)? native)
    {
        double vectorScore = .6 * geometry.Difference + .4 * normalizedOutline;
        return native is { } raster && raster.Difference + .018 < vectorScore
            ? (raster.Size, raster.Difference + .018) : (geometry.Size, vectorScore);
    }

    private static (double Size, double Difference) FitOutlineSize(Geometry outline, InkSample sample, double estimate)
    {
        var bounds = outline.Bounds;
        double scaleX = sample.Target.Width / sample.Bounds.Width, scaleY = sample.Target.Height / sample.Bounds.Height;
        var center = new Point(sample.Target.Left + sample.Target.Width / 2, sample.Target.Top + sample.Target.Height / 2);
        double strokeSize = estimate;
        if (!sample.Strokes.IsEmpty)
        {
            // The outermost anti-aliased pixels can be only partly covered.
            var ink = StrokeTarget(sample.Strokes);
            strokeSize = SizeFromInk(bounds, new Rect(0, 0, ink.Width / scaleX, ink.Height / scaleY)).Size;
            center.X = (center.X + ink.X + ink.Width / 2) / 2;
            center.Y = (center.Y + ink.Y + ink.Height / 2) / 2;
        }
        double bestSize = estimate, best = double.PositiveInfinity;
        void CompareSize(double size)
        {
            size = Math.Clamp(size, 6, 600);
            double width = bounds.Width * size / SampleFontSize * scaleX, height = bounds.Height * size / SampleFontSize * scaleY;
            var target = new Rect(center.X - width / 2, center.Y - height / 2, width, height);
            double score = CompareOutline(outline, bounds, sample, target);
            if (score < best) { best = score; bestSize = size; }
        }
        foreach (double size in new[] { estimate, strokeSize, strokeSize * .96, strokeSize * 1.04 }.Distinct())
            CompareSize(size);
        double coarse = bestSize, step = Math.Clamp(coarse * .02, .125, .5);
        CompareSize(coarse - step);
        CompareSize(coarse + step);
        return (bestSize, best);
    }
}
