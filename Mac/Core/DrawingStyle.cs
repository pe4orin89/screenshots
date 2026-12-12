using System.Text;
using System.Text.RegularExpressions;

namespace Screenshots.Mac.Core;

public sealed class DrawingStyle
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "My style";
    public Dictionary<Tool, Mark> Tools { get; set; } = new();
    public DrawingStyle Clone() => new() { Id = Id, Name = Name, Tools = Tools.ToDictionary(x => x.Key, x => Appearance.Copy(x.Value)) };
    public static string NormalizeName(string? name) => Regex.Replace((name ?? "").Normalize(NormalizationForm.FormC).Trim(), @"\s+", " ");
}

public static class Appearance
{
    public static readonly Tool[] Tools = { Tool.Arrow, Tool.Line, Tool.Rectangle, Tool.Ellipse, Tool.Pen, Tool.Highlight, Tool.Text, Tool.Pixelate, Tool.Blur, Tool.Step, Tool.Spotlight, Tool.Magnify, Tool.ProcessBlock, Tool.ProcessConnector };
    public static Mark Copy(Mark mark)
    {
        var copy = mark.Clone(); Preferences.ResetGeometry(copy); copy.Id = Guid.Empty; copy.Text = ""; return copy;
    }
    public static void Apply(Mark source, Mark target, bool applyArrowBend = false)
    {
        target.Color = source.Color; target.Fill = source.Fill; target.ConnectorColor = source.ConnectorColor;
        target.Thickness = source.Thickness; target.FontFamily = source.FontFamily; target.FontSize = source.FontSize;
        target.AutoFitText = target.Tool == Tool.ProcessBlock && source.AutoFitText;
        target.Bold = source.Bold; target.Italic = source.Italic; target.TextOutline = source.TextOutline;
        target.HighlightOutline = target.Tool == Tool.Highlight && source.HighlightOutline;
        target.Shadow = ShadowSettings.Supports(target.Tool)
            ? source.Shadow?.Scale(ShadowSettings.DisplayScale(source) / ShadowSettings.DisplayScale(target))
            : null;
        target.StepOutlineEnabled = target.Tool == Tool.Step ? source.StepOutlineEnabled : null;
        target.TextOutlineColor = source.TextOutlineColor; target.TextOutlineWidth = source.TextOutlineWidth; target.TextBlurRadius = source.TextBlurRadius;
        target.PixelSize = source.PixelSize; target.BlurRadius = source.BlurRadius; target.Magnification = source.Magnification;
        target.StepColorsSeparated = source.StepColorsSeparated; target.ArrowRoundness = source.ArrowRoundness;
        if (applyArrowBend && target is { Tool: Tool.Arrow, SourceBlockId: null })
        {
            target.ArrowCurve = source.ArrowCurve;
            target.ArrowControl1 = target.ArrowControl2 = null;
        }
    }
}
