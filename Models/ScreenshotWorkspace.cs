using System;
using System.Collections.Generic;
using System.Linq;

namespace Screenshots.Models;

public sealed class EditorSessionState
{
    public DocumentSnapshot? Document { get; init; }
    public List<DocumentSnapshot> Undo { get; init; } = new();
    public List<DocumentSnapshot> Redo { get; init; } = new();
    public Guid? SelectedId { get; init; }
    public List<Guid>? SelectedIds { get; init; }
    public SelectionFrameState? SelectionFrame { get; init; }
    public EditorTool Tool { get; init; } = EditorTool.Select;
    public Annotation Style { get; init; } = new() { Thickness = 2, TextOutlineWidth = 1 };
    public Dictionary<EditorTool, double>? ToolThickness { get; init; }
    public DrawingDefaults? ToolSettings { get; init; }
}

public sealed class ScreenshotTab
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Title { get; set; } = L.T("Снимок");
    public EditorSessionState State { get; set; } = null!;
    public bool IsDirty { get; set; } = true;
    public bool Fit { get; set; } = true;
    public double Zoom { get; set; } = 1;
    public System.Windows.Point? ViewCenter { get; set; }
    public string? SavedPath { get; set; }
    public bool IsEmpty => State.Document == null;
}

public sealed class ScreenshotWorkspace
{
    private readonly List<ScreenshotTab> _tabs = new();
    public IReadOnlyList<ScreenshotTab> Tabs => _tabs;
    public ScreenshotTab? Active { get; private set; }
    public ScreenshotTab Add(EditorSessionState state, string title, bool dirty = true, string? savedPath = null)
    {
        var tab = new ScreenshotTab { State = state, Title = title, IsDirty = dirty, SavedPath = savedPath };
        _tabs.Add(tab); Active = tab; return tab;
    }
    public ScreenshotTab AddEmpty() => Add(new EditorSessionState(), L.T("Новая вкладка"), false);
    public bool Activate(Guid id)
    {
        var tab = _tabs.FirstOrDefault(t => t.Id == id);
        if (tab == null) return false;
        Active = tab; return true;
    }
    public void Close(Guid id)
    {
        int index = _tabs.FindIndex(t => t.Id == id);
        if (index < 0) return;
        bool active = _tabs[index] == Active;
        _tabs.RemoveAt(index);
        if (active) Active = _tabs.Count == 0 ? null : _tabs[Math.Min(index, _tabs.Count - 1)];
    }
    internal bool Move(Guid id, int insertionIndex)
    {
        int index = _tabs.FindIndex(tab => tab.Id == id);
        if (index < 0) return false;
        insertionIndex = Math.Clamp(insertionIndex, 0, _tabs.Count);
        if (index < insertionIndex) insertionIndex--;
        if (index == insertionIndex) return false;
        var tab = _tabs[index];
        _tabs.RemoveAt(index);
        _tabs.Insert(insertionIndex, tab);
        return true;
    }
    public void Clear() { _tabs.Clear(); Active = null; }
    public void Restore(IEnumerable<ScreenshotTab> tabs, Guid? activeId)
    {
        var incoming = tabs.ToList();
        if (incoming.Any(t => t.State == null || t.State.Document is { Image: null }) || incoming.Select(t => t.Id).Distinct().Count() != incoming.Count)
            throw new ArgumentException(L.T("Некорректный набор вкладок."));
        _tabs.Clear(); _tabs.AddRange(incoming);
        Active = _tabs.FirstOrDefault(t => t.Id == activeId) ?? _tabs.FirstOrDefault();
    }
}
