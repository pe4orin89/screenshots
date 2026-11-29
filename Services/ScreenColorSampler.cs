using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Threading;
using Screenshots.Views;
using Screenshots.Controls;

namespace Screenshots.Services;

internal sealed class DialogSamplingMask : IDisposable
{
    private readonly List<(Window Window, double Opacity, bool HitTest)> _windows = new();
    private readonly List<(DrawingSurface Surface, bool Suppressed)> _surfaces = new();
    private readonly List<(IntPtr Handle, bool Cloaked)> _native = new();
    internal DialogSamplingMask(Window palette)
    {
        try
        {
            foreach (var window in Application.Current.Windows.OfType<MainWindow>())
                if (window.FindName("Surface") is DrawingSurface surface) { _surfaces.Add((surface, surface.SamplingOverlaysSuppressed)); surface.SuppressSamplingOverlays(true); }
            // Hide() would end ShowDialog(). Cloaking leaves every modal loop intact.
            for (Window? window = palette; window != null && window is not MainWindow; window = window.Owner)
            {
                _windows.Add((window, window.Opacity, window.IsHitTestVisible));
                var handle = new WindowInteropHelper(window).Handle;
                if (handle != IntPtr.Zero) { _native.Add((handle, Native.IsAppCloaked(handle))); Native.SetAppCloaked(handle, true); }
                window.SetCurrentValue(UIElement.OpacityProperty, 0.0);
                window.SetCurrentValue(UIElement.IsHitTestVisibleProperty, false);
            }
        }
        catch { Dispose(); throw; }
    }
    public void Dispose()
    {
        for (int i = _native.Count - 1; i >= 0; i--) { try { Native.SetAppCloaked(_native[i].Handle, _native[i].Cloaked); } catch { /* A closing owner may already have destroyed its HWND. */ } }
        _native.Clear();
        for (int i = _windows.Count - 1; i >= 0; i--)
        {
            var state = _windows[i]; state.Window.SetCurrentValue(UIElement.OpacityProperty, state.Opacity);
            state.Window.SetCurrentValue(UIElement.IsHitTestVisibleProperty, state.HitTest);
        }
        _windows.Clear();
        foreach (var state in _surfaces) state.Surface.SuppressSamplingOverlays(state.Suppressed);
        _surfaces.Clear();
    }
}

internal static class ScreenColorSampler
{
    internal static Task<Color?> PickAsync(Window palette) => PickAsync(palette, Native.VirtualDesktop, Native.Capture, overlay => overlay.ShowDialog());
    internal static async Task<Color?> PickAsync(Window palette, Rect desktop, Func<Rect, BitmapSource> capture, Func<ColorSampleOverlay, bool?> show)
    {
        using var mask = new DialogSamplingMask(palette);
        // Let the compositor reveal the editor underneath before taking the frozen sample.
        await palette.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
        await Task.Delay(80);
        Native.DwmFlush();
        var screenshot = capture(desktop);
        Window? owner = palette.Owner; while (owner != null && owner is not MainWindow) owner = owner.Owner;
        var overlay = new ColorSampleOverlay(screenshot, desktop) { Owner = owner };
        try { return show(overlay) == true ? overlay.SampleColor : null; }
        finally { overlay.Close(); }
    }
    internal static Color Sample(BitmapSource image, Rect desktop, Point screenPoint)
    {
        int x = Math.Clamp((int)Math.Floor(screenPoint.X - desktop.X), 0, image.PixelWidth - 1);
        int y = Math.Clamp((int)Math.Floor(screenPoint.Y - desktop.Y), 0, image.PixelHeight - 1);
        var converted = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
        var pixel = new byte[4]; converted.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
        return Color.FromRgb(pixel[2], pixel[1], pixel[0]);
    }
}
