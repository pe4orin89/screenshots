using System;
using System.Collections.Generic;
using System.Globalization;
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
        => Math.Sqrt(Math.Pow(a.A - b.A, 2) + Math.Pow(a.R * a.A / 255.0 - b.R * b.A / 255.0, 2) + Math.Pow(a.G * a.A / 255.0 - b.G * b.A / 255.0, 2) + Math.Pow(a.B * a.A / 255.0 - b.B * b.A / 255.0, 2));
    public static Color EstimateInk(BitmapSource crop, Rect bounds, Color background)
    {
        var area = ImageOperations.PixelRect(bounds.IsEmpty ? new Rect(0, 0, crop.PixelWidth, crop.PixelHeight) : bounds, crop); var bytes = Pixels(crop); var colors = new List<Color>();
        for (int y = area.Y; y < area.Y + area.Height; y++) for (int x = area.X; x < area.X + area.Width; x++)
        { int i = (y * crop.PixelWidth + x) * 4; var color = Color.FromArgb(255, bytes[i + 2], bytes[i + 1], bytes[i]); if (bytes[i + 3] > 120 && Distance(color, background) > 45) colors.Add(color); }
        if (colors.Count == 0) return background.R + background.G + background.B > 380 ? Colors.Black : Colors.White;
        var group = colors.GroupBy(c => (c.R / 16, c.G / 16, c.B / 16)).OrderByDescending(g => g.Count()).First();
        return Color.FromRgb((byte)group.Average(c => (double)c.R), (byte)group.Average(c => (double)c.G), (byte)group.Average(c => (double)c.B));
    }
    internal static FormattedText Measure(string text, string family, double size, bool bold, bool italic)
        => new(string.IsNullOrEmpty(text) ? " " : text, L.Culture, FlowDirection.LeftToRight, new Typeface(new FontFamily(family), italic ? FontStyles.Italic : FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal), Math.Clamp(size, 6, 600), Brushes.White, 1);
    public static Annotation TextAnnotation(string text, string referenceText, Rect inkBounds, string family, double size, bool bold, bool italic, Color ink)
    {
        var geometry = Measure(referenceText, family, size, bold, italic).BuildGeometry(new Point()); Rect bounds = geometry.Bounds;
        if (bounds.IsEmpty) bounds = new Rect(0, 0, 1, size);
        return new Annotation { Tool = EditorTool.Text, Text = text, FontFamily = family, FontSize = size, Bold = bold, Italic = italic, Color = ink.ToString(), Fill = "#00000000", X = inkBounds.X - bounds.X, Y = inkBounds.Y - bounds.Y };
    }
    public static PrototypeChange Change(PrototypeInput input, Color background, Annotation? localText)
    {
        var patch = ImageOperations.Render(input.Area.Width, input.Area.Height, dc => dc.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, input.Area.Width, input.Area.Height)));
        var text = localText?.Clone(); if (text != null) { text.Id = Guid.NewGuid(); text.Move(input.DocumentOrigin.X + input.Area.X, input.DocumentOrigin.Y + input.Area.Y); }
        return new(input.DocumentArea, patch, text);
    }
    public static BitmapSource Preview(PrototypeInput input, Color background, Annotation? localText)
    {
        var surface = new DrawingSurface(); surface.SetDocument(input.Image);
        var patch = ImageOperations.Render(input.Area.Width, input.Area.Height, dc => dc.DrawRectangle(new SolidColorBrush(background), null, new Rect(0, 0, input.Area.Width, input.Area.Height)));
        var text = localText?.Clone(); if (text != null) text.Move(input.Area.X, input.Area.Y);
        surface.ApplyPrototypeChange(new(new Rect(input.Area.X, input.Area.Y, input.Area.Width, input.Area.Height), patch, text)); return surface.RenderBitmap();
    }
}
