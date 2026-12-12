namespace Screenshots.Mac.Core;

public sealed record ShadowSettings
{
    public const double OffsetLimit = 48;
    public const double BlurLimit = 32;
    public const double SpreadLimit = 24;
    public static ShadowSettings Default { get; } = new();

    public bool Enabled { get; init; }
    public string Color { get; init; } = "#48000000";
    public double OffsetX { get; init; } = 2;
    public double OffsetY { get; init; } = 3;
    public double Blur { get; init; } = 5;
    public double Spread { get; init; }

    public static bool Supports(Tool tool) => tool is Tool.Text or Tool.Rectangle or Tool.Ellipse
        or Tool.Arrow or Tool.Line or Tool.Pen or Tool.Highlight or Tool.Step or Tool.ProcessBlock;

    public ShadowSettings Normalized() => this with
    {
        Color = Color is { Length: 7 or 9 } && Color[0] == '#' && Color.Skip(1).All(Uri.IsHexDigit)
            ? Color : Default.Color,
        OffsetX = Limit(OffsetX, -OffsetLimit, OffsetLimit, Default.OffsetX),
        OffsetY = Limit(OffsetY, -OffsetLimit, OffsetLimit, Default.OffsetY),
        Blur = Limit(Blur, 0, BlurLimit, Default.Blur),
        Spread = Limit(Spread, 0, SpreadLimit, Default.Spread)
    };

    public ShadowSettings Scale(double scale) => (this with
    {
        OffsetX = OffsetX * scale, OffsetY = OffsetY * scale, Blur = Blur * scale, Spread = Spread * scale
    }).Normalized();

    public static double DisplayScale(Mark mark)
    {
        if (mark.Transform is not { } matrix || !matrix.IsValid()) return 1;
        return Math.Sqrt(Math.Abs(matrix.M11 * matrix.M22 - matrix.M12 * matrix.M21));
    }

    private static double Limit(double value, double min, double max, double fallback)
        => double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;
}
