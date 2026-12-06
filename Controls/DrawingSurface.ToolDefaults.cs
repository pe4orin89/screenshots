using System;
using System.Collections.Generic;
using System.Linq;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Controls;

public sealed partial class DrawingSurface
{
    private EditorTool _tool = EditorTool.Select;
    private DrawingDefaults _drawingDefaults = DrawingDefaults.Create();
    public event Action? DrawingDefaultsChanged;
    public EditorTool Tool
    {
        get => _tool;
        set
        {
            if (_tool == value) return;
            if (IsGestureActive) CancelGesture();
            StoreCurrentDefaults(); _tool = value; LoadCurrentDefaults();
        }
    }
    public bool SharedToolColors => _drawingDefaults.SharedColors;
    private double ThicknessFor(EditorTool tool) => _drawingDefaults.For(tool).Thickness;
    private void LoadCurrentDefaults()
    {
        CurrentStyle = new Annotation { Tool = _tool };
        _drawingDefaults.For(_tool).Apply(CurrentStyle);
    }
    private void StoreCurrentDefaults()
    {
        var appearance = ToolAppearance.From(CurrentStyle);
        if (_drawingDefaults.SharedColors)
        {
            var independent = _drawingDefaults.For(_tool, false);
            appearance.Color = independent.Color; appearance.Fill = independent.Fill; appearance.ConnectorColor = independent.ConnectorColor;
        }
        _drawingDefaults.Tools[_tool] = appearance;
    }
    private void CommitCurrentDefaults(string oldColor, string oldFill, string? oldConnector)
    {
        if (_drawingDefaults.SharedColors)
        {
            if (CurrentStyle.Color != oldColor)
            {
                if (_tool == EditorTool.ProcessConnector) _drawingDefaults.CommonConnectorColor = CurrentStyle.Color;
                else _drawingDefaults.CommonColor = CurrentStyle.Color;
            }
            if (CurrentStyle.Fill != oldFill) _drawingDefaults.CommonFill = CurrentStyle.Fill;
            if (CurrentStyle.ConnectorColor != oldConnector) _drawingDefaults.CommonConnectorColor = CurrentStyle.ConnectorColor;
        }
        StoreCurrentDefaults(); LoadCurrentDefaults();
        NotifyDrawingDefaultsChanged();
    }
    private void NotifyDrawingDefaultsChanged()
    {
        if (_propertyDefaultsBefore == null) DrawingDefaultsChanged?.Invoke();
        else _propertyDefaultsChanged = true;
        SelectionChanged?.Invoke();
    }
    internal DrawingDefaults ExportDrawingDefaults() { StoreCurrentDefaults(); return _drawingDefaults.Clone(); }
    internal void ImportDrawingDefaults(DrawingDefaults settings)
    {
        _drawingDefaults = settings.Clone(); LoadCurrentDefaults(); DrawingDefaultsChanged?.Invoke(); SelectionChanged?.Invoke();
    }
    internal void SetSharedToolColors(bool enabled)
    {
        if (_drawingDefaults.SharedColors == enabled) return;
        StoreCurrentDefaults();
        if (enabled)
        {
            _drawingDefaults.CommonColor = CurrentStyle.Color; _drawingDefaults.CommonFill = CurrentStyle.Fill;
            _drawingDefaults.CommonConnectorColor = CurrentStyle.ConnectorColor ?? _drawingDefaults.For(EditorTool.ProcessConnector, false).Color;
        }
        _drawingDefaults.SharedColors = enabled; LoadCurrentDefaults(); NotifyDrawingDefaultsChanged();
    }
    internal Annotation AppearanceFor(EditorTool tool)
    {
        StoreCurrentDefaults(); var appearance = new Annotation { Tool = tool }; _drawingDefaults.For(tool).Apply(appearance); return appearance;
    }
    internal void RememberSelectedAppearance()
    {
        if (SelectionCount != 1 || Selected is not { } selected) return;
        var appearance = ToolAppearance.From(selected, true); _drawingDefaults.Tools[selected.Tool] = appearance;
        if (_drawingDefaults.SharedColors)
        { _drawingDefaults.CommonColor = appearance.Color; _drawingDefaults.CommonFill = appearance.Fill; _drawingDefaults.CommonConnectorColor = appearance.ConnectorColor; }
        LoadCurrentDefaults(); DrawingDefaultsChanged?.Invoke(); SelectionChanged?.Invoke();
    }
    internal Dictionary<EditorTool, double> CaptureToolThickness()
    {
        StoreCurrentDefaults(); var widths = ToolStyleDefaults.StrokeTools.ToDictionary(t => t, t => _drawingDefaults.For(t).Thickness);
        foreach (var selected in SelectedObjects) if (widths.ContainsKey(selected.Tool)) widths[selected.Tool] = Math.Clamp(selected.Thickness * AnnotationTransforms.Scale(selected), 1, 80);
        return widths;
    }
    internal SavedTextStyle CaptureStyleSet(string name)
    {
        var defaults = ExportDrawingDefaults();
        var style = TextStyleService.Draft(name, CurrentStyle, ToolStyleDefaults.StrokeTools.ToDictionary(t => t, t => defaults.For(t).Thickness));
        style.ToolSettings = defaults; return style;
    }
    internal void ApplySavedStyle(SavedTextStyle style)
    {
        if (SelectionCount == 0) { ApplyStyleDefaults(style); return; }
        UpdateSelected(a =>
        {
            TextStyleService.Apply(style, a);
            if (a.Tool == EditorTool.ProcessBlock)
                foreach (var edge in _objects.Where(e => e.Tool == EditorTool.ProcessConnector && e.SourceBlockId == a.Id))
                { edge.Color = a.ConnectorColor ?? TextStyleService.SettingsFor(style).For(EditorTool.ProcessConnector).Color; edge.ConnectorColor = edge.Color; }
        });
    }
    internal Annotation CaptureStyleAppearance() => (Selected ?? CurrentStyle).Clone();
    internal void ApplyStyleDefaults(SavedTextStyle style) => ImportDrawingDefaults(TextStyleService.SettingsFor(style));
    public void SetStrokeThickness(double value)
    {
        if (!double.IsFinite(value)) return;
        value = Math.Clamp(value, 1, 80);
        UpdateSelected(a => a.Thickness = value / AnnotationTransforms.Scale(a));
    }
    private void RestoreToolThickness(EditorSessionState session)
    {
        _drawingDefaults = session.ToolSettings?.Clone() ?? DrawingDefaults.Create(session.Style, session.ToolThickness);
        _tool = session.Tool; LoadCurrentDefaults();
    }
}
