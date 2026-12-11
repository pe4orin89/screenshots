using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Screenshots.Controls;
using Screenshots.Models;
using Screenshots.Services;

namespace Screenshots.Views;

public sealed partial class StyleEditorDialog
{
    private const int SampleWidth = 640, SampleHeight = 184;
    private readonly DrawingSurface _previewSurface = new();
    private BitmapSource? _lightPreviewBackground, _darkPreviewBackground, _effectPreviewBackground;

    private void RefreshToolPreview()
    {
        var mark = new Annotation { Tool = _editingTool, Text = L.T("Образец текста"), Number = 7 };
        _toolSettings.For(mark.Tool).Apply(mark);
        var annotations = new List<Annotation>();
        var box = mark.Tool switch
        {
            EditorTool.Arrow or EditorTool.Line => new Rect(150, 68, 340, 50),
            EditorTool.Rectangle or EditorTool.Ellipse => new Rect(208, 52, 224, 80),
            EditorTool.Highlight => new Rect(133, 46, 240, 48),
            EditorTool.Pixelate or EditorTool.Blur => new Rect(274, 35, 254, 115),
            EditorTool.Magnify => new Rect(346, 45, 160, 94),
            EditorTool.Spotlight => new Rect(110, 40, 276, 74),
            _ => Rect.Empty
        };
        if (!box.IsEmpty)
        {
            mark.X = box.Left; mark.Y = mark.Tool is EditorTool.Arrow or EditorTool.Line ? box.Bottom : box.Top;
            mark.EndX = box.Right; mark.EndY = mark.Tool is EditorTool.Arrow or EditorTool.Line ? box.Top : box.Bottom;
        }

        switch (mark.Tool)
        {
            case EditorTool.Arrow:
                FitAndCentreSample(mark, AnnotationGeometry.Arrow(mark).Bounds);
                break;
            case EditorTool.Text:
                mark.FontSize = PreviewFontSize(mark, SampleWidth - 58, SampleHeight - 32);
                FitAndCentreSample(mark, _previewSurface.Bounds(mark));
                break;
            case EditorTool.Step:
                mark.X = SampleWidth / 2d; mark.Y = SampleHeight / 2d;
                mark.FontSize = PreviewSize(mark.FontSize, (SampleHeight - 30) / 1.4);
                break;
            case EditorTool.Pen:
                mark.Points = [new(132, 112), new(223, 57), new(299, 87), new(379, 125), new(501, 67)];
                break;
            case EditorTool.ProcessBlock:
                var companion = PreviewBlock(480, 77, 114, 64);
                mark.X = 44; mark.Y = 38; mark.EndX = 390; mark.EndY = 146;
                if (!mark.AutoFitText) mark.FontSize = PreviewFontSize(mark, mark.EndX - mark.X - 32, mark.EndY - mark.Y - 27);
                var connector = new Annotation { Tool = EditorTool.ProcessConnector };
                _toolSettings.For(connector.Tool).Apply(connector);
                connector.Color = mark.ConnectorColor ?? connector.Color;
                ConnectPreview(connector, mark, companion);
                annotations.Add(connector);
                annotations.Add(companion);
                break;
            case EditorTool.ProcessConnector:
                var left = PreviewBlock(52, 35, 142, 60);
                var right = PreviewBlock(448, 88, 140, 60);
                ConnectPreview(mark, left, right);
                annotations.Add(mark);
                annotations.Add(left);
                annotations.Add(right);
                break;
        }
        if (mark.Tool != EditorTool.ProcessConnector) annotations.Add(mark);
        if (mark.Shadow?.Enabled == true) FitShadowPreview(annotations);
        _previewSurface.SetDocument(PreviewBackground(mark), annotations);
        _preview.Source = _previewSurface.RenderBitmap();
    }

    private void FitShadowPreview(List<Annotation> annotations)
    {
        Rect bounds = Rect.Empty;
        foreach (var annotation in annotations)
            if (annotation.Tool != EditorTool.ProcessConnector) bounds.Union(_previewSurface.PaintBounds(annotation));
        if (bounds.IsEmpty || new Rect(16, 12, SampleWidth - 32, SampleHeight - 24).Contains(bounds)) return;
        double scale = Math.Min(1, Math.Min((SampleWidth - 32) / bounds.Width, (SampleHeight - 24) / bounds.Height));
        var matrix = new Matrix(scale, 0, 0, scale,
            (SampleWidth - bounds.Width * scale) / 2 - bounds.Left * scale,
            (SampleHeight - bounds.Height * scale) / 2 - bounds.Top * scale);
        foreach (var annotation in annotations) AnnotationTransforms.Append(annotation, matrix);
    }

