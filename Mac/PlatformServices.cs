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
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void RegionResult(int x, int y, int width, int height);
    [DllImport(Library)] private static extern void ss_sample_color(SampleResult callback);
    [DllImport(Library)] private static extern void ss_select_region(RegionResult callback);
    [DllImport(Library)] private static extern int ss_region_available(int x, int y, int width, int height);
    [DllImport(Library)] private static extern IntPtr ss_language();
    [DllImport(Library)] internal static extern int ss_reduce_motion();
    [DllImport(Library)] internal static extern int ss_reduce_transparency();
    [DllImport(Library)] private static extern LoginItemStatus ss_login_item_status();
    [DllImport(Library)] private static extern IntPtr ss_set_login_item(int enabled);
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
    internal enum LoginItemStatus { NotRegistered, Enabled, RequiresApproval, NotFound }
    internal static LoginItemStatus LoginStatus() => StartupCheck.Active ? LoginItemStatus.NotRegistered : ss_login_item_status();
    internal static string? SetLoginItem(bool enabled) => ReadString(ss_set_login_item(enabled ? 1 : 0));
    internal static async Task<string?> SampleColor()
    {
        var source = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        SampleResult callback = (r, g, b, a) => source.TrySetResult(r < 0 ? null : $"#{a:X2}{r:X2}{g:X2}{b:X2}");
        ss_sample_color(callback);
        string? result = await source.Task; GC.KeepAlive(callback); return result;
    }
    internal static async Task<ScreenRegion?> SelectRegion()
    {
        var source = new TaskCompletionSource<ScreenRegion?>(TaskCreationOptions.RunContinuationsAsynchronously);
        RegionResult callback = (x, y, width, height) => source.TrySetResult(width >= 2 && height >= 2 ? new(x, y, width, height) : null);
        ss_select_region(callback);
        ScreenRegion? region = await source.Task;
        GC.KeepAlive(callback);
        return region;
    }
    internal static bool RegionAvailable(ScreenRegion region) => ss_region_available(region.X, region.Y, region.Width, region.Height) != 0;
    [StructLayout(LayoutKind.Sequential)]
    private struct Display
    {
        public int X, Y, Width, Height;
    }
    [DllImport(Library)] private static extern int ss_displays(int cursorOnly, [Out] Display[]? displays, int capacity);
    [DllImport(Library)] internal static extern uint ss_foreground_window();

    internal static ScreenRegion[] Displays(bool cursorOnly)
    {
        int flag = cursorOnly ? 1 : 0;
        int count = ss_displays(flag, null, 0);
        if (count <= 0) return [];
        var displays = new Display[count];
        int written = Math.Clamp(ss_displays(flag, displays, count), 0, count);
        return displays.Take(written).Select(display => new ScreenRegion(display.X, display.Y, display.Width, display.Height)).ToArray();
    }

    internal static void Copy(byte[] png, EditorClipboard? selection)
    {
        string? json = selection == null ? null : JsonSerializer.Serialize(selection);
        if (ss_clipboard_write(png, png.Length, json) == 0) throw new IOException("Cannot write the clipboard.");
    }

    internal static EditorClipboard? Selection()
    {
        string? json = ReadString(ss_clipboard_object());
        if (json == null || json.Length > 128_000_000) return null;
        try
        {
            var selection = JsonSerializer.Deserialize<EditorClipboard>(json);
            if (selection?.Items is { Length: > 0 and <= 10000 } items && items.All(item => item?.Mark != null))
                return selection;
            var old = JsonSerializer.Deserialize<EditorClipboard.Item>(json);
            return old?.Mark == null ? null : new EditorClipboard([old], null);
        }
        catch (JsonException) { return null; }
    }
    internal static byte[]? Image()
    {
        if (ss_clipboard_read(out var data, out int length) == 0) return null;
        try { var bytes = new byte[length]; Marshal.Copy(data, bytes, 0, length); return bytes; } finally { ss_free(data); }
    }
}

