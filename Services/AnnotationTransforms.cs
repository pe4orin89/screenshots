using System;
using System.Windows;
using System.Windows.Media;
using Screenshots.Models;

namespace Screenshots.Services;

public static class AnnotationTransforms
{
    public static Matrix Outer(Annotation a) => a.Transform?.IsValid == true ? a.Transform.ToMatrix() : Matrix.Identity;
    public static Matrix Full(Annotation a)
    {
        var matrix = Matrix.Identity;
        if (a.Tool == EditorTool.Text) matrix.RotateAt(a.Angle, a.X, a.Y);
        else if (a.Tool == EditorTool.Image) matrix.RotateAt(a.Angle, (a.X + a.EndX) / 2, (a.Y + a.EndY) / 2);
        matrix.Append(Outer(a)); return matrix;
    }
    public static void Append(Annotation a, Matrix world)
    {
        if (a.Tool == EditorTool.ProcessConnector) return;
        var matrix = Outer(a); matrix.Append(world);
        a.Transform = matrix.IsIdentity ? null : AffineTransform.From(matrix);
    }
    public static double Scale(Annotation a) => Math.Max(0.0001, Math.Sqrt(Math.Abs(Full(a).Determinant)));
    public static double FontScale(Annotation a) { var matrix = Full(a); return Math.Max(0.0001, Math.Sqrt(matrix.M21 * matrix.M21 + matrix.M22 * matrix.M22)); }
}
