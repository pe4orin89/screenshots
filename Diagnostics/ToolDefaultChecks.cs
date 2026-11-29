using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;
using Screenshots.Views;

namespace Screenshots.Diagnostics;

public static class ToolDefaultChecks
{
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
    public static void Run(string root, Action<string, Action> check)
    {
        check("New drawings start with thin 2 px contours, 1 px text outlines and visibly thicker 6 px arrows", () =>
        {
            var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(600, 350));
            foreach (EditorTool tool in new[] { EditorTool.Line, EditorTool.Rectangle, EditorTool.Ellipse, EditorTool.Pen, EditorTool.Magnify, EditorTool.ProcessBlock, EditorTool.ProcessConnector, EditorTool.Arrow, EditorTool.Line })
            { surface.Tool = tool; var annotation = surface.NewObject(tool, new Point(20, 20)); Require(annotation.Thickness == (tool == EditorTool.Arrow ? 6 : 2) && surface.CurrentStyle.Thickness == annotation.Thickness, "Initial width leaked between tools: " + tool); }
            var text = surface.NewObject(EditorTool.Text, new Point()); text.TextOutline = true; Require(DrawingSurface.OutlineWidth(text) == 1, "New text starts with a heavy outline");
        });
        check("Custom widths remain independent across tools, undo, tab restoration and persisted workspaces", () =>
        {
            var surface = new DrawingSurface(); surface.SetDocument(SelfTest.MakeSample(600, 350)); surface.Tool = EditorTool.Arrow; surface.SetStrokeThickness(11); surface.Tool = EditorTool.Rectangle; surface.SetStrokeThickness(3); surface.Tool = EditorTool.Arrow;
            Require(surface.NewObject(EditorTool.Arrow, new Point()).Thickness == 11 && surface.NewObject(EditorTool.Rectangle, new Point()).Thickness == 3 && surface.NewObject(EditorTool.Line, new Point()).Thickness == 2, "Custom tool widths overwrite each other");
            var scaled = new Annotation { Tool = EditorTool.Arrow, X = 20, Y = 20, EndX = 120, EndY = 60, Thickness = 4, Transform = AffineTransform.From(new Matrix(2, 0, 0, 2, 0, 0)) }; surface.Add(scaled); int undo = surface.ExportSession().Undo.Count; surface.SetStrokeThickness(9);
            Require(scaled.Thickness == 4.5 && surface.ExportSession().Undo.Count == undo + 1 && surface.NewObject(EditorTool.Arrow, new Point()).Thickness == 11, "Object thickness changed drawing defaults or ignored its transform/undo");
            surface.Undo(); Require(surface.Selected!.Thickness == 4, "Thickness undo changed the existing object incorrectly");
            var state = surface.ExportSession(); var workspace = new ScreenshotWorkspace(); var tab = workspace.Add(state, "widths"); var store = new Storage(Path.Combine(root, "tool-widths")); store.Workspace.Save(workspace.Tabs, tab.Id); var restored = new DrawingSurface(); restored.RestoreSession(store.Workspace.Load().Tabs.Single().State);
            Require(restored.NewObject(EditorTool.Arrow, new Point()).Thickness == 11 && restored.NewObject(EditorTool.Rectangle, new Point()).Thickness == 3 && restored.NewObject(EditorTool.Line, new Point()).Thickness == 2, "Workspace lost per-tool widths");
            restored.Select(null); restored.Tool = EditorTool.Arrow; restored.SetStrokeThickness(15); Require(state.ToolSettings!.For(EditorTool.Arrow).Thickness == 11, "Restored widths mutate an earlier session snapshot");
        });
    }
}
