namespace Screenshots.Mac.Core;

public static class ResizeGeometry
{
    public static Box Drag(Box original, int grip, Pt pointer, bool proportional, double minimum = 1)
    {
        bool left = grip is 0 or 6 or 7, right = grip is 2 or 3 or 4;
        bool top = grip is 0 or 1 or 2, bottom = grip is 4 or 5 or 6;
        double anchorX = left ? original.X + original.Width : right ? original.X : original.X + original.Width / 2;
        double anchorY = top ? original.Y + original.Height : bottom ? original.Y : original.Y + original.Height / 2;
        double width = left ? anchorX - pointer.X : right ? pointer.X - anchorX : original.Width;
        double height = top ? anchorY - pointer.Y : bottom ? pointer.Y - anchorY : original.Height;
        width = Math.Max(minimum, width);
        height = Math.Max(minimum, height);

        if (proportional && original.Width > 0 && original.Height > 0)
        {
            double sx = width / original.Width, sy = height / original.Height;
            double scale = left || right
                ? top || bottom ? Math.Abs(sx - 1) >= Math.Abs(sy - 1) ? sx : sy : sx
                : sy;
            scale = Math.Max(scale, minimum / Math.Min(original.Width, original.Height));
            width = original.Width * scale;
            height = original.Height * scale;
        }

        double x = left ? anchorX - width : right ? anchorX : anchorX - width / 2;
        double y = top ? anchorY - height : bottom ? anchorY : anchorY - height / 2;
        return new Box(x, y, width, height);
    }
}
