using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using BiliGamePiP.Controls;
using BiliGamePiP.Models;
using BiliGamePiP.Native;
using BiliGamePiP.Services;

namespace BiliGamePiP.Forms;

public sealed class SettingsForm : Form
{
    private readonly AppSettings _working;
    private readonly Func<Task<bool>>? _onManualCheckUpdate;

    private readonly TextBox _txtSeekBack;
    private readonly TextBox _txtPlayPause;
    private readonly TextBox _txtSeekForward;
    private readonly TextBox _txtClickThrough;
    private readonly TextBox _txtMiniMode;
    private readonly Label _lblSeekValue;
    private readonly TechSlider _sliderOpacity;
    private readonly Label _lblOpacityValue;
    private readonly TechButton _btnCheckUpdate;
    private readonly Label _lblUpdateHint;

    public AppSettings ResultSettings => _working;

    public SettingsForm(AppSettings current, Func<Task<bool>>? onManualCheckUpdate = null)
    {
        _working = current.Clone();
        _onManualCheckUpdate = onManualCheckUpdate;

        SuspendLayout();
        Text = "BiliGamePiP 设置";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScroll = true;
        AutoScrollMargin = new Size(16, 16);
        BackColor = TechTheme.BgWindow;
        ForeColor = TechTheme.TextPrimary;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(536, 592);

        var title = new Label
        {
            Text = "设置",
            Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold),
            Bounds = new Rectangle(24, 16, 300, 32),
            TextAlign = ContentAlignment.MiddleLeft
        };
        _lblUpdateHint = new Label
        {
            Text = $"当前版本 {UpdateService.CurrentVersionText}",
            ForeColor = TechTheme.TextSecondary,
            Bounds = new Rectangle(24, 48, 352, 24),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        _btnCheckUpdate = new TechButton
        {
            Text = "检查更新",
            Glyph = LineIcon.Reload,
            Bounds = new Rectangle(396, 28, 116, 32)
        };
        _btnCheckUpdate.Click += async (_, _) => await RunUpdateCheckAsync();

        var hotkeyCard = new TechCardPanel { Bounds = new Rectangle(24, 88, 488, 256) };
        hotkeyCard.Controls.Add(SectionTitle("全局快捷键"));
        hotkeyCard.Controls.Add(new Label
        {
            Text = "选择按键框，再按下新组合键",
            Bounds = new Rectangle(200, 12, 272, 24),
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = TechTheme.TextSecondary,
            BackColor = Color.Transparent,
            Font = new Font("Microsoft YaHei UI", 9f)
        });

        _txtSeekBack = CreateHotkeyBox(() => _working.SeekBackward, v => _working.SeekBackward = v);
        _txtPlayPause = CreateHotkeyBox(() => _working.PlayPause, v => _working.PlayPause = v);
        _txtSeekForward = CreateHotkeyBox(() => _working.SeekForward, v => _working.SeekForward = v);
        _txtClickThrough = CreateHotkeyBox(() => _working.ToggleClickThrough, v => _working.ToggleClickThrough = v);
        _txtMiniMode = CreateHotkeyBox(() => _working.ToggleMiniMode, v => _working.ToggleMiniMode = v);

        AddHotkeyRow(hotkeyCard, 0, "后退", _txtSeekBack);
        AddHotkeyRow(hotkeyCard, 1, "播放或暂停", _txtPlayPause);
        AddHotkeyRow(hotkeyCard, 2, "快进", _txtSeekForward);
        AddHotkeyRow(hotkeyCard, 3, "切换鼠标穿透", _txtClickThrough);
        AddHotkeyRow(hotkeyCard, 4, "切换选片和置顶小窗", _txtMiniMode);

        var playCard = new TechCardPanel { Bounds = new Rectangle(24, 360, 488, 128) };
        playCard.Controls.Add(SectionTitle("播放与小窗"));
        var btnMinus = new TechButton
        {
            Glyph = LineIcon.Minus, AccessibleName = "减少 1 秒",
            Bounds = new Rectangle(328, 44, 32, 32)
        };
        _lblSeekValue = new Label
        {
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = Color.Transparent,
            Bounds = new Rectangle(360, 44, 80, 32)
        };
        var btnPlus = new TechButton
        {
            Glyph = LineIcon.Plus, AccessibleName = "增加 1 秒",
            Bounds = new Rectangle(440, 44, 32, 32)
        };
        void SetSeek(int seconds)
        {
            _working.SeekSeconds = Math.Clamp(seconds, 1, 60);
            _lblSeekValue.Text = $"{_working.SeekSeconds} 秒";
        }
        btnMinus.Click += (_, _) => SetSeek(_working.SeekSeconds - 1);
        btnPlus.Click += (_, _) => SetSeek(_working.SeekSeconds + 1);
        _sliderOpacity = new TechSlider
        {
            AccessibleName = "小窗不透明度",
            Minimum = 40,
            Maximum = 100,
            BackColor = TechTheme.BgSurface,
            Bounds = new Rectangle(240, 84, 180, 32)
        };
        _lblOpacityValue = new Label
        {
            TextAlign = ContentAlignment.MiddleRight,
            BackColor = Color.Transparent,
            Bounds = new Rectangle(420, 84, 52, 32)
        };
        _sliderOpacity.ValueChanged += (_, _) =>
        {
            _working.MiniOpacity = _sliderOpacity.Value / 100.0;
            _lblOpacityValue.Text = $"{_sliderOpacity.Value}%";
        };
        playCard.Controls.AddRange([
            RowLabel("每次快进或后退", 44), btnMinus, _lblSeekValue, btnPlus,
            RowLabel("小窗不透明度", 84), _sliderOpacity, _lblOpacityValue
        ]);

        var tipLabel = new Label
        {
            Text = "按 Backspace 清除快捷键。使用小键盘时，请开启 Num Lock。",
            ForeColor = TechTheme.TextSecondary,
            Font = new Font("Microsoft YaHei UI", 9f),
            Bounds = new Rectangle(24, 496, 488, 24),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var btnReset = new TechButton
        {
            Text = "恢复默认",
            Variant = TechButtonVariant.Quiet,
            Bounds = new Rectangle(24, 532, 88, 36)
        };
        btnReset.Click += (_, _) =>
        {
            var defaults = new AppSettings();
            _working.SeekBackward = defaults.SeekBackward;
            _working.PlayPause = defaults.PlayPause;
            _working.SeekForward = defaults.SeekForward;
            _working.ToggleClickThrough = defaults.ToggleClickThrough;
            _working.ToggleMiniMode = defaults.ToggleMiniMode;
            _working.SeekSeconds = defaults.SeekSeconds;
            _working.MiniOpacity = defaults.MiniOpacity;
            RefreshFields();
        };
        var btnCancel = new TechButton
        {
            Text = "取消",
            Bounds = new Rectangle(304, 532, 88, 36),
            DialogResult = DialogResult.Cancel
        };
        var btnSave = new TechButton
        {
            Text = "保存并应用",
            Variant = TechButtonVariant.Primary,
            Bounds = new Rectangle(400, 532, 112, 36),
            DialogResult = DialogResult.OK
        };
        Controls.AddRange([title, _lblUpdateHint, _btnCheckUpdate, hotkeyCard, playCard,
            tipLabel, btnReset, btnCancel, btnSave]);

        Shown += (_, _) => ActiveControl = null;
        MouseDown += (_, _) => ActiveControl = null;
        hotkeyCard.MouseDown += (_, _) => ActiveControl = null;
        playCard.MouseDown += (_, _) => ActiveControl = null;
        RefreshFields();
        ResumeLayout(true);
    }

    private static Label SectionTitle(string text) => new()
    {
        Text = text,
        BackColor = Color.Transparent,
        Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold),
        Bounds = new Rectangle(16, 12, 176, 24),
        TextAlign = ContentAlignment.MiddleLeft
    };

