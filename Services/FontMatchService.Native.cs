using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using Drawing = System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Screenshots.Services;

public static partial class FontMatchService
{
    private static bool CanMatchNative(InkSample sample, string text) =>
        sample.Bounds.Height <= 18 && sample.Bounds.Width <= 512 && !text.Contains('\n') && !sample.Strokes.IsEmpty;

    private static Int32Rect StrokeBounds(byte[] ink, int width, int height)
    {
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if (ink[y * width + x] < 31) continue;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }
        return right < 0 ? Int32Rect.Empty : new Int32Rect(left, top, right - left + 1, bottom - top + 1);
    }

    private sealed class NativeTextRaster : IDisposable
    {
        private readonly InkSample _sample;
        private readonly Drawing.Bitmap _bitmap;
        private readonly Drawing.Graphics _graphics;
        private readonly byte[] _row, _ink, _aligned;

        internal NativeTextRaster(InkSample sample)
        {
            _sample = sample;
            int width = sample.Width + Math.Max(36, sample.Width / 4);
            int height = sample.Height + 32;
            _bitmap = new Drawing.Bitmap(width, height, PixelFormat.Format32bppRgb);
            _graphics = Drawing.Graphics.FromImage(_bitmap);
            _graphics.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            _row = new byte[width * 4];
            _ink = new byte[width * height];
            _aligned = new byte[sample.Width * sample.Height];
        }

        internal (double Size, double Difference)? Match(string text, string familyName, double estimatedSize, bool bold, bool italic,
            CancellationToken token)
        {
            try
            {
                using var family = new Drawing.FontFamily(familyName);
                var style = Drawing.FontStyle.Regular;
                if (bold) style |= Drawing.FontStyle.Bold;
                if (italic) style |= Drawing.FontStyle.Italic;
                if (!family.IsStyleAvailable(style)) return null;
                double nearest = Math.Round(estimatedSize);
                var sizes = new[] { estimatedSize, nearest, nearest - 1, nearest + 1 }
                    .Where(size => size is >= 6 and <= 36).Distinct();
                double best = double.PositiveInfinity, bestSize = estimatedSize;
                foreach (double size in sizes)
                {
                    token.ThrowIfCancellationRequested();
                    using var font = new Drawing.Font(family, (float)size, style, Drawing.GraphicsUnit.Pixel);
                    _graphics.Clear(Drawing.Color.Black);
                    _graphics.DrawString(text, font, Drawing.Brushes.White, 7.25f, 5.5f, Drawing.StringFormat.GenericTypographic);
                    ReadInk();
                    var bounds = StrokeBounds(_ink, _bitmap.Width, _bitmap.Height);
                    if (bounds.IsEmpty || bounds.X == 0 || bounds.Y == 0 ||
                        bounds.X + bounds.Width == _bitmap.Width || bounds.Y + bounds.Height == _bitmap.Height) continue;
                    double widthError = Math.Abs(Math.Log(bounds.Width / (double)_sample.Strokes.Width));
                    double heightError = Math.Abs(Math.Log(bounds.Height / (double)_sample.Strokes.Height));
                    if (widthError + heightError > .5) continue;
                    double score = CompareAtStrokeBounds(bounds) + .16 * widthError + .12 * heightError;
                    if (score < best) { best = score; bestSize = size; }
                }
                return double.IsFinite(best) ? (bestSize, best) : null;
            }
            catch (ArgumentException) { return null; }
        }

        private void ReadInk()
        {
            int width = _bitmap.Width, height = _bitmap.Height;
            var pixels = _bitmap.LockBits(new Drawing.Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try
            {
                for (int y = 0; y < height; y++)
                {
                    Marshal.Copy(pixels.Scan0 + y * pixels.Stride, _row, 0, _row.Length);
                    for (int x = 0; x < width; x++)
                    {
                        int offset = x * 4;
                        _ink[y * width + x] = (byte)((54 * _row[offset + 2] + 183 * _row[offset + 1] + 19 * _row[offset] + 128) >> 8);
                    }
                }
            }
            finally { _bitmap.UnlockBits(pixels); }
        }

        private double CompareAtStrokeBounds(Int32Rect bounds)
        {
            int dx = _sample.Strokes.X - bounds.X, dy = _sample.Strokes.Y - bounds.Y;
            double best = double.PositiveInfinity;
            for (int y = -1; y <= 1; y++)
            for (int x = -1; x <= 1; x++)
            {
                Align(dx + x, dy + y);
                double score = CompareInk(_sample.Pixels, _aligned, _sample.Width, _sample.Height, 1);
                best = Math.Min(best, score + .005 * (Math.Abs(x) + Math.Abs(y)));
            }
            return best;
        }

        private void Align(int dx, int dy)
        {
            Array.Clear(_aligned);
            int x = Math.Max(0, dx), y = Math.Max(0, dy);
            int sourceX = x - dx, sourceY = y - dy;
            int width = Math.Min(_sample.Width - x, _bitmap.Width - sourceX);
            int height = Math.Min(_sample.Height - y, _bitmap.Height - sourceY);
            if (width <= 0) return;
            for (int row = 0; row < height; row++)
                Buffer.BlockCopy(_ink, (sourceY + row) * _bitmap.Width + sourceX, _aligned,
                    (y + row) * _sample.Width + x, width);
        }

        public void Dispose()
        {
            _graphics.Dispose();
            _bitmap.Dispose();
        }
    }
}
