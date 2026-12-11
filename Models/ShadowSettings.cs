using System;

namespace Screenshots.Models;

public sealed record ShadowSettings
{
    internal const double OffsetLimit = 48;
    internal const double BlurLimit = 32;
    internal const double SpreadLimit = 24;
    internal static ShadowSettings Default { get; } = new();

    public bool Enabled { get; init; }
    public string Color { get; init; } = "#48000000";
    public double OffsetX { get; init; } = 2;
    public double OffsetY { get; init; } = 3;
    public double Blur { get; init; } = 5;
    public double Spread { get; init; }

    internal static bool Supports(EditorTool tool) => tool is EditorTool.Text or EditorTool.Rectangle or EditorTool.Ellipse
        or EditorTool.Arrow or EditorTool.Line or EditorTool.Pen or EditorTool.Highlight or EditorTool.Step or EditorTool.ProcessBlock;

    internal ShadowSettings Normalized() => this with
    {
        OffsetX = Limit(OffsetX, -OffsetLimit, OffsetLimit, Default.OffsetX),
        OffsetY = Limit(OffsetY, -OffsetLimit, OffsetLimit, Default.OffsetY),
        Blur = Limit(Blur, 0, BlurLimit, Default.Blur),
        Spread = Limit(Spread, 0, SpreadLimit, Default.Spread)
    };

    internal ShadowSettings Scale(double scale) => (this with
    {
        OffsetX = OffsetX * scale, OffsetY = OffsetY * scale, Blur = Blur * scale, Spread = Spread * scale
    }).Normalized();

    private static double Limit(double value, double min, double max, double fallback)
        => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
