using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed partial class StyleEditorDialog
{
    private void RefreshToolPreview(SavedTextStyle draft)
    {
        bool effect = _editingTool is EditorTool.Pixelate or EditorTool.Blur or EditorTool.Magnify or EditorTool.Highlight or EditorTool.Spotlight;
        var background = ImageOperations.Render(600, 140, dc =>
        {
            for (int y = 0; y < 140; y += 12) for (int x = 0; x < 600; x += 12)
                dc.DrawRectangle((x / 12 + y / 12) % 2 == 0 ? Brushes.WhiteSmoke : Brushes.LightGray, null, new Rect(x, y, 12, 12));
            if (effect)
            {
                dc.DrawRectangle(Brushes.SteelBlue, null, new Rect(50, 22, 500, 96));
                dc.DrawText(new FormattedText(L.T("Образец текста"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 34, Brushes.White, 1), new Point(80, 45));
            }
        });
        var surface = new DrawingSurface(); surface.SetDocument(background); surface.ApplyStyleDefaults(draft);
        Annotation Apply(Annotation a) { TextStyleService.Apply(draft, a); a.FontSize = Math.Clamp(a.FontSize, 12, 42); return a; }
        if (_editingTool is EditorTool.ProcessBlock or EditorTool.ProcessConnector)
        {
            Annotation Node(double x) => new() { Tool = EditorTool.ProcessBlock, X = x, Y = 30, EndX = x + 210, EndY = 110, Text = L.T("Блок процесса"), FontSize = 22, Color = "#FF41566B", Fill = "#FFF4F5F6", Thickness = 2 };
            var first = Node(35); var second = Node(355);
            if (_editingTool == EditorTool.ProcessBlock) { Apply(first); Apply(second); first.FontSize = Math.Min(first.FontSize, 26); second.FontSize = Math.Min(second.FontSize, 26); }
            surface.Add(first); surface.Add(second); surface.ConnectBlocks(first.Id, second.Id);
        }
        else
        {
            var sample = Apply(new Annotation { Tool = _editingTool, X = 65, Y = 35, EndX = 535, EndY = 105, Text = L.T("Образец текста"), Number = 7 });
            if (_editingTool == EditorTool.Text) { sample.X = 55; sample.Y = 42; }
            if (_editingTool == EditorTool.Step) { sample.X = 300; sample.Y = 70; }
            if (_editingTool is EditorTool.Arrow or EditorTool.Line) { sample.Y = 95; sample.EndY = 45; }
            if (_editingTool == EditorTool.Pen) sample.Points.AddRange(new[] { new Point(65, 90), new Point(170, 45), new Point(285, 88), new Point(415, 42), new Point(535, 75) });
            if (_editingTool == EditorTool.Magnify) { sample.X = 300; sample.EndX = 525; sample.Y = 25; sample.EndY = 115; }
            surface.Add(sample);
        }
        _preview.Source = surface.RenderBitmap();
    }
}
