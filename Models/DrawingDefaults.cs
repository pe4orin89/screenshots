using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using Screenshots.Services;

namespace Screenshots.Models;

public sealed class ToolAppearance
{
    public string Color { get; set; } = "#FFEA6474";
    public string Fill { get; set; } = "#00000000";
    public string? ConnectorColor { get; set; }
    public double Thickness { get; set; } = 2;
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 28;
    public bool Bold { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FontWeightOverride { get; set; }
    public bool Italic { get; set; }
    public bool Outline { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? StepOutlineEnabled { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HighlightOutline { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoFitText { get; set; }
    public string OutlineColor { get; set; } = "#FF000000";
    public double OutlineWidth { get; set; } = 1;
    public double TextBlurRadius { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShadowSettings? Shadow { get; set; }
    public double PixelSize { get; set; } = 14;
    public double BlurRadius { get; set; } = 16;
    public double Magnification { get; set; } = 2;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? ArrowCurve { get; set; }
    public double ArrowRoundness { get; set; } = 1;
    public ToolAppearance Clone() => (ToolAppearance)MemberwiseClone();
    public static ToolAppearance From(Annotation a, bool displaySize = false) => new()
    {
        Color = a.Tool == EditorTool.Step && !a.StepColorsSeparated ? "#FFFFFFFF" : a.Color,
        Fill = a.Tool == EditorTool.Step && !a.StepColorsSeparated ? a.Color : a.Fill,
        ConnectorColor = a.ConnectorColor, Thickness = a.Thickness * (displaySize ? AnnotationTransforms.Scale(a) : 1),
        FontFamily = a.FontFamily, FontSize = a.FontSize * (displaySize ? AnnotationTransforms.FontScale(a) : 1), Bold = a.Bold, FontWeightOverride = a.FontWeightOverride, Italic = a.Italic,
        Outline = a.TextOutline, OutlineColor = a.TextOutlineColor, OutlineWidth = a.TextOutlineWidth, TextBlurRadius = a.TextBlurRadius,
        Shadow = displaySize ? a.Shadow?.Scale(AnnotationTransforms.Scale(a)) : a.Shadow,
        StepOutlineEnabled = a.StepOutlineEnabled, HighlightOutline = a.Tool == EditorTool.Highlight && a.HighlightOutline, AutoFitText = a.AutoFitText,
        PixelSize = a.PixelSize, BlurRadius = a.BlurRadius, Magnification = a.Magnification,
        ArrowCurve = a.Tool == EditorTool.Arrow ? a.ArrowCurve : null, ArrowRoundness = a.ArrowRoundness
    };
    public void Apply(Annotation a, bool displaySize = false)
    {
        a.Color = Color; a.Fill = Fill; a.ConnectorColor = ConnectorColor;
        if (a.Tool == EditorTool.Step) a.StepColorsSeparated = true;
        a.Thickness = Thickness / (displaySize ? AnnotationTransforms.Scale(a) : 1);
        a.FontFamily = FontFamily; a.FontSize = FontSize / (displaySize ? AnnotationTransforms.FontScale(a) : 1);
        a.Bold = Bold; a.FontWeightOverride = FontWeightOverride; a.Italic = Italic; a.TextOutline = Outline; a.TextOutlineColor = OutlineColor; a.TextOutlineWidth = OutlineWidth; a.TextBlurRadius = TextBlurRadius;
        a.Shadow = !ShadowSettings.Supports(a.Tool) ? null : displaySize ? Shadow?.Scale(1 / AnnotationTransforms.Scale(a)) : Shadow;
        a.StepOutlineEnabled = a.Tool == EditorTool.Step ? StepOutlineEnabled : null;
        a.HighlightOutline = a.Tool == EditorTool.Highlight && HighlightOutline;
        a.AutoFitText = a.Tool == EditorTool.ProcessBlock && AutoFitText;
        a.PixelSize = PixelSize; a.BlurRadius = BlurRadius; a.Magnification = Magnification; a.ArrowRoundness = ArrowRoundness;
        if (a.Tool == EditorTool.Arrow && ArrowCurve is double bend && double.IsFinite(bend)) a.ArrowCurve = Math.Clamp(bend, -1, 1);
    }
}

public sealed class DrawingDefaults
{
    public int FormatVersion { get; set; }
    public Dictionary<EditorTool, ToolAppearance> Tools { get; set; } = new();
    public bool SharedColors { get; set; }
    public string CommonColor { get; set; } = "#FFEA6474";
    public string CommonFill { get; set; } = "#00000000";
    public string? CommonConnectorColor { get; set; }
    public static readonly EditorTool[] EditableTools = { EditorTool.Arrow, EditorTool.Line, EditorTool.Rectangle, EditorTool.Ellipse, EditorTool.Pen, EditorTool.Highlight, EditorTool.Text, EditorTool.Step, EditorTool.ProcessBlock, EditorTool.ProcessConnector, EditorTool.Pixelate, EditorTool.Blur, EditorTool.Magnify, EditorTool.Spotlight };
    public static DrawingDefaults Create(Annotation? legacy = null, IReadOnlyDictionary<EditorTool, double>? widths = null)
    {
        legacy ??= new Annotation { Thickness = 2, TextOutlineWidth = 1 };
        var result = new DrawingDefaults { FormatVersion = 1, CommonColor = legacy.Color, CommonFill = legacy.Fill, CommonConnectorColor = legacy.ConnectorColor };
        foreach (EditorTool tool in Enum.GetValues<EditorTool>())
        {
            var value = ToolAppearance.From(legacy); value.Thickness = widths != null && widths.TryGetValue(tool, out double width) ? width : ToolStyleDefaults.Thickness(tool);
            if (tool == EditorTool.ProcessBlock) value.FontSize = Math.Min(24, value.FontSize);
            if (tool == EditorTool.ProcessConnector) value.Color = legacy.ConnectorColor ?? legacy.Color;
            if (tool == EditorTool.Step && legacy.Tool != EditorTool.Step) { value.Fill = legacy.Color; value.Color = "#FFFFFFFF"; }
            result.Tools[tool] = value;
        }
        return result;
    }
    public DrawingDefaults Clone()
    {
        var result = Create(); result.SharedColors = SharedColors; result.CommonColor = CommonColor; result.CommonFill = CommonFill; result.CommonConnectorColor = CommonConnectorColor;
        foreach (var pair in Tools ?? new()) if (pair.Value != null)
        {
            var value = pair.Value.Clone();
            if (FormatVersion < 1 && pair.Key == EditorTool.Step) { value.Fill = value.Color; value.Color = "#FFFFFFFF"; }
            result.Tools[pair.Key] = value;
        }
        return result;
    }
    public ToolAppearance For(EditorTool tool, bool effective = true)
    {
        if (FormatVersion < 1)
        {
            if (Tools.TryGetValue(EditorTool.Step, out var old)) { old.Fill = old.Color; old.Color = "#FFFFFFFF"; }
            FormatVersion = 1;
        }
        if (!Tools.TryGetValue(tool, out var stored)) { stored = ToolAppearance.From(new Annotation { Tool = tool }); stored.Thickness = ToolStyleDefaults.Thickness(tool); Tools[tool] = stored; }
        var value = stored.Clone();
        if (effective && SharedColors)
        {
            value.Color = tool == EditorTool.ProcessConnector ? CommonConnectorColor ?? CommonColor : CommonColor;
            value.Fill = CommonFill; value.ConnectorColor = CommonConnectorColor ?? CommonColor;
        }
        return value;
    }
}
