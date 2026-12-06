using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class SceneSurface
{
    private TextEditSession? editing;
    private TextBox? inline;
    internal bool IsEditing => editing != null;
    internal TextBox? InlineEditor => inline;
    internal Rect InlineBounds => inline?.Bounds ?? default;
    internal bool IsInlineSource(object? source) => inline != null && source is Visual visual && (visual == inline || inline.IsVisualAncestorOf(visual));
    internal void BeginText(Mark mark, bool isNew)
    {
        FinishText(true);
        editing = new TextEditSession(Document, mark, isNew);
        Document.SelectedId = mark.Id;
        var input = inline = new TextBox {
            Text = mark.Text, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap,
            Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(0), Padding = new Thickness(0), MinWidth = 0, MinHeight = 0,
            VerticalContentAlignment = mark.Tool == Tool.ProcessBlock ? VerticalAlignment.Center : VerticalAlignment.Top,
            TextAlignment = mark.Tool == Tool.ProcessBlock ? TextAlignment.Center : TextAlignment.Left
        };
        foreach (string state in new[] { "", "PointerOver", "Focused", "Disabled" }) {
            input.Resources["TextControlBackground" + state] = Brushes.Transparent;
            input.Resources["TextControlBorderBrush" + state] = Brushes.Transparent;
        }
        input.TextChanged += (_, _) => {
            if (editing == null || inline != input) return;
            editing.Mark.Text = input.Text ?? ""; Rebuild(); Changed?.Invoke();
        };
        input.KeyDown += (_, e) => {
            if (e.Key == Key.Escape) { FinishText(false); Focus(); e.Handled = true; }
            else if (e.Key == Key.Enter && (e.KeyModifiers & (KeyModifiers.Meta | KeyModifiers.Control)) != 0) { FinishText(true); Focus(); e.Handled = true; }
        };
        input.LostFocus += (_, _) => { if (inline == input) FinishText(true); };
        Child = input; UpdateInlineAppearance(); Rebuild(); Changed?.Invoke();
        Dispatcher.UIThread.Post(() => {
            if (inline != input) return;
            input.Focus(); input.CaretIndex = input.Text?.Length ?? 0;
            if (isNew && mark.Tool == Tool.ProcessBlock) input.SelectAll();
            else input.SelectionStart = input.SelectionEnd = input.CaretIndex;
        }, DispatcherPriority.Loaded);
    }
    internal void FinishText(bool commit)
    {
        if (editing == null) return;
        var session = editing; var input = inline;
        if (input != null) session.Mark.Text = input.Text ?? "";
        editing = null; inline = null;
        session.Complete(commit);
        if (Child == input) Child = null;
        Rebuild(); Changed?.Invoke();
    }
    private void UpdateInlineAppearance()
    {
        if (inline == null || editing == null) return;
        var mark = editing.Mark;
        double textScale = mark.Transform is Affine transform ? Math.Max(.01, Math.Sqrt(transform.M21 * transform.M21 + transform.M22 * transform.M22)) : 1;
        var (size, lineHeight) = RenderEngine.TextEditorMetrics(mark);
        inline.FontFamily = new FontFamily(mark.FontFamily);
        inline.FontSize = size * Zoom * textScale;
        inline.FontWeight = mark.Bold ? FontWeight.Bold : FontWeight.Normal;
        inline.FontStyle = mark.Italic ? FontStyle.Italic : FontStyle.Normal;
        inline.Foreground = new SolidColorBrush(Avalonia.Media.Color.Parse(mark.Color));
        inline.LineHeight = lineHeight * Zoom * textScale;
    }

    private static Box InlineBlockFrame(Mark mark)
    {
        var box = mark.CanvasBounds();
        return mark.AutoFitText ? RenderEngine.ProcessTextFrame(mark, box) :
            new(box.X + 10, box.Y + 4, Math.Max(1, box.Width - 20), Math.Max(1, box.Height - 8));
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (inline != null && editing != null) {
            var mark = editing.Mark;
            double width = Math.Max(1, (mark.Tool == Tool.ProcessBlock ? InlineBlockFrame(mark).Width : Document.Width - mark.CanvasBounds().X) * Zoom);
            inline.Measure(new Size(width, double.PositiveInfinity));
        }
        return new Size(Document.Width * Zoom, Document.Height * Zoom);
    }
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (inline != null && editing != null) {
            var mark = editing.Mark;
            Rect bounds;
            if (mark.Tool == Tool.ProcessBlock)
            {
                var box = InlineBlockFrame(mark);
                bounds = new Rect(box.X * Zoom, box.Y * Zoom, box.Width * Zoom, box.Height * Zoom);
            }
            else {
                Pt origin = mark.ToCanvas(new(mark.X, mark.Y));
                double width = Math.Min(Math.Max(40 * Zoom, inline.DesiredSize.Width + 3), Math.Max(1, (Document.Width - origin.X) * Zoom));
                bounds = new Rect(origin.X * Zoom, origin.Y * Zoom, width, Math.Max(inline.LineHeight, inline.DesiredSize.Height));
            }
            inline.Arrange(bounds);
        }
        return finalSize;
    }
}
