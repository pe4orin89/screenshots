using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using Screenshots.Models;

namespace Screenshots.Services;

public static class OcrService
{
    public static readonly string[] SupportedLanguages = { "rus", "eng", "spa", "fra", "deu" };
    public static string[] NormalizeLanguages(IEnumerable<string>? languages)
    {
        var requested = languages?.ToHashSet(StringComparer.OrdinalIgnoreCase); var result = SupportedLanguages.Where(id => requested?.Contains(id) == true).ToArray(); return result.Length > 0 ? result : SupportedLanguages.ToArray();
    }
    public static string LanguageArgument => string.Join('+', NormalizeLanguages(App.Settings.OcrLanguages));
    public static string EnginePath => Path.Combine(AppContext.BaseDirectory, "ocr", "tesseract.exe");
    public static string LanguageDirectory => Path.Combine(AppContext.BaseDirectory, "ocr", "tessdata");
    public static void ValidatePackage()
    {
        foreach (string file in new[] { EnginePath }.Concat(SupportedLanguages.Select(id => Path.Combine(LanguageDirectory, id + ".traineddata"))))
            if (!File.Exists(file)) throw new FileNotFoundException(L.T("Не найден компонент встроенного OCR. Распакуйте архив приложения целиком, включая папку ocr."), file);
    }
    internal static ProcessStartInfo StartInfo(int pageSegmentation = 3, bool tsv = false, string? languageArgument = null)
    {
        ValidatePackage();
        // Use relative model paths plus binary stdin/stdout: no ANSI conversion of user paths.
        var start = new ProcessStartInfo(EnginePath) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(EnginePath)!, RedirectStandardInput = true, RedirectStandardError = true, RedirectStandardOutput = true, StandardErrorEncoding = Encoding.UTF8, StandardOutputEncoding = Encoding.UTF8 };
        foreach (string argument in new[] { "stdin", "stdout", "--tessdata-dir", "tessdata", "-l", languageArgument ?? LanguageArgument, "--oem", "1", "--psm", pageSegmentation.ToString(CultureInfo.InvariantCulture) }) start.ArgumentList.Add(argument);
        if (tsv) foreach (string argument in new[] { "-c", "tessedit_create_tsv=1", "-c", "tessedit_create_txt=0" }) start.ArgumentList.Add(argument);
        start.Environment["TESSDATA_PREFIX"] = "tessdata";
        start.Environment["PATH"] = Environment.GetFolderPath(Environment.SpecialFolder.System);
        start.Environment["OMP_THREAD_LIMIT"] = Math.Clamp(Environment.ProcessorCount, 1, 4).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return start;
    }
    public static async Task<string> RecognizeAsync(BitmapSource image, string cacheDirectory)
    {
        ValidatePackage();
        if (image.PixelWidth > 2200) image = ImageOperations.Resize(image, 2200, Math.Max(1, (int)(image.PixelHeight * 2200.0 / image.PixelWidth)));
        var text = new StringBuilder();
        for (int top = 0; top < image.PixelHeight; top += 2200)
        {
            var cropped = new CroppedBitmap(image, new Int32Rect(0, top, image.PixelWidth, Math.Min(2200, image.PixelHeight - top)));
            using var process = Process.Start(StartInfo()) ?? throw new InvalidOperationException(L.T("Не удалось запустить локальное OCR."));
            Task<string> error = process.StandardError.ReadToEndAsync(), stdout = process.StandardOutput.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            try
            {
                await process.StandardInput.BaseStream.WriteAsync(AnnotationAssets.Encode(cropped), timeout.Token).ConfigureAwait(false);
                process.StandardInput.Close();
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { process.Kill(true); throw new InvalidOperationException(L.T("Локальное OCR не ответило за 45 секунд.")); }
            string errors = await error.ConfigureAwait(false); string result = await stdout.ConfigureAwait(false);
            if (process.ExitCode != 0) throw new InvalidOperationException(L.T("Встроенное OCR не смогло распознать изображение.\n") + errors.Trim());
            text.AppendLine(result);
        }
        return text.Length == 0 || string.IsNullOrWhiteSpace(text.ToString()) ? L.T("Текст не найден.") : text.ToString().Trim();
    }
    public static string? FindTesseract()
        => File.Exists(EnginePath) ? EnginePath : null;
    public static Task<OcrSelection> RecognizeSelectionAsync(BitmapSource image, CancellationToken cancellationToken)
        => RecognizeSelectionAsync(image, cancellationToken, null);

    internal static async Task<string?> RecognizeLatinIdentifierAlternativeAsync(BitmapSource image, OcrSelection original, CancellationToken cancellationToken)
    {
        string text = original.Text;
        var languages = NormalizeLanguages(App.Settings.OcrLanguages);
        if (languages[0] != "rus" || !languages.Contains("eng") || text.Length > 32 ||
            !text.Any(c => c is >= '\u0400' and <= '\u052f') || !text.Any(char.IsAsciiDigit) ||
            !text.All(c => char.IsLetter(c) || char.IsAsciiDigit(c) || c is '-' or '_' or '.' or '/')) return null;

        // A short code can have similar OCR scores in both alphabets. Keep its digits and separators fixed.
        string englishFirst = string.Join('+', languages.OrderBy(id => id != "eng"));
        OcrSelection alternative;
        try { alternative = await RecognizeSelectionAsync(image, cancellationToken, englishFirst).ConfigureAwait(false); }
        catch (Exception error) when (error is IOException or InvalidOperationException or Win32Exception) { return null; }
        if (alternative.Text == text || alternative.Text.Length != text.Length || alternative.Confidence + 12 < original.Confidence)
            return null;

        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsLetter(text[i]) ? !char.IsAsciiLetter(alternative.Text[i]) : alternative.Text[i] != text[i]) return null;
        }
        return alternative.Text;
    }

    private static async Task<OcrSelection> RecognizeSelectionAsync(BitmapSource image, CancellationToken cancellationToken, string? languageArgument)
    {
        double scale = Math.Min(3, Math.Min(2400.0 / image.PixelWidth, 1200.0 / image.PixelHeight));
        var enlarged = ImageOperations.Resize(image, Math.Max(1, (int)Math.Round(image.PixelWidth * scale)), Math.Max(1, (int)Math.Round(image.PixelHeight * scale))); enlarged.Freeze();
        using var process = Process.Start(StartInfo(6, true, languageArgument)) ?? throw new InvalidOperationException(L.T("Не удалось запустить локальное OCR."));
        Task<string> stderr = process.StandardError.ReadToEndAsync(), stdout = process.StandardOutput.ReadToEndAsync();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken); timeout.CancelAfter(TimeSpan.FromSeconds(45));
        try
        {
            await process.StandardInput.BaseStream.WriteAsync(AnnotationAssets.Encode(enlarged), timeout.Token).ConfigureAwait(false); process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(true);
            cancellationToken.ThrowIfCancellationRequested(); throw new InvalidOperationException(L.T("Локальное OCR не ответило за 45 секунд."));
        }
        string result = await stdout.ConfigureAwait(false), error = await stderr.ConfigureAwait(false);
        if (process.ExitCode != 0) throw new InvalidOperationException(L.T("Встроенное OCR не смогло распознать изображение.\n") + error.Trim());
        return ParseSelection(result, scale);
    }
    internal static OcrSelection ParseSelection(string tsv, double scale)
    {
        var lines = new List<(string Key, List<string> Words)>(); Rect bounds = Rect.Empty; double confidence = 0; int count = 0;
        var wordBounds = new List<Rect>();
        foreach (string row in tsv.Split('\n'))
        {
            var fields = row.TrimEnd('\r').Split('\t'); if (fields.Length < 12 || fields[0] != "5" || string.IsNullOrWhiteSpace(fields[11])) continue;
            bool Number(int i, out double value) => double.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
            if (!Number(6, out double x) || !Number(7, out double y) || !Number(8, out double w) || !Number(9, out double h) || !Number(10, out double score) || w <= 0 || h <= 0) continue;
            string key = string.Join(":", fields.Skip(1).Take(4)); var line = lines.LastOrDefault();
            if (line.Key != key) { line = (key, new()); lines.Add(line); }
            var word = new Rect(x / scale, y / scale, w / scale, h / scale);
            line.Words.Add(fields[11]); wordBounds.Add(word); bounds.Union(word); confidence += Math.Max(0, score); count++;
        }
        return new(string.Join("\n", lines.Select(line => string.Join(" ", line.Words))), bounds, count == 0 ? 0 : confidence / count)
        { WordBounds = wordBounds };
    }
}
