using System;
using System.Windows;
using System.Windows.Media;

namespace Screenshots.Models;

public sealed class AffineTransform
{
    public double M11 { get; set; } = 1;
    public double M12 { get; set; }
    public double M21 { get; set; }
    public double M22 { get; set; } = 1;
    public double OffsetX { get; set; }
    public double OffsetY { get; set; }
    public Matrix ToMatrix() => new(M11, M12, M21, M22, OffsetX, OffsetY);
    public bool IsValid => double.IsFinite(M11 + M12 + M21 + M22 + OffsetX + OffsetY) && Math.Abs(M11 * M22 - M12 * M21) > 1e-10;
    public AffineTransform Clone() => From(ToMatrix());
    public static AffineTransform From(Matrix value) => new() { M11 = value.M11, M12 = value.M12, M21 = value.M21, M22 = value.M22, OffsetX = value.OffsetX, OffsetY = value.OffsetY };
}

public sealed class SelectionFrameState
{
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public AffineTransform Transform { get; set; } = new();
    public Rect Bounds => new(X, Y, Math.Max(0, Width), Math.Max(0, Height));
    public bool IsValid => double.IsFinite(X + Y + Width + Height) && Width > 0 && Height > 0 && Transform != null && Transform.IsValid;
    public SelectionFrameState Clone() => new() { X = X, Y = Y, Width = Width, Height = Height, Transform = Transform.Clone() };
    public static SelectionFrameState From(Rect bounds, Matrix transform) => new() { X = bounds.X, Y = bounds.Y, Width = bounds.Width, Height = bounds.Height, Transform = AffineTransform.From(transform) };
}
