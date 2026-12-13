using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;

namespace Screenshots.Services;

public static class PrototypeService
{
    internal static byte[] Pixels(BitmapSource image)
    {
        var converted = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0); byte[] pixels = new byte[image.PixelWidth * image.PixelHeight * 4]; converted.CopyPixels(pixels, image.PixelWidth * 4, 0); return pixels;
    }
    public static BackgroundEstimate EstimateBackground(BitmapSource image, Int32Rect area)
    {
        var pixels = Pixels(image); var samples = new List<Color>(); int w = image.PixelWidth, h = image.PixelHeight;
        void Sample(int x, int y)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            int i = (y * w + x) * 4; samples.Add(Color.FromArgb(pixels[i + 3], pixels[i + 2], pixels[i + 1], pixels[i]));
        }
        int step = Math.Max(1, (area.Width + area.Height) / 1000);
        for (int offset = 1; offset <= 4; offset++)
        {
            for (int x = area.X; x < area.X + area.Width; x += step) { Sample(x, area.Y - offset); Sample(x, area.Y + area.Height - 1 + offset); }
            for (int y = area.Y; y < area.Y + area.Height; y += step) { Sample(area.X - offset, y); Sample(area.X + area.Width - 1 + offset, y); }
        }
        if (samples.Count < 8)
        {
            for (int x = area.X; x < area.X + area.Width; x += step) { Sample(x, area.Y); Sample(x, area.Y + area.Height - 1); }
            for (int y = area.Y; y < area.Y + area.Height; y += step) { Sample(area.X, y); Sample(area.X + area.Width - 1, y); }
        }
        var dominant = samples.GroupBy(c => (c.A / 16, c.R / 16, c.G / 16, c.B / 16)).OrderByDescending(g => g.Count()).First();
        byte Median(IEnumerable<byte> values) { var all = values.OrderBy(x => x).ToArray(); return all[all.Length / 2]; }
        var color = Color.FromArgb(Median(dominant.Select(c => c.A)), Median(dominant.Select(c => c.R)), Median(dominant.Select(c => c.G)), Median(dominant.Select(c => c.B)));
        double uniformity = samples.Count(c => Distance(c, color) < 24) / (double)samples.Count;
        return new(color, uniformity);
    }
    internal static double Distance(Color a, Color b)
        => Math.Sqrt(DistanceSquared(a, b));

    private static double DistanceSquared(Color a, Color b)
    {
        double alpha = a.A - b.A;
        double red = (a.R * a.A - b.R * b.A) / 255.0;
        double green = (a.G * a.A - b.G * b.A) / 255.0;
        double blue = (a.B * a.A - b.B * b.A) / 255.0;
        return alpha * alpha + red * red + green * green + blue * blue;
    }

    public static Color EstimateInk(BitmapSource crop, Rect bounds, Color background, IReadOnlyList<Rect>? words = null)
    {
        var image = new FormatConvertedBitmap(crop, PixelFormats.Bgra32, null, 0);
        var imageBounds = new Rect(0, 0, image.PixelWidth, image.PixelHeight);
        var regions = words is { Count: > 0 } ? words : new[] { bounds.IsEmpty ? imageBounds : bounds };
        var candidates = new Dictionary<int, ColorSamples>();
        foreach (var region in regions)
        {
            var word = Rect.Intersect(region, imageBounds);
            if (!word.IsEmpty && word.Width > 0 && word.Height > 0) SampleWordInk(image, word, background, candidates);
        }
        if (candidates.Count == 0) return background.R + background.G + background.B > 380 ? Colors.Black : Colors.White;

        // A colour needs some repeated pixels before a stray high-contrast artifact can win.
        int minimumSupport = Math.Clamp(candidates.Values.Max(sample => sample.Count) / 8, 1, 8);
        return candidates.Values.Where(sample => sample.Count >= minimumSupport).MaxBy(sample => sample.Weight)!.Ink;
    }

    private static void SampleWordInk(BitmapSource image, Rect word, Color background, Dictionary<int, ColorSamples> candidates)
    {
        int left = (int)Math.Floor(word.Left), top = (int)Math.Floor(word.Top);
        int right = (int)Math.Ceiling(word.Right), bottom = (int)Math.Ceiling(word.Bottom);
        int padding = Math.Clamp((bottom - top) / 8, 2, 5);
        int sampleLeft = Math.Max(0, left - padding), sampleRight = Math.Min(image.PixelWidth, right + padding);
        int sampleTop = Math.Max(0, top - padding), sampleBottom = Math.Min(image.PixelHeight, bottom + padding);
        var row = new byte[(sampleRight - sampleLeft) * 4];
        void ReadRow(int y) => image.CopyPixels(new Int32Rect(sampleLeft, y, sampleRight - sampleLeft, 1), row, row.Length, 0);
        Color ReadPixel(int x)
        {
            int i = (x - sampleLeft) * 4;
            return Color.FromArgb(row[i + 3], row[i + 2], row[i + 1], row[i]);
        }

        // Text often sits on a coloured cell or badge inside the larger selection.
        var surround = new Dictionary<int, ColorSamples>();
        int edgeStep = Math.Max(1, Math.Max(right - left, bottom - top) / 512);
        for (int y = sampleTop; y < sampleBottom; y++)
        {
            bool outside = y < top || y >= bottom;
            if (!outside && (y - top) % edgeStep != 0) continue;
            ReadRow(y);
            if (outside)
            {
                for (int x = sampleLeft; x < sampleRight; x += edgeStep) AddColor(surround, ReadPixel(x), 1);
            }
            else
            {
                for (int x = sampleLeft; x < left; x++) AddColor(surround, ReadPixel(x), 1);
                for (int x = right; x < sampleRight; x++) AddColor(surround, ReadPixel(x), 1);
            }
        }
        var frequent = surround.Values.OrderByDescending(sample => sample.Count).Take(3).ToArray();
        var localBackgrounds = frequent.Length == 0 ? new[] { background } : frequent
            .Where(sample => sample.Count * 4 >= frequent[0].Count).Select(sample => sample.Mean).ToArray();

        int step = Math.Max(1, (int)Math.Ceiling(Math.Sqrt((right - left) * (double)(bottom - top) / 200_000)));
        for (int y = top; y < bottom; y += step)
        {
            ReadRow(y);
            for (int x = left; x < right; x += step)
            {
                var pixel = ReadPixel(x);
                if (pixel.A == 0) continue;
                double contrast = double.MaxValue;
                foreach (var local in localBackgrounds) contrast = Math.Min(contrast, DistanceSquared(pixel, local));
                // Weight the cores of the strokes above the partially blended antialiased edges.
                if (contrast >= 100) AddColor(candidates, pixel, contrast);
            }
        }
    }

    private static void AddColor(Dictionary<int, ColorSamples> histogram, Color pixel, double weight)
    {
        int key = (pixel.A >> 4) << 12 | (pixel.R >> 4) << 8 | (pixel.G >> 4) << 4 | pixel.B >> 4;
        if (!histogram.TryGetValue(key, out var sample)) histogram[key] = sample = new ColorSamples();
        sample.Add(pixel, weight);
    }

    private sealed class ColorSamples
    {
        private double _alpha, _red, _green, _blue;
        private byte _peakAlpha;
        public int Count { get; private set; }
        public double Weight { get; private set; }
        public Color Mean => Color.FromArgb(Channel(_alpha), Channel(_red), Channel(_green), Channel(_blue));
        public Color Ink => Color.FromArgb(_peakAlpha, Channel(_red), Channel(_green), Channel(_blue));

        public void Add(Color color, double weight)
        {
            Count++;
            Weight += weight;
            _peakAlpha = Math.Max(_peakAlpha, color.A);
            _alpha += color.A * weight;
            _red += color.R * weight;
            _green += color.G * weight;
            _blue += color.B * weight;
        }

        private byte Channel(double total) => (byte)Math.Round(total / Weight);
    }
    internal static FormattedText Measure(string text, string family, double size, bool bold, bool italic)
        => Measure(text, family, size, TextWeights.Resolve(bold, null), italic);

    internal static FormattedText Measure(string text, string family, double size, int weight, bool italic)
        => Measure(text, new Typeface(new FontFamily(family), italic ? FontStyles.Italic : FontStyles.Normal,
            FontWeight.FromOpenTypeWeight(weight), FontStretches.Normal), size);

    internal static FormattedText Measure(string text, Typeface typeface, double size)
        => new(string.IsNullOrEmpty(text) ? " " : text, L.Culture, FlowDirection.LeftToRight,
            typeface, Math.Clamp(size, 6, 600), Brushes.White, 1);
    public static Annotation TextAnnotation(string text, string referenceText, Rect inkBounds, string family, double size, bool bold, bool italic, Color ink)
        => TextAnnotation(text, referenceText, inkBounds, family, size, TextWeights.Resolve(bold, null), italic, ink);

    internal static Annotation TextAnnotation(string text, string referenceText, Rect inkBounds, string family, double size, int weight, bool italic, Color ink)
    {
        var geometry = Measure(referenceText, family, size, weight, italic).BuildGeometry(new Point()); Rect bounds = geometry.Bounds;
        if (bounds.IsEmpty) bounds = new Rect(0, 0, 1, size);
        return new Annotation { Tool = EditorTool.Text, Text = text, FontFamily = family, FontSize = size, Bold = weight == TextWeights.Bold,
            FontWeightOverride = TextWeights.Override(weight), Italic = italic, Color = ink.ToString(), Fill = "#00000000",
            X = inkBounds.X - bounds.X, Y = inkBounds.Y - bounds.Y };
    }
    public static PrototypeChange Change(PrototypeInput input, Color background, Annotation? localText)
    {
        var patch = BackgroundPatch(input.Area.Width, input.Area.Height, background);
        var text = localText?.Clone(); if (text != null) { text.Id = Guid.NewGuid(); text.Move(input.DocumentOrigin.X + input.Area.X, input.DocumentOrigin.Y + input.Area.Y); }
        return new(input.DocumentArea, patch, text);
    }
    internal static BitmapSource BackgroundPatch(int width, int height, Color color)
        => ImageOperations.Render(width, height, dc => dc.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, width, height)));
    public static BitmapSource Preview(PrototypeInput input, Color background, Annotation? localText)
        => PreviewSurface(input, background, localText).RenderBitmap();
    internal static DrawingImage PreviewDrawing(PrototypeInput input, Color background, Annotation? localText)
        => PreviewSurface(input, background, localText).PrototypeDrawing(new Int32Rect(0, 0, input.Image.PixelWidth, input.Image.PixelHeight));
    private static DrawingSurface PreviewSurface(PrototypeInput input, Color background, Annotation? localText)
    {
        var surface = new DrawingSurface(); surface.SetDocument(input.Image);
        surface.ApplyPrototypeChange(Change(input with { DocumentOrigin = new Point() }, background, localText));
        return surface;
    }
}
