using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Screenshots.Services;

public sealed class ThemedTrayMenu : ContextMenuStrip
{
    private readonly Font _font = new("Segoe UI", 10);
    public ThemedTrayMenu()
    {
        Font = _font; Padding = new Padding(6); ShowImageMargin = false; ShowCheckMargin = false;
        Renderer = new TrayRenderer(); DropShadowEnabled = true; ApplyTheme();
    }
    public void ApplyTheme()
    {
        BackColor = ThemeService.DrawingColor("SurfaceBrush"); ForeColor = ThemeService.DrawingColor("TextBrush");
        foreach (ToolStripItem item in Items) { item.ForeColor = ForeColor; item.Padding = item is ToolStripSeparator ? Padding.Empty : new Padding(10, 7, 10, 7); }
        Invalidate(true);
    }
    protected override void OnOpening(System.ComponentModel.CancelEventArgs e) { ApplyTheme(); base.OnOpening(e); }
    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width < 4 || Height < 4) return;
        using var shape = Rounded(new Rectangle(0, 0, Width, Height), 10);
        Region? previous = Region; Region = new Region(shape); previous?.Dispose();
    }
    protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) _font.Dispose(); }
    private static GraphicsPath Rounded(Rectangle rectangle, int radius)
    {
        var path = new GraphicsPath(); int d = radius * 2;
        path.AddArc(rectangle.Left, rectangle.Top, d, d, 180, 90); path.AddArc(rectangle.Right - d, rectangle.Top, d, d, 270, 90);
        path.AddArc(rectangle.Right - d, rectangle.Bottom - d, d, d, 0, 90); path.AddArc(rectangle.Left, rectangle.Bottom - d, d, d, 90, 90); path.CloseFigure(); return path;
    }
    private sealed class TrayRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var brush = new SolidBrush(ThemeService.DrawingColor("SurfaceBrush")); e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Rounded(new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1), 9);
            using var pen = new Pen(ThemeService.DrawingColor("BorderBrush")); e.Graphics.DrawPath(pen, path);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected && !e.Item.Pressed) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = Rounded(new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2), 6);
            using var brush = new SolidBrush(ThemeService.DrawingColor("HoverBrush")); e.Graphics.FillPath(brush, path);
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = ThemeService.DrawingColor(e.Item is ToolStripLabel ? "MutedBrush" : e.Item.Enabled ? "TextBrush" : "MutedBrush");
            // Centre in the same item rectangle used by the hover fill, not the default menu gutter.
            var rectangle = new Rectangle(12, 1, Math.Max(1, e.Item.Width - 24), Math.Max(1, e.Item.Height - 2));
            TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, rectangle, e.TextColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(ThemeService.DrawingColor("BorderBrush")); e.Graphics.DrawLine(pen, 8, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2);
        }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }
    }
}
