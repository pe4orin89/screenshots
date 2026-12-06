using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using Screenshots.Models;

namespace Screenshots.Services;

public static class AnnotationGeometry
{
    public static Geometry StepNumber(Annotation a)
    {
        double radius = Math.Max(14, a.FontSize * 0.7);
        var text = new FormattedText(a.Number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, new Typeface(new FontFamily(a.FontFamily), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), Math.Max(.01, a.FontSize * .77), Brushes.White, 1);
        Geometry glyphs = text.BuildGeometry(new Point());
        Rect ink = glyphs.Bounds;
        if (ink.IsEmpty) return glyphs;
        double scale = Math.Min(1, Math.Min(radius * 1.55 / Math.Max(1, ink.Width), radius * 1.45 / Math.Max(1, ink.Height)));
        // Centre the visible glyph contours rather than the font's line box and baseline.
        glyphs.Transform = new MatrixTransform(scale, 0, 0, scale, a.X - (ink.X + ink.Width / 2) * scale, a.Y - (ink.Y + ink.Height / 2) * scale);
        glyphs.Freeze(); return glyphs;
    }
    public static (Point First, Point Second) ArrowControls(Annotation a)
    {
        Point start = new(a.X, a.Y), end = new(a.EndX, a.EndY);
        Vector chord = end - start;
        Vector offset = new(-chord.Y * a.ArrowCurve, chord.X * a.ArrowCurve);
        return (a.ArrowControl1 ?? start + chord / 3 + offset, a.ArrowControl2 ?? start + chord * (2.0 / 3) + offset);
    }
    public static Point ArrowPoint(Annotation arrow, double fraction)
    {
        var (first, second) = ArrowControls(arrow);
        return Bezier(new Point(arrow.X, arrow.Y), first, second, new Point(arrow.EndX, arrow.EndY), fraction);
    }
    private static Point Bezier(Point p0, Point p1, Point p2, Point p3, double t)
    {
        double u = 1 - t;
        return new Point(u * u * u * p0.X + 3 * u * u * t * p1.X + 3 * u * t * t * p2.X + t * t * t * p3.X,
            u * u * u * p0.Y + 3 * u * u * t * p1.Y + 3 * u * t * t * p2.Y + t * t * t * p3.Y);
    }
    public static Geometry Arrow(Annotation a)
    {
        Point start = new(a.X, a.Y), end = new(a.EndX, a.EndY);
        var controls = ArrowControls(a);
        double estimate = (controls.First - start).Length + (controls.Second - controls.First).Length + (end - controls.Second).Length;
        if (estimate < 0.1) return Geometry.Empty;
        int samples = Math.Clamp((int)(estimate / 3), 48, 320);
        var points = new List<Point> { start }; var distance = new List<double> { 0 };
        for (int i = 1; i <= samples; i++)
        {
            Point next = Bezier(start, controls.First, controls.Second, end, i / (double)samples);
            distance.Add(distance[^1] + (next - points[^1]).Length); points.Add(next);
        }
        double total = distance[^1], thickness = Math.Clamp(a.Thickness, 1, 80);
        double headLength = Math.Min(total * 0.27, Math.Max(14, thickness * 3.4));
        double bodyLength = total - headLength;
        int last = distance.FindIndex(d => d >= bodyLength);
        if (last < 1) last = 1;
        double segment = Math.Max(0.0001, distance[last] - distance[last - 1]);
        Point neck = points[last - 1] + (points[last] - points[last - 1]) * ((bodyLength - distance[last - 1]) / segment);
        var body = points.Take(last).Append(neck).ToList();
        Vector direction = end - neck;
        if (direction.Length < 0.001) direction = end - controls.Second;
        if (direction.Length < 0.001) direction = new Vector(1, 0);
        direction.Normalize(); Vector headNormal = new(-direction.Y, direction.X);
        var left = new List<Point>(); var right = new List<Point>();
        double tailWidth = Math.Min(total * 0.06, Math.Max(1.25, thickness * 0.28));
        for (int i = 0; i < body.Count; i++)
        {
            Vector tangent = body[Math.Min(i + 1, body.Count - 1)] - body[Math.Max(i - 1, 0)];
            if (tangent.Length < 0.0001) tangent = end - start;
            if (tangent.Length < 0.0001) tangent = new Vector(1, 0);
            tangent.Normalize(); Vector normal = new(-tangent.Y, tangent.X);
            double progress = i == body.Count - 1 ? 1 : Math.Clamp(distance[i] / Math.Max(0.1, bodyLength), 0, 1);
            double blend = Math.Clamp((progress - 0.72) / 0.28, 0, 1);
            normal = normal * (1 - blend) + headNormal * blend;
            if (normal.Length > 0.001) normal.Normalize(); else normal = headNormal;
            double width = tailWidth + (Math.Max(tailWidth * 1.4, Math.Min(headLength * 0.48, thickness * 1.7)) - tailWidth) * (progress * progress * (3 - 2 * progress));
            left.Add(body[i] + normal * width / 2); right.Add(body[i] - normal * width / 2);
        }
        double wing = headLength * 0.5;
        var polygon = left.Concat(new[] { neck + headNormal * wing, end, neck - headNormal * wing }).Concat(right.AsEnumerable().Reverse()).ToList();
        Vector startDirection = body[Math.Min(1, body.Count - 1)] - start;
        double angle = Math.Atan2(startDirection.Y, startDirection.X);
        for (int i = 1; i < 16; i++)
        {
            double theta = angle - Math.PI / 2 - Math.PI * i / 16;
            polygon.Add(start + new Vector(Math.Cos(theta), Math.Sin(theta)) * tailWidth / 2);
        }
        return RoundedPolygon(polygon, Math.Min(headLength * 0.12, thickness * 0.45) * Math.Clamp(a.ArrowRoundness, 0, 1));
    }
    private static Geometry RoundedPolygon(IReadOnlyList<Point> vertices, double radius)
    {
        var before = new Point[vertices.Count]; var after = new Point[vertices.Count];
        for (int i = 0; i < vertices.Count; i++)
        {
            Vector incoming = vertices[(i + vertices.Count - 1) % vertices.Count] - vertices[i], outgoing = vertices[(i + 1) % vertices.Count] - vertices[i];
            double cut = Math.Min(radius, Math.Min(incoming.Length, outgoing.Length) * 0.45);
            before[i] = incoming.Length < 0.0001 ? vertices[i] : vertices[i] + incoming * (cut / incoming.Length);
            after[i] = outgoing.Length < 0.0001 ? vertices[i] : vertices[i] + outgoing * (cut / outgoing.Length);
        }
        var outline = new StreamGeometry { FillRule = FillRule.Nonzero };
        using (var drawing = outline.Open())
        {
            drawing.BeginFigure(after[0], true, true);
            for (int step = 1; step <= vertices.Count; step++)
            {
                int i = step % vertices.Count; drawing.LineTo(before[i], true, true);
                drawing.QuadraticBezierTo(vertices[i], after[i], true, true);
            }
        }
        outline.Freeze(); return outline;
    }
}
