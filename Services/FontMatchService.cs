using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Screenshots.Models;

namespace Screenshots.Services;

public static class FontMatchService
{
    public static Task<IReadOnlyList<FontSuggestion>> MatchAsync(System.Windows.Media.Imaging.BitmapSource image, OcrSelection ocr, Color background, Color ink, IEnumerable<string> installed, CancellationToken token)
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
    internal static IReadOnlyList<FontSuggestion> Match(System.Windows.Media.Imaging.BitmapSource image, OcrSelection ocr, Color background, Color ink, IEnumerable<string> installed, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(ocr.Text) || ocr.Bounds.IsEmpty) return Array.Empty<FontSuggestion>();
        var available = installed.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var preferred = new[] { "Segoe UI", "Arial", "Calibri", "Aptos", "Tahoma", "Verdana", "Roboto", "Inter", "Microsoft Sans Serif", "Lucida Sans", "Lucida Sans Unicode", "Trebuchet MS", "Times New Roman", "Georgia", "Consolas", "Courier New", "Cambria", "Segoe UI Variable" };
        var families = preferred.Where(available.Contains).ToList(); if (families.Count < 3) families.AddRange(available.Except(families).Take(6));
        var cropRect = ImageOperations.PixelRect(ocr.Bounds, image); if (cropRect.IsEmpty) return Array.Empty<FontSuggestion>();
        var crop = new System.Windows.Media.Imaging.CroppedBitmap(image, cropRect); double scale = Math.Min(1, Math.Min(512.0 / crop.PixelWidth, 160.0 / crop.PixelHeight));
        int width = Math.Max(1, (int)Math.Round(crop.PixelWidth * scale)), height = Math.Max(1, (int)Math.Round(crop.PixelHeight * scale));
        var source = PrototypeService.Pixels(ImageOperations.Resize(crop, width, height)); var expected = new double[width * height];
        double inkDistance = Math.Max(45, PrototypeService.Distance(background, ink));
        for (int i = 0; i < expected.Length; i++) expected[i] = Math.Clamp(PrototypeService.Distance(Color.FromArgb(source[i * 4 + 3], source[i * 4 + 2], source[i * 4 + 1], source[i * 4]), background) / inkDistance, 0, 1);
        var candidates = new List<FontSuggestion>();
        foreach (string family in families)
        {
            foreach (bool bold in new[] { false, true }) foreach (bool italic in new[] { false, true })
            {
                token.ThrowIfCancellationRequested();
                var reference = PrototypeService.Measure(ocr.Text, family, 64, bold, italic).BuildGeometry(new Point()).Bounds; if (reference.IsEmpty || reference.Height < 1) continue;
                double size = Math.Clamp(64 * ocr.Bounds.Height / reference.Height, 6, 600);
                var geometry = PrototypeService.Measure(ocr.Text, family, size, bold, italic).BuildGeometry(new Point()); var bounds = geometry.Bounds;
                var rendered = ImageOperations.Render(width, height, dc =>
                {
                    dc.DrawRectangle(Brushes.Black, null, new Rect(0, 0, width, height)); dc.PushTransform(new ScaleTransform(scale, scale)); dc.PushTransform(new TranslateTransform(-bounds.X, -bounds.Y)); dc.DrawGeometry(Brushes.White, null, geometry); dc.Pop(); dc.Pop();
                });
                var pixels = PrototypeService.Pixels(rendered); double error = 0;
                for (int i = 0; i < expected.Length; i++) error += Math.Abs(expected[i] - pixels[i * 4] / 255.0);
                error = error / expected.Length + .25 * Math.Abs(Math.Log(Math.Max(1, bounds.Width) / Math.Max(1, ocr.Bounds.Width)));
                candidates.Add(new(family, Math.Round(size, 1), bold, italic, error));
            }
        }
        return candidates.GroupBy(c => c.Family).Select(g => g.MinBy(c => c.Score)!).OrderBy(c => c.Score).Take(3).ToArray();
    }
}
