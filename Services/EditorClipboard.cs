using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;
using Screenshots.Models;

namespace Screenshots.Services;

public sealed class EditorClipboardSelection
{
    public BitmapSource Image { get; init; } = null!;
    public Annotation? Object { get; init; }
    public IReadOnlyList<Annotation>? Objects { get; init; }
    public SelectionFrameState? Frame { get; init; }
    public IReadOnlyList<Annotation> EditableObjects => Objects ?? (Object == null ? Array.Empty<Annotation>() : new[] { Object });
}
public sealed class ClipboardObjectSet
{
    public List<Annotation> Objects { get; init; } = new();
    public SelectionFrameState? Frame { get; init; }
    public byte[]? PreviewPng { get; init; }
}
public sealed class EditorClipboardPackage : IDisposable
{
    public DataObject Data { get; } = new();
    private readonly MemoryStream _png;
    private readonly MemoryStream? _editable;
    internal EditorClipboardPackage(EditorClipboardSelection selection, BitmapSource wholeDocument)
    {
        Data.SetData(DataFormats.Bitmap, wholeDocument); _png = new MemoryStream(AnnotationAssets.Encode(wholeDocument), false); Data.SetData("PNG", _png);
        if (selection.EditableObjects.Count > 0) { _editable = new MemoryStream(Encoding.UTF8.GetBytes(EditorClipboard.SerializeObjects(selection.EditableObjects, selection.Frame, selection.Image)), false); Data.SetData(EditorClipboard.Format, _editable); }
    }
    public void Rewind() { _png.Position = 0; if (_editable != null) _editable.Position = 0; }
    public void Dispose() { _png.Dispose(); _editable?.Dispose(); }
}
public static class EditorClipboard
{
    public const string Format = "Scrrenshot.Annotation.v1";
    private sealed class Entry { public Annotation Object { get; set; } = new(); public byte[]? ImagePng { get; set; } }
    private sealed class Payload
    {
        public int Version { get; set; } = 1;
        public Annotation? Object { get; set; }
        public byte[]? ImagePng { get; set; }
        public List<Entry>? Items { get; set; }
        public SelectionFrameState? Frame { get; set; }
        public byte[]? PreviewPng { get; set; }
    }
    public static EditorClipboardPackage Package(EditorClipboardSelection selection, BitmapSource wholeDocument) => new(selection, wholeDocument);
    public static string Serialize(Annotation annotation) => JsonSerializer.Serialize(new Payload { Object = annotation, ImagePng = annotation.ImagePng });
    public static string SerializeObjects(IReadOnlyList<Annotation> objects, SelectionFrameState? frame, BitmapSource? preview = null) => JsonSerializer.Serialize(new Payload { Version = 2, Items = objects.Select(a => new Entry { Object = a, ImagePng = a.ImagePng }).ToList(), Frame = frame, PreviewPng = preview == null ? null : AnnotationAssets.Encode(preview) });
    private static string Text(object data) => data switch { string text => text, MemoryStream stream => Encoding.UTF8.GetString(stream.ToArray()), byte[] bytes => Encoding.UTF8.GetString(bytes), _ => throw new InvalidDataException(L.T("Неизвестные данные буфера.")) };
    public static Annotation Read(object data) => Deserialize(Text(data));
    public static ClipboardObjectSet ReadObjects(object data) => DeserializeObjects(Text(data));
    public static Annotation Deserialize(string json) => DeserializeObjects(json).Objects[0];
    public static ClipboardObjectSet DeserializeObjects(string json)
    {
        if (json.Length > 120_000_000) throw new InvalidDataException(L.T("Слишком большой объект в буфере."));
        var payload = JsonSerializer.Deserialize<Payload>(json) ?? throw new InvalidDataException(L.T("Пустой объект в буфере."));
        var entries = payload.Version switch { 1 when payload.Object != null => new List<Entry> { new() { Object = payload.Object, ImagePng = payload.ImagePng } }, 2 => payload.Items, _ => null };
        if (entries == null || entries.Count is < 1 or > 10000) throw new InvalidDataException(L.T("Некорректное выделение в буфере."));
        foreach (var entry in entries)
        {
            var a = entry.Object;
            if (a.Tool is EditorTool.Select or EditorTool.Crop or EditorTool.Eyedropper or EditorTool.RemoveStrip or EditorTool.RegionSelect or EditorTool.CanvasResize || !Enum.IsDefined(a.Tool) || a.Transform != null && !a.Transform.IsValid) throw new InvalidDataException(L.T("Неизвестный объект в буфере."));
            a.ImagePng = entry.ImagePng; a.ImageAsset = null;
        }
        return new ClipboardObjectSet { Objects = entries.Select(e => e.Object).ToList(), Frame = payload.Frame?.IsValid == true ? payload.Frame : null, PreviewPng = payload.PreviewPng };
    }
}
