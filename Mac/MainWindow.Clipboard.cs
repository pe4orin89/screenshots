using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class MainWindow
{
    private Task Copy()
    {
        scene.FinishText(true);
        if (documents.Count == 0) return Task.CompletedTask;
        var selection = ClipboardSelection(Active, scene.Region);
        Native.Copy(RenderEngine.Png(Active), selection);
        SetStatus(Words.T("Copied"));
        return Task.CompletedTask;
    }

    private static EditorClipboard? ClipboardSelection(Document document, Box? region)
    {
        if (region is { Width: >= 2, Height: >= 2 } area)
        {
            byte[] png = RenderEngine.Crop(document, area);
            var size = RenderEngine.ImageSize(png);
            var fragment = new Mark
            {
                Tool = Tool.Image, ImagePng = png, X = area.X, Y = area.Y,
                EndX = area.X + size.Width, EndY = area.Y + size.Height
            };
            return EditorClipboard.Create([fragment]);
        }

        Mark[] selected = document.CopySelection();
        if (selected.Length == 0) return null;
        byte[] preview = RenderEngine.SelectionPreview(document, selected);
        return EditorClipboard.Create(selected, preview);
    }

    private Task Paste(bool newTab)
    {
        if (Native.Selection() is { } selection && PasteSelection(selection, newTab)) return Task.CompletedTask;
        if (Native.Image() is byte[] png) AddImage(png, TimedTabTitle("Image"), newTab);
        else SetStatus(Words.T("Clipboard has no image"));
        return Task.CompletedTask;
    }

    private bool PasteSelection(EditorClipboard selection, bool newTab)
    {
        if (newTab)
        {
            byte[]? preview = selection.Preview ?? selection.Items.FirstOrDefault()?.Image;
            if (preview == null) return false;
            AddImage(preview, TimedTabTitle("Image"), true);
            return true;
        }

        var items = selection.Items.Select(item => item.Restore()).ToArray();
        if (items.Length == 0) return false;
        if (items.Any(item => item.Tool == Tool.Image && item.ImagePng == null ||
                item.Transform is Affine affine && !affine.IsValid())) return false;
        foreach (var image in items.Where(item => item.Tool == Tool.Image))
        {
            var (width, height) = RenderEngine.ImageSize(image.ImagePng!);
            Document.ValidateSize(width, height);
        }
        if (documents.Count == 0) NewCanvas();
        if (!Active.PasteSelection(items)) return false;
        scene.Tool = Tool.Select;
        scene.ClearRegion();
        Rebuild();
        return true;
    }
}

internal sealed record EditorClipboard(EditorClipboard.Item[] Items, byte[]? Preview)
{
    internal sealed record Item(Mark Mark, byte[]? Image)
    {
        internal Mark Restore()
        {
            Mark.ImagePng = Image;
            return Mark;
        }
    }

    internal static EditorClipboard Create(Mark[] marks, byte[]? preview = null) =>
        new(marks.Select(mark => new Item(mark, mark.ImagePng)).ToArray(), preview);
}
