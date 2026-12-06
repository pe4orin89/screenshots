using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Screenshots.Services;

namespace Screenshots;

public partial class MainWindow
{
    private const string TabDragFormat = "Screenshots.Tab";
    private sealed record TabDrag(MainWindow Source, Guid Id);

    private void TrackTabDrag(Button button, Guid id)
    {
        Point? start = null;
        button.PreviewMouseLeftButtonDown += (_, e) =>
        {
            start = e.GetPosition(this);
        };
        button.PreviewMouseLeftButtonUp += (_, _) => start = null;
        button.LostMouseCapture += (_, _) => start = null;
        button.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || start is not Point origin) return;
            var delta = e.GetPosition(this) - origin;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
                Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            start = null;
            button.ReleaseMouseCapture();
            e.Handled = true;
            BeginTabDrag(button, id);
        };
    }

    private void BeginTabDrag(Button button, Guid id)
    {
        bool cancelled = false;
        void Continue(object sender, QueryContinueDragEventArgs args) => cancelled |= args.EscapePressed;
        button.QueryContinueDrag += Continue;
        try
        {
            var data = new DataObject(TabDragFormat, new TabDrag(this, id), false);
            if (DragDrop.DoDragDrop(button, data, DragDropEffects.Move) != DragDropEffects.None || cancelled) return;
            var pointer = PointFromScreen(Native.CursorPosition);
            var stripBottom = TabsStrip.TranslatePoint(new Point(0, TabsStrip.ActualHeight), this).Y;
            if (!new Rect(RenderSize).Contains(pointer) || pointer.Y > stripBottom + 28)
                Dispatcher.InvokeAsync(() => DetachTab(id), DispatcherPriority.ContextIdle);
        }
        finally { button.QueryContinueDrag -= Continue; }
    }

    private TabDrag? GetTabDrag(DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(TabDragFormat, false)) return null;
        return e.Data.GetData(TabDragFormat, false) is TabDrag drag && drag.Source._windowSession == _windowSession ? drag : null;
    }

    private void TabsDragOver(object sender, DragEventArgs e)
    {
        if (GetTabDrag(e) == null) return;
        var position = e.GetPosition(TabsScroll);
        if (position.X < 20) TabsScroll.LineLeft();
        else if (position.X > TabsScroll.ActualWidth - 20) TabsScroll.LineRight();
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }

    private void TabsDrop(object sender, DragEventArgs e)
    {
        if (GetTabDrag(e) is not { } drag) return;
        double dropX = e.GetPosition(TabsPanel).X;
        int index = TabsPanel.Children.OfType<Border>().TakeWhile(tab =>
            dropX >= tab.TranslatePoint(new Point(tab.ActualWidth / 2, 0), TabsPanel).X).Count();
        if (drag.Source == this)
        {
            if (_workspace.Move(drag.Id, index)) { RenderTabs(); QueueWorkspaceSave(); }
        }
        else if (_windowSession.Move(drag.Source, this, new[] { drag.Id }, index))
            Dispatcher.InvokeAsync(FocusActiveTabWindow, DispatcherPriority.ContextIdle);
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
    }
}
