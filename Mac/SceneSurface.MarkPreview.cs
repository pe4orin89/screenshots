using Avalonia.Threading;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public sealed partial class SceneSurface
{
    private sealed record MarkPreview(Mark Draft, Mark? Original, Mark? Underlay);
    private MarkPreview? markPreview;
    private string? canvasColourPreview;
    private bool previewRepaintQueued;

    internal void PreviewMark(Document document, Mark draft, Mark? original, Mark? underlay = null)
    {
        if (Document != document || original != null && !document.Objects.Contains(original)) return;
        markPreview = new(draft, original, underlay);
        QueuePreviewRepaint();
    }

    internal void ClearMarkPreview(Mark draft)
    {
        if (markPreview?.Draft != draft) return;
        markPreview = null;
        QueuePreviewRepaint();
    }

    internal void PreviewCanvasColour(Document document, string? colour)
    {
        if (Document != document) return;
        string? preview = colour == document.CanvasColor ? null : colour ?? "#00000000";
        if (canvasColourPreview == preview) return;
        canvasColourPreview = preview;
        QueuePreviewRepaint();
    }

    internal void ClearCanvasColourPreview(Document document) => PreviewCanvasColour(document, document.CanvasColor);

    private string? DisplayedCanvasColour => canvasColourPreview ?? Document.CanvasColor;

    private void QueuePreviewRepaint()
    {
        if (previewRepaintQueued) return;
        previewRepaintQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            previewRepaintQueued = false;
            DrawBitmap();
            InvalidateVisual();
        }, DispatcherPriority.Render);
    }

    private Document GetRenderDocument()
    {
        var objects = Document.Objects;
        if (markPreview is { Original: not null } preview && objects.IndexOf(preview.Original) is int index && index >= 0)
        {
            objects = objects.ToList();
            objects[index] = preview.Draft;
            if (preview.Draft is { Tool: Tool.ProcessBlock, ConnectorColor: string colour } &&
                colour != preview.Original.ConnectorColor)
            {
                for (int i = 0; i < objects.Count; i++)
                {
                    if (objects[i].SourceBlockId != preview.Original.Id) continue;
                    var edge = objects[i].Clone();
                    edge.Color = colour;
                    objects[i] = edge;
                }
            }
        }
        else if (markPreview is { Original: null } added)
        {
            objects = objects.ToList();
            if (added.Underlay != null) objects.Add(added.Underlay);
            if (added.Draft.Text.Length > 0) objects.Add(added.Draft);
        }
        var image = Document.ImagePng;
        if (screenshotDraft != null)
        {
            if (ScreenshotLayer is Mark layer)
                objects = objects.Select(mark => mark == layer ? screenshotDraft : mark).ToList();
            else
            {
                objects = objects.Prepend(screenshotDraft).ToList();
                image = null;
            }
        }
        if (canvasColourPreview == null && ReferenceEquals(objects, Document.Objects)) return Document;
        return new Document
        {
            Width = Document.Width, Height = Document.Height, CanvasColor = DisplayedCanvasColour,
            ImagePng = image, Objects = objects
        };
    }

    private Mark? DisplayedSelection => markPreview is { Original: not null } preview && preview.Original == Document.Selected
        ? preview.Draft
        : Document.Selected;
}
