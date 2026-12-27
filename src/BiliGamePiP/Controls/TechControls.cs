using System;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BiliGamePiP.Controls;

internal static class TechTheme
{
    public static readonly Color BgWindow = Color.FromArgb(20, 20, 22);
    public static readonly Color BgSurface = Color.FromArgb(29, 29, 32);
    public static readonly Color BgSurfaceHover = Color.FromArgb(42, 42, 46);
    public static readonly Color BgPressed = Color.FromArgb(51, 51, 56);
    public static readonly Color BgInput = Color.FromArgb(16, 16, 18);
    public static readonly Color BorderSubtle = Color.FromArgb(49, 49, 54);
    public static readonly Color BorderBright = Color.FromArgb(71, 71, 77);

    public static readonly Color TextPrimary = Color.FromArgb(245, 245, 246);
    public static readonly Color TextSecondary = Color.FromArgb(185, 185, 194);
    public static readonly Color TextMuted = Color.FromArgb(154, 154, 164);
    public static readonly Color AccentPink = Color.FromArgb(251, 114, 153);
    public static readonly Color AccentHover = Color.FromArgb(255, 142, 174);
    public static readonly Color AccentPressed = Color.FromArgb(235, 98, 137);
    public static readonly Color Error = Color.FromArgb(255, 150, 140);

    public static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        if (rect.Width <= 0 || rect.Height <= 0)
        {
            return path;
        }

        float r = Math.Min(radius, Math.Min(rect.Width, rect.Height) / 2f);
        if (r <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }

        float d = r * 2f;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public enum TechButtonVariant
{
    Ghost,
    Primary,
    Quiet
}

public sealed class TechButton : Button
{
    private bool _hover;
    private bool _pressed;

    public TechButtonVariant Variant { get; set; }
    public LineIcon Glyph { get; set; }
    public int CornerRadius { get; set; } = 8;

    public TechButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer, true);
        BackColor = Color.Transparent;
        Cursor = Cursors.Hand;
        ForeColor = TechTheme.TextPrimary;
        Font = new Font("Microsoft YaHei UI", 9f);
        Size = new Size(96, 32);
        Margin = Padding.Empty;
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _hover = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = false;
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _pressed = e.Button == MouseButtons.Left;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _pressed = false;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width < 4 || Height < 4) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        bool focus = Focused && ShowFocusCues;
        bool primary = Variant == TechButtonVariant.Primary && Enabled;
        bool quiet = Variant == TechButtonVariant.Quiet;
        bool pressed = Enabled && _hover && _pressed;
        Color bg = primary
            ? (pressed ? TechTheme.AccentPressed : _hover ? TechTheme.AccentHover : TechTheme.AccentPink)
            : (pressed ? TechTheme.BgPressed : _hover && Enabled ? TechTheme.BgSurfaceHover :
                quiet ? Color.Transparent : TechTheme.BgSurface);
        Color ink = !Enabled ? TechTheme.TextMuted : primary ? TechTheme.BgInput : ForeColor;

        var rect = new RectangleF(1, 1, Width - 2, Height - 2);
        using var path = TechTheme.CreateRoundedRect(rect, LogicalToDeviceUnits(CornerRadius));
        using var brush = new SolidBrush(bg);
        g.FillPath(brush, path);
        if (focus || (!primary && !quiet))
        {
            using var pen = new Pen(focus ? (primary ? TechTheme.TextPrimary : TechTheme.AccentPink)
                : _hover ? TechTheme.BorderBright : TechTheme.BorderSubtle, focus ? 2 : 1);
            g.DrawPath(pen, path);
        }

        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        int inset = LogicalToDeviceUnits(4);
        var textRect = Rectangle.Inflate(ClientRectangle, -inset, 0);
        if (Glyph != LineIcon.None)
        {
            int size = LogicalToDeviceUnits(16);
            int gap = Text.Length == 0 ? 0 : LogicalToDeviceUnits(8);
            int label = Text.Length == 0 ? 0 : TextRenderer.MeasureText(g, Text, Font, Size.Empty, flags).Width;
            int x = Math.Max(inset, (Width - label - size - gap) / 2);
            IconPainter.Draw(g, Glyph, new Rectangle(x, (Height - size) / 2, size, size), ink);
            textRect.X = x + size + gap;
            textRect.Width = Width - textRect.X - inset;
        }
        if (Text.Length != 0 && textRect.Width > 0)
            TextRenderer.DrawText(g, Text, Font, textRect, ink,
                Glyph == LineIcon.None ? flags | TextFormatFlags.HorizontalCenter : flags);
    }
}

