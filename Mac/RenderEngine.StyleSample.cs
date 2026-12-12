using SkiaSharp;
using Screenshots.Mac.Core;

namespace Screenshots.Mac;

public static partial class RenderEngine
{
    private const int SampleWidth = 660, SampleHeight = 184;

    // Only the preview is fitted. The canvas and saved mark retain the exact size and origin.
    internal static byte[] ReplacementSample(Mark draft, string? background)
    {
        var mark = draft.Clone();
        mark.Transform = null;
        mark.Angle = 0;
        mark.X = mark.Y = 0;
        var sample = new Document { Width = 518, Height = 148, CanvasColor = background, Objects = { mark } };
        var bounds = InkBounds(mark, includeFrame: Color(mark.Fill).Alpha > 0);
        if (mark.Shadow is { Enabled: true } shadow) bounds = ShadowBounds(bounds, shadow.Normalized());
        mark.Transform = FitPreview(bounds, sample);
        return Png(sample);
    }

    private static Affine FitPreview(SKRect bounds, Document sample)
    {
        double scale = Math.Min(1, Math.Min((sample.Width - 32) / bounds.Width, (sample.Height - 16) / bounds.Height));
        return new Affine
        {
            M11 = scale, M22 = scale, OffsetX = sample.Width / 2d - bounds.MidX * scale,
            OffsetY = sample.Height / 2d - bounds.MidY * scale
        };
    }

    internal static byte[] StyleSample(Mark appearance, string caption)
    {
        var mark = appearance.Clone();
        var ink = Color(mark.Color);
        var circle = Color(mark.Fill);
        if (mark.Tool == Tool.Step && mark.StepColorsSeparated && circle.Alpha >= 72) ink = circle;
        bool lightInk = ink.Alpha > 0 && .2126 * ink.Red + .7152 * ink.Green + .0722 * ink.Blue > 215;
        var sample = new Document { Width = SampleWidth, Height = SampleHeight, CanvasColor = lightInk ? "#FF2B374A" : "#FFF5F7FA" };
        (mark.X, mark.Y, mark.EndX, mark.EndY) = mark.Tool switch
        {
            Tool.Arrow or Tool.Line => (160, 120, 500, 61),
            Tool.Rectangle => (220, 47, 440, 137),
            Tool.Ellipse => (248, 46, 412, 138),
            Tool.ProcessBlock => (113, 40, 547, 144),
            Tool.Highlight => (141, 48, 380, 85),
            Tool.Pixelate or Tool.Blur => (306, 39, 528, 146),
            Tool.Magnify => (373, 39, 528, 146),
            Tool.Spotlight => (134, 42, 402, 101),
            _ => (0, 0, 0, 0)
        };
        mark.Text = caption;
        switch (mark.Tool)
        {
            case Tool.Text:
                FitSampleText(mark, sample.Width - 70, sample.Height - 36);
                break;
            case Tool.ProcessBlock when !mark.AutoFitText:
                FitSampleText(mark, mark.EndX - mark.X - 42, mark.EndY - mark.Y - 22);
                break;
            case Tool.Step:
                mark.X = 330;
                mark.Y = 92;
                mark.Number = 7;
                mark.FontSize = SampleFontSize(mark.FontSize, (sample.Height - 24) / 1.4);
                break;
            case Tool.Arrow:
                using (var path = Arrow(mark))
                {
                    var bounds = path.Bounds;
                    double scale = Math.Min(1, Math.Min((sample.Width - 48) / bounds.Width, (sample.Height - 24) / bounds.Height));
                    mark.Transform = new Affine
                    {
                        M11 = scale, M22 = scale, OffsetX = sample.Width / 2d - bounds.MidX * scale,
                        OffsetY = sample.Height / 2d - bounds.MidY * scale
                    };
                }
                break;
            case Tool.Pen:
                mark.Points = [new(153, 115), new(231, 62), new(292, 81), new(337, 116), new(391, 122), new(504, 65)];
                break;
            case Tool.Highlight or Tool.Blur or Tool.Pixelate or Tool.Magnify or Tool.Spotlight:
                AddSampleContent(sample, caption);
                break;
            case Tool.ProcessConnector:
                var left = new Mark
                {
                    Tool = Tool.ProcessBlock, X = 72, Y = 30, EndX = 204, EndY = 84,
                    Text = "", Fill = "#FFE1EAF5", Color = "#FF5C7290", Thickness = 1.5
                };
                var right = left.Clone();
                right.Id = Guid.NewGuid();
                right.Move(384, 36);
                mark.SourceBlockId = left.Id;
                mark.TargetBlockId = right.Id;
                mark.SourcePort = 2;
                mark.TargetPort = 0;
                sample.Objects.AddRange([mark, left, right]);
                return Png(sample);
        }
        if (mark.Shadow is { Enabled: true } shadow && ShadowSettings.Supports(mark.Tool) && Color(shadow.Color).Alpha > 0)
        {
            var bounds = ShadowBounds(InkBounds(mark), shadow.Normalized());
            var fit = FitPreview(bounds, sample);
            foreach (var background in sample.Objects) background.Transform = fit.After(background.Transform);
            mark.Transform = fit;
        }
        sample.Objects.Add(mark);
        return Png(sample);
    }

