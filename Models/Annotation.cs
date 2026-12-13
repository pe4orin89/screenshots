using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Text.Json.Serialization;

namespace Screenshots.Models;

public enum EditorTool { Select, Arrow, Line, Rectangle, Ellipse, Pen, Highlight, Text, Pixelate, Blur, Step, Spotlight, Magnify, Crop, Eyedropper, RemoveStrip, RegionSelect, Image, ProcessBlock, ProcessConnector, CanvasResize }
public enum BlockPort { Left, Top, Right, Bottom }

public sealed class Annotation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public EditorTool Tool { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double EndX { get; set; }
    public double EndY { get; set; }
    public string Color { get; set; } = "#FFEA6474";
    public string Fill { get; set; } = "#00000000";
    public bool StepColorsSeparated { get; set; }
    public string? ConnectorColor { get; set; }
    public double Thickness { get; set; } = 4;
    public string Text { get; set; } = L.T("Текст");
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 28;
    public bool Bold { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FontWeightOverride { get; set; }
    internal int TextWeight => TextWeights.Resolve(Bold, FontWeightOverride);
    public bool Italic { get; set; }
    public bool TextOutline { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? StepOutlineEnabled { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HighlightOutline { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoFitText { get; set; }
    public string TextOutlineColor { get; set; } = "#FF000000";
    public double TextOutlineWidth { get; set; }
    public double TextBlurRadius { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShadowSettings? Shadow { get; set; }
    public double PixelSize { get; set; } = 14;
    public double BlurRadius { get; set; } = 16;
    public double Angle { get; set; }
    public AffineTransform? Transform { get; set; }
    public int Number { get; set; } = 1;
    public double Magnification { get; set; } = 2;
    public double ArrowCurve { get; set; }
    public double ArrowRoundness { get; set; } = 1;
    public string? ImageAsset { get; set; }
    public bool ReplacesUnderlay { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? TextReplacementPatchId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsScreenshotLayer { get; set; }
    [JsonIgnore] public byte[]? ImagePng { get; set; }
    public Point? ArrowControl1 { get; set; }
    public Point? ArrowControl2 { get; set; }
    public Guid? SourceBlockId { get; set; }
    public Guid? TargetBlockId { get; set; }
    public BlockPort SourcePort { get; set; } = BlockPort.Right;
    public BlockPort TargetPort { get; set; } = BlockPort.Left;
    public List<Point> Points { get; set; } = new();
    public Annotation Clone() => new()
    {
        Id = Id, Tool = Tool, X = X, Y = Y, EndX = EndX, EndY = EndY,
        Color = Color, Fill = Fill, StepColorsSeparated = StepColorsSeparated, ConnectorColor = ConnectorColor, Thickness = Thickness, Text = Text, FontFamily = FontFamily,
        FontSize = FontSize, Bold = Bold, FontWeightOverride = FontWeightOverride, Italic = Italic, TextOutline = TextOutline, TextOutlineColor = TextOutlineColor, TextOutlineWidth = TextOutlineWidth, TextBlurRadius = TextBlurRadius, PixelSize = PixelSize, BlurRadius = BlurRadius,
        StepOutlineEnabled = StepOutlineEnabled, HighlightOutline = HighlightOutline, AutoFitText = AutoFitText, Shadow = Shadow,
        Angle = Angle, Transform = Transform?.Clone(), Number = Number, Magnification = Magnification, Points = Points.ToList(),
        ArrowCurve = ArrowCurve, ArrowRoundness = ArrowRoundness, ArrowControl1 = ArrowControl1, ArrowControl2 = ArrowControl2,
        ImageAsset = ImageAsset, ImagePng = ImagePng, ReplacesUnderlay = ReplacesUnderlay, IsScreenshotLayer = IsScreenshotLayer,
        TextReplacementPatchId = TextReplacementPatchId,
        SourceBlockId = SourceBlockId, TargetBlockId = TargetBlockId, SourcePort = SourcePort, TargetPort = TargetPort
    };
    internal void UpgradeStepColors()
    {
        if (Tool != EditorTool.Step || StepColorsSeparated) return;
        Fill = Color; Color = "#FFFFFFFF"; StepColorsSeparated = true;
    }
    public void Move(double dx, double dy)
    {
        if (Tool == EditorTool.ProcessConnector) return;
        if (Transform != null)
        {
            var matrix = Transform.ToMatrix(); matrix.Translate(dx, dy); Transform = AffineTransform.From(matrix); return;
        }
        X += dx; Y += dy; EndX += dx; EndY += dy;
        Points = Points.Select(p => new Point(p.X + dx, p.Y + dy)).ToList();
        if (ArrowControl1 is Point c1) ArrowControl1 = new Point(c1.X + dx, c1.Y + dy);
        if (ArrowControl2 is Point c2) ArrowControl2 = new Point(c2.X + dx, c2.Y + dy);
    }
}

public sealed class DocumentSnapshot
{
    public BitmapSource Image { get; init; } = null!;
    public List<Annotation> Objects { get; init; } = new();
    public string? CanvasColor { get; init; }
    [JsonIgnore] public List<Guid>? SelectedIds { get; init; }
    [JsonIgnore] public SelectionFrameState? SelectionFrame { get; init; }
}

public sealed class SavedTextStyle
{
    public DrawingDefaults? ToolSettings { get; set; }
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = L.T("Мой стиль");
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 28;
    public string Color { get; set; } = "#FFEA6474";
    public string Fill { get; set; } = "#00000000";
    public string? ConnectorColor { get; set; }
    public bool Bold { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? FontWeightOverride { get; set; }
    public bool Italic { get; set; }
    public bool Outline { get; set; }
    public string OutlineColor { get; set; } = "#FF000000";
    public double OutlineWidth { get; set; }
    public double TextBlurRadius { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ShadowSettings? Shadow { get; set; }
    public Dictionary<EditorTool, double> ToolThickness { get; set; } = Services.ToolStyleDefaults.Complete();
    public override string ToString() => Name;
}
