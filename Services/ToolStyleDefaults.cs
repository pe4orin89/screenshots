using System;
using System.Collections.Generic;
using System.Linq;
using Screenshots.Models;

namespace Screenshots.Services;

internal static class ToolStyleDefaults
{
    internal static readonly EditorTool[] StrokeTools = { EditorTool.Arrow, EditorTool.Line, EditorTool.Rectangle, EditorTool.Ellipse, EditorTool.Pen, EditorTool.ProcessBlock, EditorTool.ProcessConnector, EditorTool.Magnify, EditorTool.Spotlight };
    internal static double Thickness(EditorTool tool) => tool == EditorTool.Arrow ? 6 : 2;
    internal static Dictionary<EditorTool, double> Complete(IReadOnlyDictionary<EditorTool, double>? source = null) => StrokeTools.ToDictionary(tool => tool, tool => source != null && source.TryGetValue(tool, out double width) && double.IsFinite(width) ? Math.Clamp(width, 1, 80) : Thickness(tool));
}