    private void FitAndCentreSample(Annotation mark, Rect bounds)
    {
        if (bounds.IsEmpty) return;
        double scale = Math.Min(1, Math.Min((SampleWidth - 44) / Math.Max(1, bounds.Width), (SampleHeight - 28) / Math.Max(1, bounds.Height)));
        mark.Transform = AffineTransform.From(new Matrix(scale, 0, 0, scale,
            (SampleWidth - bounds.Width * scale) / 2 - bounds.Left * scale,
            (SampleHeight - bounds.Height * scale) / 2 - bounds.Top * scale));
    }

    private double PreviewFontSize(Annotation mark, double width, double height)
    {
        const double referenceSize = 64;
        var probe = mark.Clone();
        probe.Tool = EditorTool.Text; probe.FontSize = referenceSize;
        var bounds = _previewSurface.Bounds(probe);
        double fittedSize = referenceSize * Math.Min(width / Math.Max(1, bounds.Width), height / Math.Max(1, bounds.Height));
        return PreviewSize(mark.FontSize, fittedSize);
    }

    private static double PreviewSize(double size, double fittedSize)
    {
        size = Math.Clamp(size, 6, 600);
        fittedSize = Math.Clamp(fittedSize, 6, 600);
        double fullScale = Math.Max(6, fittedSize * .6);
        if (size <= fullScale || fittedSize >= 600) return size;
        // Compress the upper range smoothly so every larger size still changes the sample.
        return fullScale + (fittedSize - fullScale) * Math.Log(size / fullScale) / Math.Log(600 / fullScale);
    }

    private static Annotation PreviewBlock(double x, double y, double width, double height) => new()
    {
        Tool = EditorTool.ProcessBlock, X = x, Y = y, EndX = x + width, EndY = y + height,
        Text = "", Color = "#FF526D88", Fill = "#FFE1EAF4", Thickness = 2
    };

    private static void ConnectPreview(Annotation connector, Annotation source, Annotation target)
    {
        connector.SourceBlockId = source.Id; connector.SourcePort = BlockPort.Right;
        connector.TargetBlockId = target.Id; connector.TargetPort = BlockPort.Left;
    }

    private BitmapSource PreviewBackground(Annotation mark)
    {
        if (mark.Tool is EditorTool.Pixelate or EditorTool.Blur or EditorTool.Magnify or EditorTool.Highlight or EditorTool.Spotlight)
            return _effectPreviewBackground ??= ImageOperations.Render(SampleWidth, SampleHeight, dc =>
            {
                dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, SampleWidth, SampleHeight));
                dc.DrawRoundedRectangle(Brushes.AliceBlue, new Pen(Brushes.LightSteelBlue, 1), new Rect(83, 23, 474, 138), 9, 9);
                dc.DrawText(new FormattedText(L.T("Образец текста"), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI Semibold"), 32, Brushes.MidnightBlue, 1), new Point(121, 45));
                dc.DrawEllipse(Brushes.LightSteelBlue, new Pen(Brushes.SteelBlue, 3), new Point(430, 94), 65, 45);
                var line = new Pen(Brushes.SlateGray, 3);
                for (int i = 0; i < 4; i++)
                    dc.DrawLine(line, new Point(124, 103 + 11 * i), new Point(463 - 15 * i, 103 + 11 * i));
                dc.DrawLine(new Pen(Brushes.SteelBlue, 3), new Point(383, 123), new Point(472, 62));
            });

        string reference = mark.Tool == EditorTool.Step && ColorPickerDialog.TryParseHex(mark.Fill, out var fill) && fill.A >= 72 ? mark.Fill : mark.Color;
        bool lightInk = ColorPickerDialog.TryParseHex(reference, out var ink) &&
            ink.A > 0 && .2126 * ink.R + .7152 * ink.G + .0722 * ink.B > 215;
        if (lightInk)
            return _darkPreviewBackground ??= ImageOperations.Render(SampleWidth, SampleHeight,
                dc => dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(43, 55, 74)), null, new Rect(0, 0, SampleWidth, SampleHeight)));
        return _lightPreviewBackground ??= ImageOperations.Render(SampleWidth, SampleHeight,
            dc => dc.DrawRectangle(Brushes.WhiteSmoke, null, new Rect(0, 0, SampleWidth, SampleHeight)));
    }
}
