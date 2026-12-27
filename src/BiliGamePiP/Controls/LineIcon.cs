using System.Drawing;
using System.Drawing.Drawing2D;

namespace BiliGamePiP.Controls;

public enum LineIcon
{
    None, Back, Reload, Home, Link, Mini, Settings, Update, Lock, Restore, Minus, Plus, Route
}

internal static class IconPainter
{
    // Use the same 16-unit grid for toolbar controls and dialog actions.
    public static void Draw(Graphics g, LineIcon icon, Rectangle bounds, Color color)
    {
        var state = g.Save();
        g.TranslateTransform(bounds.X, bounds.Y);
        g.ScaleTransform(bounds.Width / 16f, bounds.Height / 16f);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = new Pen(color, 1.5f)
        {
            StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
        };
        switch (icon)
        {
            case LineIcon.Back:
                g.DrawLines(pen, new Point[] { new Point(7, 3), new Point(2, 8), new Point(7, 13) });
                g.DrawLine(pen, 2, 8, 14, 8);
                break;
            case LineIcon.Reload:
                g.DrawArc(pen, 2, 2, 12, 12, 22, 310);
                g.DrawLines(pen, new Point[] { new Point(10, 5), new Point(14, 5), new Point(14, 1) });
                break;
            case LineIcon.Home:
                g.DrawPolygon(pen, new Point[] { new Point(2, 7), new Point(8, 2), new Point(14, 7),
                    new Point(14, 14), new Point(10, 14), new Point(10, 9), new Point(6, 9),
                    new Point(6, 14), new Point(2, 14) });
                break;
            case LineIcon.Link:
                g.TranslateTransform(8, 8);
                g.RotateTransform(-45);
                g.DrawArc(pen, -7, -3, 6, 6, 90, 180);
                g.DrawArc(pen, 1, -3, 6, 6, -90, 180);
                foreach (int sign in new[] { -1, 1 })
                {
                    g.DrawLine(pen, sign * 4, -3, sign * 2, -3);
                    g.DrawLine(pen, sign * 4, 3, sign * 2, 3);
                }
                g.DrawLine(pen, -3, 0, 3, 0);
                break;
            case LineIcon.Mini:
                using (var outline = TechTheme.CreateRoundedRect(new RectangleF(1, 2, 14, 12), 2))
                    g.DrawPath(pen, outline);
                using (var fill = new SolidBrush(color))
                    g.FillRectangle(fill, 7, 7, 6, 5);
                break;
            case LineIcon.Settings:
                g.DrawLine(pen, 2, 5, 4, 5);
                g.DrawEllipse(pen, 4, 3, 4, 4);
                g.DrawLine(pen, 8, 5, 14, 5);
                g.DrawLine(pen, 2, 11, 8, 11);
                g.DrawEllipse(pen, 8, 9, 4, 4);
                g.DrawLine(pen, 12, 11, 14, 11);
                break;
            case LineIcon.Update:
                g.DrawLines(pen, new Point[] { new Point(3, 7), new Point(8, 2), new Point(13, 7) });
                g.DrawLine(pen, 8, 2, 8, 11);
                g.DrawLine(pen, 3, 14, 13, 14);
                break;
            case LineIcon.Lock:
                g.DrawArc(pen, 5, 1, 6, 6, 180, 180);
                g.DrawLine(pen, 5, 4, 5, 7);
                g.DrawLine(pen, 11, 4, 11, 7);
                using (var body = TechTheme.CreateRoundedRect(new RectangleF(3, 7, 10, 7), 1.5f))
                    g.DrawPath(pen, body);
                break;
            case LineIcon.Restore:
                g.DrawLines(pen, new Point[] { new Point(2, 8), new Point(2, 14), new Point(14, 14), new Point(14, 8) });
                g.DrawLines(pen, new Point[] { new Point(5, 2), new Point(2, 2), new Point(2, 5) });
                g.DrawLines(pen, new Point[] { new Point(11, 2), new Point(14, 2), new Point(14, 5) });
                g.DrawLine(pen, 2, 2, 6, 6);
                g.DrawLine(pen, 10, 6, 14, 2);
                break;
            case LineIcon.Minus:
            case LineIcon.Plus:
                g.DrawLine(pen, 3, 8, 13, 8);
                if (icon == LineIcon.Plus) g.DrawLine(pen, 8, 3, 8, 13);
                break;
            case LineIcon.Route:
                g.DrawEllipse(pen, 1, 10, 4, 4);
                g.DrawEllipse(pen, 11, 2, 4, 4);
                g.DrawLine(pen, 5, 12, 12, 12);
                g.DrawArc(pen, 10, 8, 4, 4, -90, 180);
                g.DrawLine(pen, 4, 8, 12, 8);
                g.DrawArc(pen, 2, 4, 4, 4, 90, 180);
                g.DrawLine(pen, 4, 4, 11, 4);
                break;
        }
        g.Restore(state);
    }
}
