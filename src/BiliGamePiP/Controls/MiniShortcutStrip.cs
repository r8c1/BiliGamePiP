using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using BiliGamePiP.Models;

namespace BiliGamePiP.Controls;

internal sealed class MiniShortcutStrip : Control
{
    private (string Key, string Action)[] _items = [];

    public MiniShortcutStrip()
    {
        Dock = DockStyle.Fill;
        Cursor = Cursors.SizeAll;
        TabStop = false;
        Font = new Font("Microsoft YaHei UI", 9f);
        DoubleBuffered = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
    }

    public void SetShortcuts(AppSettings settings)
    {
        _items = [
            (settings.SeekBackward.ToDisplayString(), "后退"),
            (settings.PlayPause.ToDisplayString(), "暂停"),
            (settings.SeekForward.ToDisplayString(), "快进"),
            (settings.ToggleClickThrough.ToDisplayString(), "穿透")
        ];
        AccessibleName = string.Join("，", _items.Select(item => $"{item.Key} {item.Action}"));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int Dp(int value) => LogicalToDeviceUnits(value);
        using var fill = new SolidBrush(TechTheme.BgSurfaceHover);
        using var border = new Pen(TechTheme.BorderBright);
        using var dots = new SolidBrush(TechTheme.TextMuted);
        for (int i = 0; i < 6; i++)
            g.FillEllipse(dots, Dp(8 + i % 2 * 4), Height / 2 + Dp(i / 2 * 4 - 5), Dp(2), Dp(2));

        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix;
        int Measure(string text) => TextRenderer.MeasureText(g, text, Font, Size.Empty, flags).Width;
        int x = Dp(24);
        foreach (var (key, action) in _items)
        {
            int width = Measure(key) + Dp(12);
            int labelWidth = Measure(action);
            int end = x + width + Dp(4) + labelWidth;
            // Keep the entire drag area usable, even when long custom bindings no longer fit.
            if (end + Dp(4) > Width) break;
            var rect = new Rectangle(x, (Height - Dp(20)) / 2, width, Dp(20));
            using var path = TechTheme.CreateRoundedRect(rect, Dp(4));
            g.FillPath(fill, path);
            g.DrawPath(border, path);
            TextRenderer.DrawText(g, key, Font, rect, TechTheme.TextPrimary, flags);
            TextRenderer.DrawText(g, action, Font, new Rectangle(end - labelWidth, 0, labelWidth, Height),
                TechTheme.TextSecondary, flags);
            x = end + Dp(12);
        }
    }
}
