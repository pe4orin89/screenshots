using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private Annotation? _editingText;
    private DocumentSnapshot? _textBefore, _pendingTextBefore;
    private InlineTextAdorner? _textAdorner;
    private AdornerLayer? _textLayer;
    private Point? _requestedTextPoint;
    private bool _exporting;
    public bool IsTextEditing => _editingText != null;
    public event Action? TextEditingStarted;
    public event Action<bool>? TextEditingEnded;
    internal void CreateTextAt(Point point)
    {
        FinishInlineText(true); _pendingTextBefore = Snapshot(); _before = null;
        var annotation = NewObject(EditorTool.Text, point); annotation.Text = "";
        _objects.Add(annotation); Selected = annotation; _active = null;
        SelectionChanged?.Invoke(); RequestTextEdit();
    }
    private void RequestTextEdit(Point? point = null) { _requestedTextPoint = point; TextEditRequested?.Invoke(); }
    internal bool BeginInlineText(bool showEditor = true)
    {
        if (_editingText != null && Selected?.Id == _editingText.Id) { _requestedTextPoint = null; return true; }
        Guid? target = Selected?.Id;
        FinishInlineText(true);
        if (target.HasValue) Selected = _objects.FirstOrDefault(a => a.Id == target);
        if (Selected?.Tool is not (EditorTool.Text or EditorTool.ProcessBlock)) return false;
        _textBefore = _pendingTextBefore ?? Snapshot(); _pendingTextBefore = null; _editingText = Selected;
        Point? point = _requestedTextPoint; _requestedTextPoint = null;
        bool newObject = !_textBefore.Objects.Any(a => a.Id == _editingText.Id);
        TextEditingStarted?.Invoke();
        if (showEditor)
        {
            _textLayer = AdornerLayer.GetAdornerLayer(this);
            if (_textLayer == null) { FinishInlineText(true); return false; }
            _textAdorner = new InlineTextAdorner(this, _editingText); _textLayer.Add(_textAdorner);
            var adorner = _textAdorner; var editor = adorner.Editor;
            Dispatcher.InvokeAsync(() =>
            {
                if (!ReferenceEquals(_textAdorner, adorner)) return;
                editor.Focus(); Keyboard.Focus(editor);
                if (newObject && editor.Text.Length > 0) editor.SelectAll();
                else
                {
                    int index = point.HasValue ? editor.GetCharacterIndexFromPoint(TranslatePoint(point.Value, editor), true) : editor.Text.Length;
                    editor.Select(Math.Clamp(index, 0, editor.Text.Length), 0);
                }
            }, DispatcherPriority.Input);
        }
        ResetEffectPass(); InvalidateVisual(); return true;
    }
    internal void UpdateTextDraft(string text)
    {
        if (_editingText == null || _editingText.Text == text) return;
        _editingText.Text = text; InvalidateSelectionFrame(); Changed(); _textAdorner?.Refresh();
    }
    public void FinishInlineText(bool commit)
    {
        var edited = _editingText; var before = _textBefore; if (edited == null || before == null) return;
        ResetEffectPass();
        _editingText = null; _textBefore = null;
        if (_textAdorner != null) _textLayer?.Remove(_textAdorner);
        _textAdorner = null; _textLayer = null;
        bool changed = false;
        if (commit)
        {
            var original = before.Objects.FirstOrDefault(a => a.Id == edited.Id);
            bool empty = edited.Tool == EditorTool.Text && string.IsNullOrWhiteSpace(edited.Text);
            if (empty) { _objects.RemoveAll(a => a.Id == edited.Id); Selected = null; }
            changed = original == null ? !empty : empty || original.Text != edited.Text;
            if (changed) { Remember(before); Changed(); }
            else if (original == null) Restore(before, false);
        }
        else Restore(before, false);
        InvalidateSelectionFrame(); InvalidateVisual(); SelectionChanged?.Invoke(); TextEditingEnded?.Invoke(changed);
    }
    private bool HideEditingText(Annotation annotation) => !_exporting && _editingText?.Id == annotation.Id;
    private sealed class InlineTextAdorner : Adorner
    {
        private readonly DrawingSurface _owner;
        private readonly Annotation _annotation;
        private readonly VisualCollection _visuals;
        private string? _anticipatedText;
        private bool _layoutQueued;
        public TextBox Editor { get; }
        public InlineTextAdorner(DrawingSurface owner, Annotation annotation) : base(owner)
        {
            _owner = owner; _annotation = annotation;
            Editor = new TextBox
            {
                Style = null, Text = annotation.Text, AcceptsReturn = true, AcceptsTab = false,
                FontFamily = new FontFamily(annotation.FontFamily), FontSize = annotation.FontSize,
                FontWeight = annotation.Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = annotation.Italic ? FontStyles.Italic : FontStyles.Normal,
                Foreground = Brush(annotation.Color), CaretBrush = Brush(annotation.Color), Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), Padding = new Thickness(0),
                TextWrapping = annotation.Tool == EditorTool.ProcessBlock && !annotation.AutoFitText ? TextWrapping.Wrap : TextWrapping.NoWrap,
                TextAlignment = annotation.Tool == EditorTool.ProcessBlock ? TextAlignment.Center : TextAlignment.Left,
                VerticalContentAlignment = annotation.Tool == EditorTool.ProcessBlock ? VerticalAlignment.Center : VerticalAlignment.Top,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            var host = new FrameworkElementFactory(typeof(ScrollViewer)); host.Name = "PART_ContentHost";
            Editor.Template = new ControlTemplate(typeof(TextBox)) { VisualTree = host };
            Editor.TextChanged += (_, _) => { if (OwnsSession) _owner.UpdateTextDraft(Editor.Text); };
            Editor.LostKeyboardFocus += (_, _) => { if (OwnsSession && !Editor.IsKeyboardFocusWithin) _owner.FinishInlineText(true); };
            Editor.PreviewKeyDown += (_, args) =>
            {
                if (!OwnsSession) return;
                if (args.Key == Key.Escape) { _owner.FinishInlineText(false); _owner.Focus(); args.Handled = true; }
                else if (args.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { _owner.FinishInlineText(true); _owner.Focus(); args.Handled = true; }
                else if (args.Key == Key.Enter && _annotation.Tool == EditorTool.Text)
                {
                    // Reserve the empty next line before TextBox scrolls its caret into view.
                    _anticipatedText = Editor.Text.Remove(Editor.SelectionStart, Editor.SelectionLength).Insert(Editor.SelectionStart, Environment.NewLine);
                    InvalidateMeasure(); InvalidateArrange(); UpdateLayout(); ResetPlainTextScroll();
                }
            };
            _visuals = new VisualCollection(this) { Editor };
        }
        private bool OwnsSession => ReferenceEquals(_owner._textAdorner, this) && ReferenceEquals(_owner._editingText, _annotation);
        private Rect EditorRect
        {
            get
            {
                if (_annotation.Tool == EditorTool.ProcessBlock)
                {
                    var rect = new Rect(new Point(_annotation.X, _annotation.Y), new Point(_annotation.EndX, _annotation.EndY));
                    if (_annotation.AutoFitText) return ProcessTextFrame(_annotation, rect);
                    return new Rect(rect.X + 12, rect.Y + 8, Math.Max(12, rect.Width - 24), Math.Max(12, rect.Height - 16));
                }
                var measure = _annotation.Clone(); measure.Text = (_anticipatedText ?? Editor.Text).Replace("\r\n", "\n").Replace('\r', '\n');
                if (measure.Text.EndsWith('\n')) measure.Text += " ";
                var text = _owner.FormatText(measure);
                return new Rect(_annotation.X, _annotation.Y, Math.Max(120, text.WidthIncludingTrailingWhitespace + 40), Math.Max(_annotation.FontSize * 1.5, text.Height + 12));
            }
        }
        public void Refresh()
        {
            _anticipatedText = null; InvalidateMeasure(); InvalidateArrange();
            if (_layoutQueued) return; _layoutQueued = true;
            Dispatcher.InvokeAsync(() =>
            {
                _layoutQueued = false; if (!OwnsSession) return;
                UpdateLayout(); ResetPlainTextScroll();
            }, DispatcherPriority.Render);
        }
        private void ResetPlainTextScroll()
        {
            if (_annotation.Tool != EditorTool.Text) return;
            Editor.ScrollToVerticalOffset(0); Editor.ScrollToHorizontalOffset(0);
        }
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _visuals[index];
        protected override Size MeasureOverride(Size constraint)
        {
            Rect rect = EditorRect;
            if (_annotation.Tool == EditorTool.ProcessBlock && _annotation.AutoFitText) Editor.FontSize = FitProcessText(_annotation, rect);
            Editor.Measure(rect.Size);
            return _owner.RenderSize;
        }
        protected override Size ArrangeOverride(Size finalSize)
        {
            Rect rect = EditorRect; var transform = Matrix.Identity; transform.Translate(rect.X, rect.Y); transform.Append(AnnotationTransforms.Full(_annotation));
            Editor.RenderTransform = new MatrixTransform(transform); Editor.Arrange(new Rect(new Point(), rect.Size)); return finalSize;
        }
    }
}