public sealed class TechCardPanel : Panel
{
    public int CornerRadius { get; set; } = 12;
    public Color CardBackColor { get; set; } = TechTheme.BgSurface;
    public Color CardBorderColor { get; set; } = TechTheme.BorderSubtle;

    public TechCardPanel()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.SupportsTransparentBackColor |
            ControlStyles.UserPaint,
            true);
        BackColor = Color.Transparent;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 1 || Height <= 1) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 1 || rect.Height <= 1) return;

        using var path = TechTheme.CreateRoundedRect(rect, LogicalToDeviceUnits(CornerRadius));
        using var fill = new SolidBrush(CardBackColor);
        using var pen = new Pen(CardBorderColor, 1f);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);
    }
}

public sealed class TechAddressBar : Control
{
    private readonly TextBox _inner;
    private bool _focused;

    public event EventHandler<string>? Submitted;

    [AllowNull]
    public override string Text
    {
        get => _inner?.Text ?? string.Empty;
        set
        {
            if (_inner is not null)
            {
                _inner.Text = value ?? string.Empty;
            }
        }
    }

    public string PlaceholderText
    {
        get => _inner?.PlaceholderText ?? string.Empty;
        set
        {
            if (_inner is not null)
            {
                _inner.PlaceholderText = value ?? string.Empty;
            }
        }
    }

    public TechAddressBar()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        Cursor = Cursors.IBeam;
        TabStop = false;

        _inner = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = TechTheme.BgInput,
            ForeColor = TechTheme.TextPrimary,
            AccessibleName = "B 站链接或 BV 号",
            Font = new Font("Microsoft YaHei UI", 9.5f),
            Anchor = AnchorStyles.Left | AnchorStyles.Right
        };

        _inner.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        _inner.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        _inner.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Submitted?.Invoke(this, _inner.Text);
            }
        };

        Controls.Add(_inner);
        Height = 32;
        LayoutInner();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        LayoutInner();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        _inner?.Focus();
    }

    private void LayoutInner()
    {
        if (_inner is null) return;
        int h = _inner.PreferredHeight;
        int y = Math.Max(2, (Height - h) / 2);
        _inner.Bounds = new Rectangle(LogicalToDeviceUnits(36), y, Math.Max(1, Width - LogicalToDeviceUnits(48)), h);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 1 || Height <= 1) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (rect.Width <= 1 || rect.Height <= 1) return;

        using var path = TechTheme.CreateRoundedRect(rect, LogicalToDeviceUnits(8));
        using var fill = new SolidBrush(TechTheme.BgInput);
        using var pen = new Pen(_focused ? TechTheme.AccentPink : TechTheme.BorderSubtle, _focused ? 1.4f : 1f);
        g.FillPath(fill, path);
        g.DrawPath(pen, path);

        int size = LogicalToDeviceUnits(16);
        IconPainter.Draw(g, LineIcon.Link, new Rectangle(LogicalToDeviceUnits(12), (Height - size) / 2, size, size),
            _focused ? TechTheme.AccentPink : TechTheme.TextMuted);
    }
}

public sealed class TechSlider : Control
{
    private int _minimum = 40;
    private int _maximum = 100;
    private int _value = 100;
    private bool _dragging;

    public event EventHandler? ValueChanged;

    public int Minimum
    {
        get => _minimum;
        set { _minimum = value; Invalidate(); }
    }

    public int Maximum
    {
        get => _maximum;
        set { _maximum = value; Invalidate(); }
    }

