using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Diagnostics;

public static class TextReentryChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    private static TextBox Editor(DrawingSurface surface) => (TextBox)VisualTreeHelper.GetChild(AdornerLayer.GetAdornerLayer(surface).GetAdorners(surface)!.Single(), 0);
    private static void Layout(FrameworkElement content) { var size = new Size(1100, 720); content.Measure(size); content.Arrange(new Rect(size)); content.UpdateLayout(); }
    private static MainWindow Window()
    {
        var window = new MainWindow(true, true); window.PrepareRenderPreview(SelfTest.MakeSample(1000, 600), EditorTool.Select);
        var surface = (DrawingSurface)window.FindName("Surface"); surface.Add(new Annotation { Tool = EditorTool.Text, Text = "Сохранённая надпись", X = 180, Y = 150, FontSize = 30 }); Layout((FrameworkElement)window.Content); return window;
    }
    public static void Run(string root, Action<string, Action> check)
    {
        check("Reopening a text object does not select and replace its entire existing caption", () =>
        {
            var window = Window(); var surface = (DrawingSurface)window.FindName("Surface");
            try
            {
                string original = surface.Selected!.Text; surface.BeginInlineText(); Layout((FrameworkElement)window.Content);
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                var editor = Editor(surface); Require(editor.Text == original && editor.SelectionLength == 0, "Reopening selected the entire caption, so typing replaces it");
                editor.SelectedText = " дополнение"; surface.FinishInlineText(true);
                Require(surface.Selected!.Text == original + " дополнение", "Reopening discarded existing text instead of appending"); surface.Undo(); Require(surface.Selected!.Text == original, "Text replacement undo lost the original");
            }
            finally { surface.FinishInlineText(false); window.DisposeRenderPreview(); }
        });
        check("Events from a detached text editor cannot erase or finish a later editing session", () =>
        {
            var window = Window(); var surface = (DrawingSurface)window.FindName("Surface");
            try
            {
                string original = surface.Selected!.Text; surface.BeginInlineText(); var old = Editor(surface); surface.FinishInlineText(true); surface.BeginInlineText(); var current = Editor(surface);
                old.Text = "";
                Require(surface.IsTextEditing && surface.Selected!.Text == original && current.Text == original, "A detached editor erased the active text object");
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
                Require(surface.IsTextEditing && ReferenceEquals(Editor(surface), current), "A stale focus callback ended the new editing session");
            }
            finally { surface.FinishInlineText(false); window.DisposeRenderPreview(); }
        });
        check("Repeated edit requests retain the current draft and one atomic undo transaction", () =>
        {
            var window = Window(); var surface = (DrawingSurface)window.FindName("Surface");
            try
            {
                int history = surface.ExportSession().Undo.Count; string original = surface.Selected!.Text;
                surface.BeginInlineText(); var first = Editor(surface); first.Text = original + " draft"; surface.BeginInlineText();
                Require(ReferenceEquals(first, Editor(surface)) && surface.ExportSession().Undo.Count == history, "An edit request replaced the editor and committed unfinished input");
                surface.FinishInlineText(false); Require(surface.Selected!.Text == original && surface.ExportSession().Undo.Count == history, "Esc did not cancel the entire draft");
            }
            finally { surface.FinishInlineText(false); window.DisposeRenderPreview(); }
        });
        check("Reopened text editor stays on the annotation through zoom and repeated selection cycles", () =>
        {
            var window = Window(); var surface = (DrawingSurface)window.FindName("Surface");
            try
            {
                var combo = (ComboBox)window.FindName("ZoomCombo");
                foreach (string scale in new[] { "50%", "100%", "200%" })
                {
                    combo.SelectedItem = combo.Items.OfType<ComboBoxItem>().Single(item => Equals(item.Content, scale)); Layout((FrameworkElement)window.Content);
                    surface.Select(null); surface.Select(surface.Objects.Single(a => a.Tool == EditorTool.Text)); var annotation = surface.Selected!; string original = annotation.Text;
                    surface.BeginInlineText(); Layout((FrameworkElement)window.Content); Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); Layout((FrameworkElement)window.Content);
                    var editor = Editor(surface); Point position = editor.TranslatePoint(new Point(), surface);
                    Require(editor.ActualWidth > 1 && editor.ActualHeight > 1 && (position - new Point(annotation.X, annotation.Y)).Length < 1, "Text editor is hidden or displaced at " + scale + ": " + position);
                    editor.CaretIndex = 3; editor.SelectedText = " + "; surface.FinishInlineText(true); Require(surface.Selected!.Text == original.Insert(3, " + "), "Editing replaced unrelated text at " + scale); surface.Undo();
                    Require(surface.Selected!.Text == original && surface.Objects.Count == 1, "Repeated selection removed a caption");
                }
            }
            finally { surface.FinishInlineText(false); window.DisposeRenderPreview(); }
        });
    }
}
