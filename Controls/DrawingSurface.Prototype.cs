using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    public event Action<Rect>? RegionSelected;
    public PrototypeInput PrototypeInput(Rect selection)
    {
        if (Image == null) throw new InvalidOperationException(L.T("Сначала откройте снимок."));
        var area = ImageOperations.PixelRect(selection, Image); if (area.IsEmpty) throw new ArgumentException(L.T("Выделите область изображения."));
        var context = new Rect(area.X, area.Y, area.Width, area.Height); context.Inflate(24, 24); var crop = ImageOperations.PixelRect(context, Image);
        var bitmap = ImageOperations.Render(crop.Width, crop.Height, dc => { dc.PushTransform(new TranslateTransform(-crop.X, -crop.Y)); DrawDocument(dc); dc.Pop(); });
        bitmap.Freeze(); return new(bitmap, new Int32Rect(area.X - crop.X, area.Y - crop.Y, area.Width, area.Height), new Point(crop.X, crop.Y));
    }
    public void ApplyPrototypeChange(PrototypeChange change)
    {
        if (Image == null) return;
        FinishInlineText(true); EndPropertyEdit(); CancelGesture(); Remember();
        var patch = new Annotation { Tool = EditorTool.Image, X = change.Area.X, Y = change.Area.Y, EndX = change.Area.Right, EndY = change.Area.Bottom, ImagePng = AnnotationAssets.Encode(change.Patch), ReplacesUnderlay = true };
        _objects.Add(patch);
        if (change.Text != null) { var text = change.Text.Clone(); text.Id = Guid.NewGuid(); _objects.Add(text); Selected = text; }
        else Selected = patch;
        RegionSelection = Rect.Empty; Changed(); SelectionChanged?.Invoke();
    }
}