    public int Value
    {
        get => _value;
        set
        {
            int clamped = Math.Clamp(value, _minimum, _maximum);
            if (clamped != _value)
            {
                _value = clamped;
                Invalidate();
                ValueChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    public TechSlider()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.Slider;
        Height = 28;
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Left or Keys.Right or Keys.Up or Keys.Down || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Left or Keys.Down: Value--; break;
            case Keys.Right or Keys.Up: Value++; break;
            case Keys.Home: Value = Minimum; break;
            case Keys.End: Value = Maximum; break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _dragging = true;
            UpdateFromMouse(e.X);
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_dragging)
        {
            UpdateFromMouse(e.X);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false;
    }

    private void UpdateFromMouse(int x)
    {
        int pad = LogicalToDeviceUnits(12);
        int trackW = Math.Max(1, Width - pad * 2);
        double ratio = Math.Clamp((x - pad) / (double)trackW, 0.0, 1.0);
        Value = (int)Math.Round(_minimum + ratio * (_maximum - _minimum));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 1 || Height <= 1) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        int pad = LogicalToDeviceUnits(12);
        int trackH = LogicalToDeviceUnits(4);
        int trackY = (Height - trackH) / 2;
        int trackW = Math.Max(1, Width - pad * 2);

        var trackRect = new RectangleF(pad, trackY, trackW, trackH);
        using (var trackPath = TechTheme.CreateRoundedRect(trackRect, 3f))
        using (var trackBrush = new SolidBrush(TechTheme.BorderBright))
        {
            g.FillPath(trackBrush, trackPath);
        }

        float ratio = _maximum > _minimum ? (_value - _minimum) / (float)(_maximum - _minimum) : 0f;
        float fillW = Math.Max(6f, trackW * ratio);
        var fillRect = new RectangleF(pad, trackY, fillW, trackH);
        using (var fillPath = TechTheme.CreateRoundedRect(fillRect, 3f))
        using (var fillBrush = new SolidBrush(TechTheme.AccentPink))
        {
            g.FillPath(fillBrush, fillPath);
        }

        float thumbX = pad + trackW * ratio;
        float thumbR = LogicalToDeviceUnits(7);
        var thumbRect = new RectangleF(thumbX - thumbR, Height / 2f - thumbR, thumbR * 2, thumbR * 2);
        if (Focused && ShowFocusCues)
        {
            using var focusPen = new Pen(TechTheme.AccentPink, 1.5f);
            float gap = LogicalToDeviceUnits(3);
            g.DrawEllipse(focusPen, RectangleF.Inflate(thumbRect, gap, gap));
        }
        using var thumbBrush = new SolidBrush(TechTheme.TextPrimary);
        g.FillEllipse(thumbBrush, thumbRect);
    }
}

public sealed class TechProgressBar : Control
{
    private int _percent;

    public int Percent
    {
        get => _percent;
        set
        {
            int clamped = Math.Clamp(value, 0, 100);
            if (clamped != _percent)
            {
                _percent = clamped;
                Invalidate();
            }
        }
    }

    public TechProgressBar()
    {
        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw |
            ControlStyles.UserPaint,
            true);
        TabStop = false;
        Height = 8;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        if (Width <= 1 || Height <= 1) return;

        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var rect = new RectangleF(0, 0, Width, Height);
        using (var bgPath = TechTheme.CreateRoundedRect(rect, Height / 2f))
        using (var bgBrush = new SolidBrush(TechTheme.BorderBright))
        {
            g.FillPath(bgBrush, bgPath);
        }

        if (_percent > 0)
        {
            float w = Math.Max(Height, Width * (_percent / 100f));
            var fillRect = new RectangleF(0, 0, w, Height);
            using var fillPath = TechTheme.CreateRoundedRect(fillRect, Height / 2f);
            using var fillBrush = new SolidBrush(TechTheme.AccentPink);
            g.FillPath(fillBrush, fillPath);
        }
    }
}

public sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColorTable())
    {
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.TextFormat.HasFlag(TextFormatFlags.Right) ? TechTheme.TextMuted : TechTheme.TextPrimary;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        int y = e.Item.Height / 2;
        using var pen = new Pen(TechTheme.BorderSubtle);
        e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => TechTheme.BgSurface;
        public override Color MenuBorder => TechTheme.BorderBright;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => TechTheme.BgSurfaceHover;
        public override Color MenuItemSelectedGradientBegin => TechTheme.BgSurfaceHover;
        public override Color MenuItemSelectedGradientEnd => TechTheme.BgSurfaceHover;
        public override Color ImageMarginGradientBegin => TechTheme.BgSurface;
        public override Color ImageMarginGradientMiddle => TechTheme.BgSurface;
        public override Color ImageMarginGradientEnd => TechTheme.BgSurface;
    }
}
