using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed class CaptureOverlay : Window
{
    private readonly OverlayCanvas _canvas;
    private readonly Rect _desktop;
    private readonly bool _windowMode;
    private readonly List<Rect> _windows;
    private Point _start;
    private bool _dragging;
    public Rect? SelectedRegion { get; private set; }

    public CaptureOverlay(BitmapSource screenshot, Rect desktop, bool windowMode = false, string? instruction = null)
    {
        _desktop = desktop;
        _windowMode = windowMode;
        _windows = windowMode ? Native.VisibleWindows() : new();
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Brushes.Black;
        Cursor = Cursors.Cross;
        Width = screenshot.PixelWidth;
        Height = screenshot.PixelHeight;
        _canvas = new OverlayCanvas(screenshot, windowMode, instruction);
        Content = _canvas;
        SourceInitialized += (_, _) => Native.SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), (int)desktop.X, (int)desktop.Y, screenshot.PixelWidth, screenshot.PixelHeight, 0x0040);
        Loaded += (_, _) => { Activate(); Focus(); UpdatePointer(); };
        MouseMove += (_, _) => UpdatePointer();
        MouseLeftButtonDown += (_, _) =>
        {
            if (_windowMode) { Finish(); return; }
            _start = PixelPointer(); _dragging = true; CaptureMouse(); UpdatePointer();
        };
        MouseLeftButtonUp += (_, _) => { if (_dragging) { _dragging = false; ReleaseMouseCapture(); Finish(); } };
        KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) { DialogResult = false; }
            if (args.Key == Key.Enter) Finish();
        };
        MouseRightButtonDown += (_, _) => DialogResult = false;
    }
    private Point PixelPointer()
    {
        Point point = Native.CursorPosition;
        return new Point(Math.Clamp(point.X - _desktop.X, 0, _desktop.Width - 1), Math.Clamp(point.Y - _desktop.Y, 0, _desktop.Height - 1));
    }
    private void UpdatePointer()
    {
        Point pointer = PixelPointer();
        _canvas.Pointer = pointer;
        if (_windowMode)
        {
            Point global = new(pointer.X + _desktop.X, pointer.Y + _desktop.Y);
            Rect target = _windows.FirstOrDefault(r => r.Contains(global));
            _canvas.Selection = target.Width > 0 ? new Rect(target.X - _desktop.X, target.Y - _desktop.Y, target.Width, target.Height) : Rect.Empty;
        }
        else if (_dragging) _canvas.Selection = new Rect(_start, pointer);
        _canvas.InvalidateVisual();
    }
    private void Finish()
    {
        Rect rect = _canvas.Selection;
        if (rect.IsEmpty || rect.Width < 2 || rect.Height < 2) return;
        SelectedRegion = new Rect(Math.Floor(rect.X + _desktop.X), Math.Floor(rect.Y + _desktop.Y), Math.Floor(rect.Width), Math.Floor(rect.Height));
        DialogResult = true;
    }
}

internal sealed class OverlayCanvas : FrameworkElement
{
    private readonly BitmapSource _image;
    private readonly bool _windowMode;
    private readonly string? _instruction;
    public Point Pointer { get; set; }
    public Rect Selection { get; set; } = Rect.Empty;
    public OverlayCanvas(BitmapSource image, bool windowMode, string? instruction = null) { _image = image; _windowMode = windowMode; _instruction = instruction; }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        double sx = ActualWidth / _image.PixelWidth, sy = ActualHeight / _image.PixelHeight;
        dc.DrawImage(_image, new Rect(0, 0, ActualWidth, ActualHeight));
        Rect selected = Selection.IsEmpty ? Rect.Empty : new Rect(Selection.X * sx, Selection.Y * sy, Selection.Width * sx, Selection.Height * sy);
        var full = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight));
        Geometry shade = selected.IsEmpty ? full : new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(selected));
        dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(155, 4, 10, 18)), null, shade);
        var accent = new SolidColorBrush(Color.FromRgb(38, 222, 208));
        if (!selected.IsEmpty)
        {
            dc.DrawRectangle(null, new Pen(accent, 1.5), selected);
            string label = $"{(int)Selection.Width} × {(int)Selection.Height} px";
            var labelText = Text(label, 13, Brushes.White);
            double ly = selected.Y > 30 ? selected.Y - 29 : selected.Bottom + 7;
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(15, 27, 39)), new Pen(accent, 1), new Rect(selected.X, Math.Min(ActualHeight - 28, ly), labelText.Width + 18, 25), 5, 5);
            dc.DrawText(labelText, new Point(selected.X + 9, Math.Min(ActualHeight - 25, ly + 3)));
        }
        double px = Pointer.X * sx, py = Pointer.Y * sy;
        if (!_windowMode)
        {
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 0.7), new Point(px, 0), new Point(px, ActualHeight));
            dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), 0.7), new Point(0, py), new Point(ActualWidth, py));
            int sourceX = Math.Clamp((int)Pointer.X - 10, 0, Math.Max(0, _image.PixelWidth - 21));
            int sourceY = Math.Clamp((int)Pointer.Y - 10, 0, Math.Max(0, _image.PixelHeight - 21));
            var crop = new CroppedBitmap(_image, new Int32Rect(sourceX, sourceY, Math.Min(21, _image.PixelWidth), Math.Min(21, _image.PixelHeight)));
            double left = px + 28, top = py + 28;
            if (left + 148 > ActualWidth) left = Math.Max(4, px - 166);
            if (top + 171 > ActualHeight) top = Math.Max(4, py - 185);
            var mag = new Rect(left, top, 147, 147);
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            dc.DrawRectangle(Brushes.Black, new Pen(accent, 2), new Rect(left - 2, top - 2, 151, 173));
            dc.DrawImage(crop, mag);
            double mx = left + (Pointer.X - sourceX + 0.5) * 147 / crop.PixelWidth;
            double my = top + (Pointer.Y - sourceY + 0.5) * 147 / crop.PixelHeight;
            dc.DrawLine(new Pen(accent, 1), new Point(mx, top), new Point(mx, top + 147));
            dc.DrawLine(new Pen(accent, 1), new Point(left, my), new Point(left + 147, my));
            dc.DrawText(Text($"{(int)Pointer.X}, {(int)Pointer.Y}", 11, Brushes.White), new Point(left + 6, top + 151));
        }
        string hint = _instruction ?? (_windowMode ? L.T("Нажмите на окно  ·  Esc — отмена") : L.T("Выделите область  ·  Enter — захват  ·  Esc — отмена"));
        var text = Text(hint, 14, Brushes.White);
        text.MaxTextWidth = Math.Max(180, Math.Min(850, ActualWidth - 76));
        double hx = Math.Max(10, (ActualWidth - text.Width - 36) / 2);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(15, 27, 39)), new Pen(new SolidColorBrush(Color.FromRgb(46, 70, 88)), 1), new Rect(hx, 24, text.Width + 36, text.Height + 24), 11, 11);
        dc.DrawText(text, new Point(hx + 18, 36));
    }
    private FormattedText Text(string value, double size, Brush brush) => new(value, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
}
