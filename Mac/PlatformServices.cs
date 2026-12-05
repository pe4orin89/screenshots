using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

internal static class Native
{
    private const string Library = "libScreenshotsMac.dylib";
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] internal delegate void Shortcut(int action);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void SampleResult(int red, int green, int blue, int alpha);
    [DllImport(Library)] private static extern void ss_sample_color(SampleResult callback);
    [DllImport(Library)] private static extern IntPtr ss_language();
    [DllImport(Library)] private static extern void ss_free(IntPtr value);
    [DllImport(Library)] internal static extern void ss_error([MarshalAs(UnmanagedType.LPUTF8Str)] string message);
    [DllImport(Library)] private static extern int ss_clipboard_write(byte[] data, int length, [MarshalAs(UnmanagedType.LPUTF8Str)] string? json);
    [DllImport(Library)] private static extern int ss_clipboard_read(out IntPtr data, out int length);
    [DllImport(Library)] private static extern IntPtr ss_clipboard_object();
    [DllImport(Library)] internal static extern void ss_clipboard_text([MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Library)] internal static extern int ss_hotkeys_start(Shortcut callback, byte[] letters, byte[] modifiers);
    [DllImport(Library)] internal static extern void ss_hotkeys_stop();
    private static string? ReadString(IntPtr value) { if (value == IntPtr.Zero) return null; try { return Marshal.PtrToStringUTF8(value); } finally { ss_free(value); } }
    internal static string PreferredLanguage() => OperatingSystem.IsMacOS() ? ReadString(ss_language()) ?? "en" : CultureInfo.CurrentUICulture.Name;
    internal static async Task<string?> SampleColor()
    {
        var source = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        SampleResult callback = (r, g, b, a) => source.TrySetResult(r < 0 ? null : $"#{a:X2}{r:X2}{g:X2}{b:X2}");
        ss_sample_color(callback);
        string? result = await source.Task; GC.KeepAlive(callback); return result;
    }
    internal static void Copy(byte[] png, Mark? mark)
    {
        string? json = mark == null ? null : JsonSerializer.Serialize(new ClipboardObject(mark, mark.ImagePng));
        if (ss_clipboard_write(png, png.Length, json) == 0) throw new IOException("Cannot write the clipboard.");
    }
    private sealed record ClipboardObject(Mark Mark, byte[]? Image);
    internal static Mark? Object()
    {
        string? json = ReadString(ss_clipboard_object()); if (json == null || json.Length > 64_000_000) return null;
        try { var data = JsonSerializer.Deserialize<ClipboardObject>(json); if (data == null) return null; data.Mark.ImagePng = data.Image; return data.Mark; } catch (JsonException) { return null; }
    }
    internal static byte[]? Image()
    {
        if (ss_clipboard_read(out var data, out int length) == 0) return null;
        try { var bytes = new byte[length]; Marshal.Copy(data, bytes, 0, length); return bytes; } finally { ss_free(data); }
    }
}

internal static class PlatformServices
{
    internal static string Profile => StartupCheck.Profile ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Screenshots");
    internal static string SettingsPath => Path.Combine(Profile, "settings.json");
    internal static string OcrDirectory
    {
        get
        {
            string resources = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Resources", "ocr"));
            return Directory.Exists(resources) ? resources : Path.Combine(AppContext.BaseDirectory, "ocr");
        }
    }
    internal static async Task<byte[]?> Capture(string mode, int delay)
    {
        string path = Path.Combine(Path.GetTempPath(), "screenshots-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            if (delay > 0) await Task.Delay(TimeSpan.FromSeconds(delay));
            var info = new ProcessStartInfo("/usr/sbin/screencapture") { UseShellExecute = false, RedirectStandardError = true };
            foreach (string arg in mode == "monitor" ? new[] { "-x", "-m", "-t", "png", path } : mode == "window" ? new[] { "-i", "-w", "-x", "-t", "png", path } : new[] { "-i", "-x", "-t", "png", path }) info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new IOException("Cannot start macOS screen capture.");
            string error = await process.StandardError.ReadToEndAsync(); await process.WaitForExitAsync();
            if (!File.Exists(path))
            {
                if (!string.IsNullOrWhiteSpace(error) && !error.Contains("cancel", StringComparison.OrdinalIgnoreCase)) throw new IOException("Screen capture was not completed. Check System Settings > Privacy & Security > Screen & System Audio Recording. " + error.Trim());
                return null;
            }
            return await File.ReadAllBytesAsync(path);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    internal static async Task<string> Ocr(byte[] png, string language)
    {
        string engine = Path.Combine(AppContext.BaseDirectory, "tesseract");
        if (!File.Exists(engine)) engine = Path.Combine(OcrDirectory, "tesseract");
        if (!File.Exists(engine)) throw new FileNotFoundException("The bundled macOS OCR engine is missing.", engine);
        if (language.Split('+').Any(s => s is not ("eng" or "rus" or "spa" or "fra" or "deu"))) throw new ArgumentException("Unsupported OCR language.");
        string path = Path.Combine(Path.GetTempPath(), "screenshots-ocr-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            await File.WriteAllBytesAsync(path, png);
            var info = new ProcessStartInfo(engine) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string arg in new[] { path, "stdout", "--tessdata-dir", Path.Combine(OcrDirectory, "tessdata"), "-l", language, "--psm", "6" }) info.ArgumentList.Add(arg);
            info.Environment["OMP_THREAD_LIMIT"] = "2";
            using var process = Process.Start(info) ?? throw new IOException("Cannot start OCR.");
            var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            try { await process.WaitForExitAsync(timeout.Token); } catch (OperationCanceledException) { process.Kill(true); throw new TimeoutException("OCR exceeded 60 seconds. Try a smaller selection."); }
            string result = await stdout, error = await stderr;
            if (process.ExitCode != 0) throw new IOException("OCR failed: " + error.Trim());
            return result.Trim();
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