    private static void FitSampleText(Mark mark, double width, double height)
    {
        const float measuringSize = 72;
        using var typeface = TextTypeface(mark);
        using var text = new SKPaint { Typeface = typeface, TextSize = measuringSize };
        bool filled = mark.Tool == Tool.Text && Color(mark.Fill).Alpha > 0;
        double FillWidth(double size) => filled ? Math.Max(20, mark.Text.Length * size * .65) : 0;

        double measuredWidth = Math.Max(text.MeasureText(mark.Text), FillWidth(measuringSize));
        double fittedSize = measuringSize * Math.Min(width / Math.Max(1, measuredWidth), height / Math.Max(1, text.FontSpacing));
        mark.FontSize = SampleFontSize(mark.FontSize, fittedSize);
        if (mark.Tool != Tool.Text) return;

        text.TextSize = (float)mark.FontSize;
        mark.X = (SampleWidth - Math.Max(text.MeasureText(mark.Text), FillWidth(mark.FontSize))) / 2;
        mark.Y = (SampleHeight - Math.Max(text.FontSpacing, filled ? mark.FontSize * 1.3 : 0)) / 2;
    }

    private static double SampleFontSize(double size, double fittedSize)
    {
        const double maximum = 600;
        size = Math.Clamp(size, 6, maximum);
        fittedSize = Math.Clamp(fittedSize, 6, maximum);
        // Reserve room for the upper range without freezing the sample when the real size reaches the frame.
        double fullScale = Math.Max(6, .6 * fittedSize);
        if (size <= fullScale || fittedSize == maximum) return size;
        double progress = Math.Log(size / fullScale) / Math.Log(maximum / fullScale);
        return fullScale + (fittedSize - fullScale) * progress;
    }

    private static void AddSampleContent(Document sample, string caption)
    {
        sample.Objects.Add(new Mark
        {
            Tool = Tool.ProcessBlock, X = 119, Y = 25, EndX = 541, EndY = 159,
            Text = "", Fill = "#FFEBF0F6", Color = "#FFC3CFDE", Thickness = 1
        });
        sample.Objects.Add(new Mark
        {
            Tool = Tool.Text, X = 150, Y = 49, Text = caption, FontSize = 25,
            Color = "#FF243A56", Bold = true
        });
        sample.Objects.Add(new Mark
        {
            Tool = Tool.Ellipse, X = 413, Y = 56, EndX = 493, EndY = 136,
            Fill = "#FFACCBEB", Color = "#FF42658D", Thickness = 2
        });
        foreach (var (y, endX) in new[] { (108, 374), (126, 341) })
        {
            sample.Objects.Add(new Mark
            {
                Tool = Tool.Line, X = 150, Y = y, EndX = endX, EndY = y,
                Color = "#FF738CA9", Thickness = 5
            });
        }
    }
}