internal static class PlatformServices
{
    internal sealed record CaptureResult(byte[] Png, ScreenRegion? SelectedRegion);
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
    internal static async Task<CaptureResult?> Capture(string mode, int delay, ScreenRegion? lastRegion, uint windowId = 0)
    {
        var displays = mode switch
        {
            "all" => Native.Displays(false),
            "monitor" => Native.Displays(true),
            _ => []
        };
        if (delay > 0) await Task.Delay(TimeSpan.FromSeconds(delay));

        if (mode == "all" && displays.Length > 1)
        {
            var captured = new List<(ScreenRegion Bounds, byte[] Png)>();
            foreach (var display in displays)
            {
                byte[]? image = await CapturePng(display);
                if (image == null) return null;
                captured.Add((display, image));
            }
            return new(RenderEngine.ComposeDisplays(captured), null);
        }

        if (mode == "last" && (lastRegion == null || !Native.RegionAvailable(lastRegion))) mode = "region";
        ScreenRegion? region = mode switch
        {
            "last" => lastRegion,
            "monitor" => displays.FirstOrDefault(),
            _ => null
        };
        if (mode == "region")
        {
            region = await Native.SelectRegion();
            if (region == null) return null;
            // Let the window server remove the selection overlay before taking the shot.
            await Task.Delay(100);
        }
        if (region != null && !Native.RegionAvailable(region))
            throw new InvalidOperationException(Words.T("The last area is outside the connected displays. Select it again."));

        byte[]? png = await CapturePng(region, mode == "window", windowId);
        return png == null ? null : new(png, mode == "region" ? region : null);
    }

    private static async Task<byte[]?> CapturePng(ScreenRegion? region, bool window = false, uint windowId = 0)
    {
        string path = Path.Combine(Path.GetTempPath(), "screenshots-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            var info = new ProcessStartInfo("/usr/sbin/screencapture") { UseShellExecute = false, RedirectStandardError = true };
            if (region != null)
                info.ArgumentList.Add(FormattableString.Invariant($"-R{region.X},{region.Y},{region.Width},{region.Height}"));
            else if (window && windowId != 0) info.ArgumentList.Add(FormattableString.Invariant($"-l{windowId}"));
            else if (window) { info.ArgumentList.Add("-i"); info.ArgumentList.Add("-w"); }
            else info.ArgumentList.Add("-m");

            foreach (string arg in new[] { "-x", "-t", "png", path }) info.ArgumentList.Add(arg);
            using var process = Process.Start(info) ?? throw new IOException("Cannot start macOS screen capture.");
            string error = await process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (File.Exists(path)) return await File.ReadAllBytesAsync(path);
            if (!string.IsNullOrWhiteSpace(error) && !error.Contains("cancel", StringComparison.OrdinalIgnoreCase))
                throw new IOException(Words.T("Screen capture was not completed. Check Screen & System Audio Recording in System Settings.") + " " + error.Trim());
            return null;
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
    internal static Task<string> Ocr(byte[] png, string language) => RunOcr(png, language, includeBounds: false);

    internal static async Task<RecognizedText> OcrSelection(byte[] png, string language)
    {
        var selection = RenderEngine.PrepareOcrSelection(png);
        string tsv = await RunOcr(selection.Png, language, includeBounds: true);
        return RecognizedText.FromTsv(tsv, selection.ScaleX, selection.ScaleY);
    }

    private static async Task<string> RunOcr(byte[] png, string language, bool includeBounds)
    {
        string engine = Path.Combine(AppContext.BaseDirectory, "tesseract");
        if (!File.Exists(engine)) engine = Path.Combine(OcrDirectory, "tesseract");
        if (!File.Exists(engine)) throw new FileNotFoundException("The bundled macOS OCR engine is missing.", engine);
        if (language.Split('+').Any(s => !Preferences.OcrCodes.Contains(s))) throw new ArgumentException("Unsupported OCR language.");
        string path = Path.Combine(Path.GetTempPath(), "screenshots-ocr-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            await File.WriteAllBytesAsync(path, png);
            var info = new ProcessStartInfo(engine) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (string arg in new[] { path, "stdout", "--tessdata-dir", Path.Combine(OcrDirectory, "tessdata"), "-l", language, "--psm", "6" }) info.ArgumentList.Add(arg);
            if (includeBounds) { info.ArgumentList.Add("-c"); info.ArgumentList.Add("tessedit_create_tsv=1"); }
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
