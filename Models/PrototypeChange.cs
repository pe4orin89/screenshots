using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Screenshots.Models;

public sealed record PrototypeInput(BitmapSource Image, Int32Rect Area, Point DocumentOrigin)
{
    public Rect DocumentArea => new(DocumentOrigin.X + Area.X, DocumentOrigin.Y + Area.Y, Area.Width, Area.Height);
}
public sealed record BackgroundEstimate(Color Color, double Uniformity);
public sealed record OcrSelection(string Text, Rect Bounds, double Confidence)
{
    internal IReadOnlyList<Rect> WordBounds { get; init; } = Array.Empty<Rect>();
}
public sealed record FontSuggestion(string Family, double Size, bool Bold, bool Italic, double Score)
{
    public int? FontWeightOverride { get; init; }
    internal int Weight => TextWeights.Resolve(Bold, FontWeightOverride);
    public override string ToString() => Family + " · " + Size.ToString("0.##", L.Culture) + " px" +
        (Weight != TextWeights.Regular ? " · " + TextWeights.Label(Weight) : "") + (Italic ? " · " + L.T("Курсив") : "");
}
public sealed record PrototypeChange(Rect Area, BitmapSource Patch, Annotation? Text);

internal sealed record PrototypeEdit(PrototypeInput Input, BitmapSource Patch, Color Background, Annotation Text,
    Func<PrototypeChange, DrawingImage> Preview);
