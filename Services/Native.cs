using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Point = System.Windows.Point;
using Rect = System.Windows.Rect;

namespace Screenshots.Services;

public static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] public struct NativeRect { public int Left, Top, Right, Bottom; }
    private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetPhysicalCursorPos(out NativePoint point);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out NativeRect value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr window, int id);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr window, IntPtr insertAfter, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
    [DllImport("user32.dll")] private static extern IntPtr FindWindow(string? className, string title);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr window, string name, IntPtr value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    public static Point CursorPosition { get { GetPhysicalCursorPos(out var point); return new Point(point.X, point.Y); } }
    // DWMWA_CLOAK hides the native frame too, without ending WPF's modal loop.
    // https://learn.microsoft.com/windows/win32/api/dwmapi/ne-dwmapi-dwmwindowattribute
    internal static bool IsAppCloaked(IntPtr window) => DwmGetWindowAttribute(window, 14, out int flags, sizeof(int)) == 0 && (flags & 1) != 0;
    internal static void SetAppCloaked(IntPtr window, bool value) { int enabled = value ? 1 : 0; Marshal.ThrowExceptionForHR(DwmSetWindowAttribute(window, 13, ref enabled, sizeof(int))); }
    public static Rect VirtualDesktop { get { var b = System.Windows.Forms.SystemInformation.VirtualScreen; return new Rect(b.X, b.Y, b.Width, b.Height); } }
    public static Rect WindowBounds(IntPtr window)
    {
        if (window == IntPtr.Zero || IsIconic(window)) return Rect.Empty;
        NativeRect rect;
        if (DwmGetWindowAttribute(window, 9, out rect, Marshal.SizeOf<NativeRect>()) != 0 && !GetWindowRect(window, out rect)) return Rect.Empty;
        var result = new Rect(rect.Left, rect.Top, Math.Max(0, rect.Right - rect.Left), Math.Max(0, rect.Bottom - rect.Top));
        result.Intersect(VirtualDesktop);
        return result;
    }
    public static List<Rect> VisibleWindows()
    {
        var windows = new List<Rect>();
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint processId);
            if (processId != Environment.ProcessId && IsWindowVisible(window) && !IsIconic(window))
            {
                var bounds = WindowBounds(window);
                if (!bounds.IsEmpty && bounds.Width > 20 && bounds.Height > 20) windows.Add(bounds);
            }
            return true;
        }, IntPtr.Zero);
        return windows;
    }
    public static BitmapSource Capture(Rect rectangle)
    {
        rectangle.Intersect(VirtualDesktop);
        if (rectangle.IsEmpty || rectangle.Width < 1 || rectangle.Height < 1) throw new InvalidOperationException(L.T("Область захвата находится за пределами подключённых мониторов."));
        int width = (int)Math.Floor(rectangle.Width), height = (int)Math.Floor(rectangle.Height);
        if ((long)width * height > 150_000_000) throw new InvalidOperationException(L.T("Область слишком велика."));
        using var bitmap = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var graphics = Graphics.FromImage(bitmap)) graphics.CopyFromScreen((int)rectangle.X, (int)rectangle.Y, 0, 0, new System.Drawing.Size(width, height), CopyPixelOperation.SourceCopy);
        IntPtr handle = bitmap.GetHbitmap();
        try
        {
            var image = Imaging.CreateBitmapSourceFromHBitmap(handle, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally { DeleteObject(handle); }
    }
    public static void RestoreExistingWindow()
    {
        IntPtr window = IntPtr.Zero;
        EnumWindows((candidate, _) =>
        {
            if (GetProp(candidate, "Scrrenshot.EditorWindow") == IntPtr.Zero) return true;
            window = candidate; return false;
        }, IntPtr.Zero);
        // Older releases have no marker and used a fixed caption.
        const string sourceTitle = "Scrrenshot — редактор снимков";
        if (window == IntPtr.Zero) window = FindWindow(null, sourceTitle);
        if (window == IntPtr.Zero) window = FindWindow(null, L.EnglishStrings[sourceTitle]);
        if (window != IntPtr.Zero) { ShowWindow(window, 9); SetForegroundWindow(window); }
    }
    public static void MarkEditorWindow(IntPtr window) => SetProp(window, "Scrrenshot.EditorWindow", new IntPtr(1));
    public static bool SetAlwaysOnTop(IntPtr window, bool enabled) => window != IntPtr.Zero && SetWindowPos(window, new IntPtr(enabled ? -1 : -2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
    public static bool IsAlwaysOnTop(IntPtr window) => window != IntPtr.Zero && (GetWindowLongPtr(window, -20).ToInt64() & 0x00000008) != 0;
    public static void OpenDirectory(string path) => Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
    public static void StyleTitleBar(IntPtr window)
    {
        var background = ThemeService.Color("SurfaceBrush"); var text = ThemeService.Color("TextBrush");
        int dark = ThemeService.IsLight ? 0 : 1, caption = background.R | (background.G << 8) | (background.B << 16), foreground = text.R | (text.G << 8) | (text.B << 16), rounded = 2;
        DwmSetWindowAttribute(window, 20, ref dark, sizeof(int));
        DwmSetWindowAttribute(window, 35, ref caption, sizeof(int));
        DwmSetWindowAttribute(window, 36, ref foreground, sizeof(int));
        DwmSetWindowAttribute(window, 33, ref rounded, sizeof(int));
    }
}