    private static Label RowLabel(string text, int y) => new()
    {
        Text = text,
        BackColor = Color.Transparent,
        Bounds = new Rectangle(16, y, 212, 32),
        TextAlign = ContentAlignment.MiddleLeft
    };

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Win32.ApplyDarkWindowChrome(Handle, TechTheme.BgWindow, TechTheme.BorderSubtle);
    }

    private async Task RunUpdateCheckAsync()
    {
        // 先释放按钮焦点再禁用，防止 WinForms 自动把焦点顺延到第一个快捷键输入框
        ActiveControl = null;
        _btnCheckUpdate.Enabled = false;
        _lblUpdateHint.ForeColor = TechTheme.TextSecondary;
        _lblUpdateHint.Text = "正在检查更新…";
        try
        {
            bool found = _onManualCheckUpdate is not null
                ? await _onManualCheckUpdate()
                : await UpdateService.CheckForUpdateAsync() is not null;
            if (IsDisposed) return;
            _lblUpdateHint.ForeColor = found ? TechTheme.AccentPink : TechTheme.TextSecondary;
            _lblUpdateHint.Text = found ? "有新版本可用" : $"未发现更新 · {UpdateService.CurrentVersionText}";
        }
        finally
        {
            if (!IsDisposed) _btnCheckUpdate.Enabled = true;
        }
    }

    private void RefreshFields()
    {
        _txtSeekBack.Text = _working.SeekBackward.ToDisplayString();
        _txtPlayPause.Text = _working.PlayPause.ToDisplayString();
        _txtSeekForward.Text = _working.SeekForward.ToDisplayString();
        _txtClickThrough.Text = _working.ToggleClickThrough.ToDisplayString();
        _txtMiniMode.Text = _working.ToggleMiniMode.ToDisplayString();
        _lblSeekValue.Text = $"{Math.Clamp(_working.SeekSeconds, 1, 60)} 秒";
        _sliderOpacity.Value = Math.Clamp((int)Math.Round(_working.MiniOpacity * 100), 40, 100);
        _lblOpacityValue.Text = $"{_sliderOpacity.Value}%";
    }

    private static void AddHotkeyRow(Control card, int index, string labelText, TextBox box)
    {
        int y = 48 + index * 40;
        var wrap = new TechCardPanel
        {
            Bounds = new Rectangle(240, y, 232, 32),
            CornerRadius = 8,
            CardBackColor = TechTheme.BgSurfaceHover,
            CardBorderColor = TechTheme.BorderBright,
            Cursor = Cursors.Hand
        };
        box.AccessibleName = labelText;
        box.Bounds = new Rectangle(8, (32 - box.PreferredHeight) / 2, 216, box.PreferredHeight);
        wrap.Click += (_, _) => box.Focus();
        void SetRecording(bool recording)
        {
            wrap.CardBorderColor = recording ? TechTheme.AccentPink : TechTheme.BorderBright;
            wrap.CardBackColor = recording ? TechTheme.BgInput : TechTheme.BgSurfaceHover;
            box.BackColor = wrap.CardBackColor;
            wrap.Invalidate();
        }
        box.Enter += (_, _) => SetRecording(true);
        box.Leave += (_, _) => SetRecording(false);
        wrap.Controls.Add(box);
        card.Controls.Add(RowLabel(labelText, y));
        card.Controls.Add(wrap);
    }

    private TextBox CreateHotkeyBox(Func<HotkeyBinding> getter, Action<HotkeyBinding> setter)
    {
        var box = new TextBox
        {
            ReadOnly = true,
            TabStop = true,
            BorderStyle = BorderStyle.None,
            TextAlign = HorizontalAlignment.Center,
            BackColor = TechTheme.BgSurfaceHover,
            ForeColor = TechTheme.TextPrimary,
            Font = new Font("Microsoft YaHei UI", 9.5f),
            Cursor = Cursors.Hand
        };

        box.Enter += (_, _) =>
        {
            box.ForeColor = TechTheme.AccentPink;
            box.Text = "请按键…";
        };

        box.Leave += (_, _) =>
        {
            box.ForeColor = TechTheme.TextPrimary;
            box.Text = getter().ToDisplayString();
        };

        box.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true;
            e.Handled = true;

            if (e.KeyCode == Keys.Escape)
            {
                box.Text = getter().ToDisplayString();
                ActiveControl = null;
                return;
            }

            if (e.KeyCode is Keys.Back or Keys.Delete)
            {
                setter(new HotkeyBinding());
                box.Text = "未设置";
                return;
            }

            if (e.KeyCode is Keys.ControlKey or Keys.ShiftKey or Keys.Menu or Keys.LWin or Keys.RWin)
            {
                return;
            }

            uint mods = Win32.MOD_NONE;
            if (e.Control) mods |= Win32.MOD_CONTROL;
            if (e.Alt) mods |= Win32.MOD_ALT;
            if (e.Shift) mods |= Win32.MOD_SHIFT;

            var binding = new HotkeyBinding(mods, e.KeyCode);
            setter(binding);
            box.Text = binding.ToDisplayString();
        };

        return box;
    }
}
