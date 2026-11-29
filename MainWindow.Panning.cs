using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Screenshots;

public partial class MainWindow
{
    private bool _spaceHeld, _panning;
    private Point _panStart, _panOffsets;
    private MouseButton _panButton;
    private void InitializeCanvasInput()
    {
        CanvasScroll.PreviewMouseDown += CanvasPointerDown;
        CanvasScroll.PreviewMouseMove += CanvasPointerMove;
        CanvasScroll.PreviewMouseUp += CanvasPointerUp;
        CanvasScroll.LostMouseCapture += (_, _) => { if (_panning && !CanvasScroll.IsMouseCaptured) EndPanning(); };
        PreviewKeyUp += (_, e) => { if (e.Key == Key.Space) { _spaceHeld = false; UpdatePanCursor(); } };
        Deactivated += (_, _) => { _spaceHeld = false; EndPanning(); Surface.CancelGesture(); };
    }
    private static bool InsideControl<T>(DependencyObject? source) where T : DependencyObject
    {
        for (var item = source; item != null; item = item is Visual ? VisualTreeHelper.GetParent(item) : LogicalTreeHelper.GetParent(item)) if (item is T) return true;
        return false;
    }
    private bool HandleSpacePan(KeyEventArgs e)
    {
        if (e.Key != Key.Space || Surface.Image == null || Surface.IsGestureActive || InsideControl<TextBoxBase>(e.OriginalSource as DependencyObject) || InsideControl<ComboBox>(e.OriginalSource as DependencyObject) || InsideControl<ButtonBase>(e.OriginalSource as DependencyObject)) return false;
        if (!CanvasScroll.IsMouseOver && !Surface.IsKeyboardFocusWithin) return false;
        _spaceHeld = true; UpdatePanCursor(); e.Handled = true; return true;
    }
    private void CanvasPointerDown(object sender, MouseButtonEventArgs e)
    {
        if (Surface.Image == null || InsideControl<ScrollBar>(e.OriginalSource as DependencyObject) || InsideControl<TextBoxBase>(e.OriginalSource as DependencyObject) || InsideControl<ButtonBase>(e.OriginalSource as DependencyObject) || InsideControl<ComboBox>(e.OriginalSource as DependencyObject)) return;
        if (e.ChangedButton == MouseButton.Middle || e.ChangedButton == MouseButton.Left && _spaceHeld)
        {
            Surface.CancelGesture(); Surface.Focus(); _fit = false;
            _panStart = e.GetPosition(ImageViewport.Viewport); _panOffsets = ImageViewport.Offset; _panButton = e.ChangedButton;
            _panning = CanvasScroll.CaptureMouse(); UpdatePanCursor(); e.Handled = true; return;
        }
        if (e.ChangedButton == MouseButton.Left && Surface.BeginPointerInteraction(e.GetPosition(Surface), Keyboard.Modifiers, e.ClickCount)) e.Handled = true;
    }
    private void CanvasPointerMove(object sender, MouseEventArgs e)
    {
        if (!_panning) { if (!Surface.IsGestureActive) CanvasStage.Cursor = Surface.SelectionCursorAt(e.GetPosition(Surface)); return; }
        Vector movement = e.GetPosition(ImageViewport.Viewport) - _panStart;
        ImageViewport.PanTo(_panOffsets.X - movement.X, _panOffsets.Y - movement.Y);
        RememberViewport(); e.Handled = true;
    }
    private void CanvasPointerUp(object sender, MouseButtonEventArgs e)
    { if (_panning && e.ChangedButton == _panButton) { EndPanning(); e.Handled = true; } }
    private void EndPanning()
    {
        bool captured = _panning; _panning = false; if (captured) CanvasScroll.ReleaseMouseCapture(); UpdatePanCursor();
    }
    private void UpdatePanCursor()
    { CanvasScroll.ForceCursor = _spaceHeld || _panning; CanvasScroll.Cursor = _spaceHeld || _panning ? Cursors.Hand : null; }
}
