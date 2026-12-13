using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Screenshots.Controls;
using Screenshots.Models;

namespace Screenshots.Views;

public sealed partial class PrototypeDialog
{
    [Flags]
    private enum ManualEdit { None = 0, Text = 1, Ink = 2, Font = 4 }

    private sealed record Draft(string Text, string Family, string Size, int Weight, bool Italic, FontSuggestion? Match,
        Color Background, Color Ink, bool Outline, Color OutlineColor, string OutlineSize, double OutlineSlider,
        bool Soften, double Softness, ManualEdit Edited);

    private readonly List<Draft> _undo = new(), _redo = new();
    private Button _undoButton = null!, _redoButton = null!;
    private Draft _draft = null!;
    private Draft? _dragStart;
    private FrameworkElement? _typingEditor;
    private long _lastTyping;

    private void AddHistoryButtons(DockPanel footer)
    {
        _undoButton = HistoryButton(false);
        _redoButton = HistoryButton(true);
        var history = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0) };
        history.Children.Add(_undoButton);
        history.Children.Add(_redoButton);
        DockPanel.SetDock(history, Dock.Left);
        footer.Children.Add(history);
    }

    private Button HistoryButton(bool forward)
    {
        var button = new Button
        {
            Name = forward ? "PrototypeRedoButton" : "PrototypeUndoButton",
            Style = (Style)FindResource("IconButton"),
            Content = new ActionIcon { Kind = forward ? "redo" : "undo" },
            ToolTip = L.Key(forward ? "X056" : "X054"),
            Margin = new Thickness(0, 0, 4, 0),
            IsEnabled = false
        };
        AutomationProperties.SetName(button, L.Key(forward ? "X057" : "X055"));
        button.Click += (_, _) => StepHistory(forward);
        return button;
    }

    private void InitializeHistory()
    {
        _draft = ReadDraft(ManualEdit.None);
        foreach (var editor in new FrameworkElement[] { _text, _size, _outlineSize, _family })
            editor.LostKeyboardFocus += (_, _) => _typingEditor = null;

        var familyText = DependencyPropertyDescriptor.FromProperty(ComboBox.TextProperty, typeof(ComboBox));
        void FamilyChanged(object? sender, EventArgs args) =>
            RecordEdit(_family.IsKeyboardFocusWithin && !_family.IsDropDownOpen ? _family : null);
        familyText.AddValueChanged(_family, FamilyChanged);
        Closing += (_, _) => familyText.RemoveValueChanged(_family, FamilyChanged);

        foreach (var slider in new[] { _softness, _outlineSlider })
        {
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) =>
            {
                EndSliderEdit();
                _typingEditor = null;
                _dragStart = _draft;
            }), handledEventsToo: true);
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => EndSliderEdit()), handledEventsToo: true);
        }

        InputBindings.Add(new KeyBinding(ApplicationCommands.Undo, Key.Z, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(ApplicationCommands.Redo, Key.Y, ModifierKeys.Control));
        InputBindings.Add(new KeyBinding(ApplicationCommands.Redo, Key.Z, ModifierKeys.Control | ModifierKeys.Shift));
        CommandManager.AddPreviewCanExecuteHandler(this, (_, args) =>
        {
            if (args.Command == ApplicationCommands.Undo) args.CanExecute = CanUndo;
            else if (args.Command == ApplicationCommands.Redo) args.CanExecute = CanRedo;
            else return;
            args.Handled = true;
        });
        CommandManager.AddPreviewExecutedHandler(this, (_, args) =>
        {
            if (args.Command != ApplicationCommands.Undo && args.Command != ApplicationCommands.Redo) return;
            StepHistory(args.Command == ApplicationCommands.Redo);
            args.Handled = true;
        });
    }

    private Draft ReadDraft(ManualEdit edited) =>
        new(_text.Text, _family.Text, _size.Text, SelectedWeight, _italic.IsChecked == true, _matches.SelectedItem as FontSuggestion,
            _background, _ink, _outline.IsChecked == true, _outlineColor, _outlineSize.Text, _outlineSlider.Value,
            _soften.IsChecked == true, _softness.Value, edited);

    private void EditTextField(TextBox editor) => RecordEdit(editor.IsKeyboardFocusWithin ? editor : null);

    private void RecordEdit(FrameworkElement? typingEditor = null)
    {
        if (_sync || _closed) return;
        if (_replace)
        {
            var before = _draft;
            var after = ReadDraft(before.Edited);
            if (before != after)
            {
                var edited = before.Edited;
                if (before.Text != after.Text) edited |= ManualEdit.Text;
                if (before.Ink != after.Ink) edited |= ManualEdit.Ink;
                if (before.Family != after.Family || before.Size != after.Size || before.Weight != after.Weight ||
                    before.Italic != after.Italic || before.Match != after.Match)
                    edited |= ManualEdit.Font;
                if (_dragStart == null)
                {
                    long now = Environment.TickCount64;
                    if (typingEditor == null || typingEditor != _typingEditor || now - _lastTyping > 750)
                        RememberDraft(before);
                    _typingEditor = typingEditor;
                    _lastTyping = now;
                }
                _draft = after with { Edited = edited };
                UpdateHistoryButtons();
            }
        }
        Refresh();
    }

    private void RememberDraft(Draft before)
    {
        _undo.Add(before);
        if (_undo.Count > 60) _undo.RemoveAt(0);
        _redo.Clear();
    }

    private bool HasSliderEdit => _dragStart is { } start && start != _draft;
    private bool CanUndo => _undo.Count > 0 || HasSliderEdit;
    private bool CanRedo => _redo.Count > 0 && !HasSliderEdit;

    private void EndSliderEdit()
    {
        if (HasSliderEdit) RememberDraft(_dragStart!);
        _dragStart = null;
        UpdateHistoryButtons();
    }

    private void UpdateHistoryButtons()
    {
        _undoButton.IsEnabled = CanUndo;
        _redoButton.IsEnabled = CanRedo;
    }

    private void StepHistory(bool forward)
    {
        EndSliderEdit();
        _typingEditor = null;
        var source = forward ? _redo : _undo;
        if (source.Count == 0) return;
        var destination = forward ? _undo : _redo;
        var next = source[^1];
        source.RemoveAt(source.Count - 1);
        destination.Add(_draft);
        RestoreDraft(next);
    }

    private void RestoreDraft(Draft draft)
    {
        _sync = true;
        try
        {
            _matches.SelectedItem = draft.Match;
            _family.Text = draft.Family;
            _size.Text = draft.Size;
            _weight.SelectedValue = draft.Weight;
            _italic.IsChecked = draft.Italic;
            _text.Text = draft.Text;
            _background = draft.Background;
            _ink = draft.Ink;
            _outline.IsChecked = draft.Outline;
            _outlineColor = draft.OutlineColor;
            _outlineSize.Text = draft.OutlineSize;
            _outlineSlider.Value = draft.OutlineSlider;
            _soften.IsChecked = draft.Soften;
            _softness.Value = draft.Softness;
            _draft = draft;
        }
        finally { _sync = false; }
        UpdateHistoryButtons();
        Refresh();
    }

    private void UseDetectedValues(string text, Color ink, FontSuggestion? match)
    {
        // OCR can finish after the user starts editing. Fill the original defaults in each saved draft.
        Draft Populate(Draft draft)
        {
            if ((draft.Edited & ManualEdit.Text) == 0) draft = draft with { Text = text };
            if ((draft.Edited & ManualEdit.Ink) == 0) draft = draft with { Ink = ink };
            if ((draft.Edited & ManualEdit.Font) == 0 && match != null)
                draft = draft with { Match = match, Family = match.Family, Size = match.Size.ToString("0.##", CultureInfo.InvariantCulture),
                    Weight = match.Weight, Italic = match.Italic };
            return draft;
        }

        for (int i = 0; i < _undo.Count; i++) _undo[i] = Populate(_undo[i]);
        for (int i = 0; i < _redo.Count; i++) _redo[i] = Populate(_redo[i]);
        if (_dragStart != null) _dragStart = Populate(_dragStart);
        RestoreDraft(Populate(_draft));
    }
}
