using Avalonia;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private readonly MainWindow mainEditor;
    private readonly List<MainWindow> detachedEditors = new();
    private MainWindow? lastActiveEditor;
    private bool capturing;
    private bool IsMainEditor => mainEditor == this;
    private IEnumerable<MainWindow> Editors => mainEditor.detachedEditors.Prepend(mainEditor);

    private void DetachTab(Document document, PixelPoint? drop = null)
    {
        if (!documents.Contains(document)) return;
        scene.FinishText(true);
        var editor = new MainWindow(mainEditor);
        if (drop is PixelPoint point && (Screens.ScreenFromPoint(point) ?? Screens.ScreenFromWindow(this)) is { } screen)
        {
            var area = screen.WorkingArea;
            double scale = screen.Scaling;
            editor.Width = Math.Max(editor.MinWidth, Math.Min(Width, area.Width / scale));
            editor.Height = Math.Max(editor.MinHeight, Math.Min(Height, area.Height / scale));
            int maxX = Math.Max(area.X, area.Right - (int)Math.Ceiling(editor.Width * scale));
            int maxY = Math.Max(area.Y, area.Bottom - (int)Math.Ceiling(editor.Height * scale));
            editor.Position = new PixelPoint(Math.Clamp(point.X - (int)(180 * scale), area.X, maxX),
                Math.Clamp(point.Y - (int)(50 * scale), area.Y, maxY));
        }
        editor.AddDocument(document);
        editor.Show();
        mainEditor.detachedEditors.Add(editor);
        CloseTab(document);
        if (drop != null) editor.Activate();
        mainEditor.SaveSession();
    }

    private void ReturnTab(Document document)
    {
        if (IsMainEditor || !documents.Contains(document)) return;
        scene.FinishText(true);
        CloseTab(document);
        mainEditor.AddDocument(document);
        mainEditor.RestoreEditor();
        mainEditor.SaveSession();
        if (documents.Count == 0) Close();
    }

    private void RejoinMainWindow()
    {
        if (!mainEditor.detachedEditors.Remove(this)) return;
        if (mainEditor.lastActiveEditor == this) mainEditor.lastActiveEditor = mainEditor;
        saveTimer.Stop();
        if (mainEditor.exiting || documents.Count == 0) return;
        scene.FinishText(true);
        var returned = Active;
        mainEditor.documents.AddRange(documents);
        documents.Clear();
        mainEditor.RestoreEditor();
        mainEditor.Switch(returned);
        mainEditor.Fit();
        mainEditor.SaveSession();
    }

    private void ApplyEditorAppearance()
    {
        foreach (var editor in Editors)
        {
            editor.Topmost = preferences.AlwaysOnTop;
            editor.ApplyTheme();
        }
    }

    private void CaptureInActiveEditor(int index)
    {
        var target = mainEditor.lastActiveEditor;
        (target?.IsVisible == true ? target : mainEditor).CaptureWithShortcut(index);
    }
}
