using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media.Imaging;
using Screenshots.Models;

namespace Screenshots.Services;

public sealed class WorkspaceRestoreResult
{
    public List<ScreenshotTab> Tabs { get; init; } = new();
    public Guid? ActiveId { get; init; }
    public List<string> Warnings { get; init; } = new();
}

public sealed class WorkspaceStore
{
    private sealed class SavedWorkspace
    {
        public int Version { get; set; } = 1;
        public Guid? ActiveId { get; set; }
        public List<SavedTab> Tabs { get; set; } = new();
    }
    private sealed class SavedTab
    {
        public Guid Id { get; set; }
        public string Title { get; set; } = L.T("Снимок");
        public string ImageFile { get; set; } = "";
        public bool IsEmpty { get; set; }
        public string? CanvasColor { get; set; }
        public List<Annotation> Objects { get; set; } = new();
        public Annotation Style { get; set; } = new();
        public Dictionary<EditorTool, double>? ToolThickness { get; set; }
        public DrawingDefaults? ToolSettings { get; set; }
        public EditorTool Tool { get; set; }
        public Guid? SelectedId { get; set; }
        public List<Guid>? SelectedIds { get; set; }
        public SelectionFrameState? SelectionFrame { get; set; }
        public bool IsDirty { get; set; }
        public bool Fit { get; set; } = true;
        public double Zoom { get; set; } = 1;
        public System.Windows.Point? ViewCenter { get; set; }
        public string? SavedPath { get; set; }
    }
    private readonly string _root;
    private string Manifest => Path.Combine(_root, "tabs.json");
    private string Backup => Path.Combine(_root, "tabs.json.bak");
    private readonly Action<Exception> _log;
    private readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    private readonly Dictionary<Guid, (BitmapSource Image, string File)> _images = new();
    private bool _preserveUnreferencedImages;
    public bool HasState => File.Exists(Manifest) || File.Exists(Backup);
    public WorkspaceStore(string directory, Action<Exception> log)
    {
        _root = Path.GetFullPath(directory); _log = log; Directory.CreateDirectory(_root);
    }
    private SavedWorkspace Read(string file)
    {
        var result = JsonSerializer.Deserialize<SavedWorkspace>(File.ReadAllText(file), _json) ?? throw new InvalidDataException(L.T("Пустой файл вкладок."));
        if (result.Version != 1 || result.Tabs == null) throw new InvalidDataException(L.T("Неизвестный формат вкладок."));
        return result;
    }
    public WorkspaceRestoreResult Load()
    {
        if (!HasState) return new();
        var warnings = new List<string>(); SavedWorkspace saved;
        try { saved = Read(Manifest); }
        catch (Exception ex)
        {
            _log(ex); saved = Read(Backup); _preserveUnreferencedImages = true;
            warnings.Add(L.T("Вкладки восстановлены из резервной копии."));
        }
        var tabs = new List<ScreenshotTab>(); var ids = new HashSet<Guid>();
        foreach (var entry in saved.Tabs)
        {
            try
            {
                if (entry == null || entry.Id == Guid.Empty || !ids.Add(entry.Id)) throw new InvalidDataException(L.T("Некорректная запись вкладки."));
                if (entry.IsEmpty)
                {
                    tabs.Add(new ScreenshotTab { Id = entry.Id, Title = entry.Title, IsDirty = false, State = new EditorSessionState { Style = entry.Style ?? new(), Tool = entry.Tool, ToolThickness = entry.ToolThickness, ToolSettings = entry.ToolSettings } });
                    continue;
                }
                if (!Regex.IsMatch(entry.ImageFile, @"^tab-[0-9a-fA-F]{32}-[0-9a-fA-F]{32}\.png$")) throw new InvalidDataException(L.T("Некорректная запись вкладки."));
                BitmapSource image = Storage.LoadImage(Path.Combine(_root, entry.ImageFile));
                ImageOperations.ValidateSize(image.PixelWidth, image.PixelHeight);
                _images[entry.Id] = (image, entry.ImageFile);
                tabs.Add(new ScreenshotTab
                {
                    Id = entry.Id, Title = entry.Title, IsDirty = entry.IsDirty, Fit = entry.Fit,
                    Zoom = double.IsFinite(entry.Zoom) ? Math.Clamp(entry.Zoom, 0.05, 8) : 1, SavedPath = entry.SavedPath, ViewCenter = entry.ViewCenter,
                    State = new EditorSessionState
                    {
                        Document = new DocumentSnapshot { Image = image, Objects = AnnotationAssets.Restore(entry.Objects ?? new(), name => File.ReadAllBytes(Path.Combine(_root, name))), CanvasColor = entry.CanvasColor },
                        Style = entry.Style ?? new(), Tool = entry.Tool, ToolThickness = entry.ToolThickness, ToolSettings = entry.ToolSettings, SelectedId = entry.SelectedId, SelectedIds = entry.SelectedIds, SelectionFrame = entry.SelectionFrame
                    }
                });
            }
            catch (Exception ex)
            {
                _log(ex); _preserveUnreferencedImages = true;
                warnings.Add(entry == null ? L.T("Некорректная запись вкладки.") :
                    L.T("Не удалось открыть вкладку «") + entry.Title + L.T("». Её файлы сохранены."));
            }
        }
        return new WorkspaceRestoreResult { Tabs = tabs, ActiveId = saved.ActiveId, Warnings = warnings };
    }
    public void Save(IReadOnlyList<ScreenshotTab> tabs, Guid? activeId)
    {
        var saved = new SavedWorkspace { ActiveId = activeId };
        foreach (var tab in tabs)
        {
            var document = tab.State.Document;
            if (document == null)
            {
                saved.Tabs.Add(new SavedTab { Id = tab.Id, Title = tab.Title, IsEmpty = true, Style = tab.State.Style.Clone(), Tool = tab.State.Tool, ToolThickness = tab.State.ToolThickness, ToolSettings = tab.State.ToolSettings });
                continue;
            }
            var image = document.Image;
            if (!_images.TryGetValue(tab.Id, out var stored) || !ReferenceEquals(stored.Image, image) || !File.Exists(Path.Combine(_root, stored.File)))
            {
                string name = $"tab-{tab.Id:N}-{Guid.NewGuid():N}.png";
                Storage.SaveImage(image, Path.Combine(_root, name));
                stored = (image, name); _images[tab.Id] = stored;
            }
            saved.Tabs.Add(new SavedTab
            {
                Id = tab.Id, Title = tab.Title, ImageFile = stored.File, IsDirty = tab.IsDirty, Fit = tab.Fit, Zoom = tab.Zoom, SavedPath = tab.SavedPath, ViewCenter = tab.ViewCenter, CanvasColor = document.CanvasColor,
                Objects = AnnotationAssets.Prepare(document.Objects, (name, bytes) => AnnotationAssets.WriteFile(_root, name, bytes)), Style = tab.State.Style.Clone(), Tool = tab.State.Tool, ToolThickness = tab.State.ToolThickness, ToolSettings = tab.State.ToolSettings, SelectedId = tab.State.SelectedId, SelectedIds = tab.State.SelectedIds, SelectionFrame = tab.State.SelectionFrame
            });
        }
        SavedWorkspace? previous = null;
        if (File.Exists(Manifest))
        {
            try { previous = Read(Manifest); } catch (Exception ex) { _log(ex); }
        }
        string temporary = Manifest + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(saved, _json));
        if (previous != null) File.Copy(Manifest, Backup, true);
        File.Move(temporary, Manifest, true);
        if (!_preserveUnreferencedImages)
        {
            // Keep images referenced by the current manifest and its recovery copy.
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void KeepFiles(SavedWorkspace state)
            {
                foreach (var tab in state.Tabs.OfType<SavedTab>())
                {
                    keep.Add(tab.ImageFile);
                    if (tab.Objects == null) continue;
                    foreach (var obj in tab.Objects.OfType<Annotation>())
                        if (AnnotationAssets.ValidName(obj.ImageAsset)) keep.Add(obj.ImageAsset!);
                }
            }
            KeepFiles(saved);
            if (previous != null) KeepFiles(previous);
            else if (File.Exists(Backup)) { try { KeepFiles(Read(Backup)); } catch (Exception ex) { _log(ex); } }
            foreach (string file in Directory.EnumerateFiles(_root, "*.png").Where(p => Path.GetFileName(p).StartsWith("tab-", StringComparison.Ordinal) || AnnotationAssets.ValidName(Path.GetFileName(p))))
            {
                if (!keep.Contains(Path.GetFileName(file))) { try { File.Delete(file); } catch (IOException ex) { _log(ex); } }
            }
        }
        foreach (Guid id in _images.Keys.Where(id => tabs.All(t => t.Id != id)).ToList()) _images.Remove(id);
    }
}
