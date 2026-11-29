using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Services;

namespace Screenshots.Views;

internal sealed class ColorSampleOverlay : Window
{
    private readonly Rect _desktop;
    private readonly ColorSampleCanvas _canvas;
    internal Color SampleColor => _canvas.SampleColor;
    internal void MovePointer(Point screenPoint) { _canvas.Pointer = new Point(Math.Clamp(screenPoint.X - _desktop.X, 0, _desktop.Width - 1), Math.Clamp(screenPoint.Y - _desktop.Y, 0, _desktop.Height - 1)); _canvas.InvalidateVisual(); }
    internal ColorSampleOverlay(BitmapSource image, Rect desktop)
    {
        _desktop = desktop; _canvas = new ColorSampleCanvas(image);
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        Topmost = true; Background = Brushes.Black; Cursor = Cursors.Cross;
        Width = image.PixelWidth; Height = image.PixelHeight; Content = _canvas;
        void Position() => Native.SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), (int)desktop.X, (int)desktop.Y, image.PixelWidth, image.PixelHeight, 0x0040);
        SourceInitialized += (_, _) => Position();
        Loaded += (_, _) => { Position(); Activate(); Focus(); MovePointer(Native.CursorPosition); };
        MouseMove += (_, _) => MovePointer(Native.CursorPosition);
        MouseLeftButtonDown += (_, args) => { MovePointer(Native.CursorPosition); DialogResult = true; args.Handled = true; };
        MouseRightButtonDown += (_, args) => { DialogResult = false; args.Handled = true; };
        PreviewKeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) { DialogResult = false; args.Handled = true; }
            else if (args.Key == Key.Enter) { DialogResult = true; args.Handled = true; }
            else if (args.Key is Key.Left or Key.Right or Key.Up or Key.Down)
            {
                int step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? 10 : 1;
                MovePointer(new Point(_desktop.X + _canvas.Pointer.X + (args.Key == Key.Left ? -step : args.Key == Key.Right ? step : 0), _desktop.Y + _canvas.Pointer.Y + (args.Key == Key.Up ? -step : args.Key == Key.Down ? step : 0)));
                args.Handled = true;
            }
        };
    }
}

internal sealed class ColorSampleCanvas : FrameworkElement
{
    private readonly BitmapSource _image;
    internal Point Pointer { get; set; }
    internal Color SampleColor => ScreenColorSampler.Sample(_image, new Rect(0, 0, _image.PixelWidth, _image.PixelHeight), Pointer);
    internal ColorSampleCanvas(BitmapSource image) { _image = new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0); _image.Freeze(); RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); }
    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        dc.DrawImage(_image, new Rect(RenderSize));
        double x = Pointer.X * ActualWidth / _image.PixelWidth, y = Pointer.Y * ActualHeight / _image.PixelHeight;
        var accent = new SolidColorBrush(Color.FromRgb(38, 222, 208));
        dc.DrawLine(new Pen(Brushes.White, .7), new Point(x - 12, y), new Point(x + 12, y));
        dc.DrawLine(new Pen(Brushes.White, .7), new Point(x, y - 12), new Point(x, y + 12));
        int size = Math.Min(21, Math.Min(_image.PixelWidth, _image.PixelHeight));
        int sx = Math.Clamp((int)Pointer.X - size / 2, 0, _image.PixelWidth - size), sy = Math.Clamp((int)Pointer.Y - size / 2, 0, _image.PixelHeight - size);
        var crop = new CroppedBitmap(_image, new Int32Rect(sx, sy, size, size));
        double left = x + 26, top = y + 26, panelWidth = 246, panelHeight = 214;
        if (left + panelWidth > ActualWidth) left = Math.Max(4, x - panelWidth - 26);
        if (top + panelHeight > ActualHeight) top = Math.Max(4, y - panelHeight - 26);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(15, 27, 39)), new Pen(accent, 1), new Rect(left, top, panelWidth, panelHeight), 9, 9);
        var magnifier = new Rect(left + 8, top + 8, 147, 147); dc.DrawImage(crop, magnifier);
        double mx = magnifier.X + (Pointer.X - sx + .5) * 147 / size, my = magnifier.Y + (Pointer.Y - sy + .5) * 147 / size;
        dc.DrawLine(new Pen(accent, 1), new Point(mx, magnifier.Top), new Point(mx, magnifier.Bottom));
        dc.DrawLine(new Pen(accent, 1), new Point(magnifier.Left, my), new Point(magnifier.Right, my));
        dc.DrawRoundedRectangle(new SolidColorBrush(SampleColor), new Pen(Brushes.White, 1), new Rect(left + 169, top + 18, 58, 58), 6, 6);
        DrawText(dc, $"#{SampleColor.R:X2}{SampleColor.G:X2}{SampleColor.B:X2}", 16, new Point(left + 10, top + 163), panelWidth - 20);
        DrawText(dc, L.T("Щелчок — выбрать · Esc — отмена"), 12, new Point(left + 10, top + 188), panelWidth - 20);
    }
    private void DrawText(DrawingContext dc, string text, double size, Point point, double width)
    {
        var formatted = new FormattedText(text, L.Culture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip) { MaxTextWidth = width };
        dc.DrawText(formatted, point);
    }
}
