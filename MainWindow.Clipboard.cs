using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots;

public partial class MainWindow
{
    internal bool TryPasteEditableData(object copied, bool newTab)
    {
        var set = EditorClipboard.ReadObjects(copied);
        if (!newTab && Surface.Image != null) { Surface.PasteObjects(set.Objects, set.Frame); SetTool(EditorTool.Select); SetStatus(L.T("Вставлено объектов: ") + set.Objects.Count); return true; }
        if (set.PreviewPng == null) return false;
        InsertClipboardDocument(AnnotationAssets.Decode(set.PreviewPng), newTab); return true;
    }
}
