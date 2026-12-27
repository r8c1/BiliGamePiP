using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using BiliGamePiP.Controls;
using BiliGamePiP.Native;
using BiliGamePiP.Services;

namespace BiliGamePiP.Forms;

public sealed class UpdateForm : Form
{
    private readonly UpdateInfo _info;
    private readonly bool _useFastPatch;
    private readonly TechProgressBar _progressBar;
    private readonly Label _statusLabel;
    private readonly TechButton _btnRoute;
    private readonly TechButton _btnInstall;
    private readonly TechButton _btnBrowser;
    private readonly TechButton _btnSkip;

    private DownloadRouteMode _routeMode = DownloadRouteMode.AutoMirror;
    private CancellationTokenSource? _cts;

    public bool SkipThisVersion { get; private set; }
    public bool LaunchInstallerAndExit { get; private set; }

    public UpdateForm(UpdateInfo info)
    {
        _info = info;
        _useFastPatch = info.CanUseFastPatch;

        SuspendLayout();
        Text = "BiliGamePiP 更新";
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
        ClientSize = new Size(536, 456);

        var header = new Label
        {
            Text = $"更新至 {_info.TagName}",
            Font = new Font("Microsoft YaHei UI", 15f, FontStyle.Bold),
            Bounds = new Rectangle(24, 16, 312, 32),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        string package = _useFastPatch
            ? $"增量补丁 · {FormatBytes(_info.PatchSizeBytes)} · 更新后自动重启"
            : $"完整安装包 · {FormatBytes(_info.InstallerSizeBytes)}";
        var subHeader = new Label
        {
            Text = $"当前版本 {UpdateService.CurrentVersionText}  ·  {package}",
            Bounds = new Rectangle(24, 52, 488, 24),
            ForeColor = TechTheme.TextSecondary,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };

        _btnRoute = new TechButton
        {
            Glyph = LineIcon.Route,
            Bounds = new Rectangle(344, 16, 168, 32)
        };
        _btnRoute.Click += (_, _) =>
        {
            _routeMode = _routeMode == DownloadRouteMode.AutoMirror
                ? DownloadRouteMode.DirectGitHub
                : DownloadRouteMode.AutoMirror;
            DisplayRoute();
        };

        var notesCard = new TechCardPanel
        {
            Bounds = new Rectangle(24, 92, 488, 208),
            Padding = new Padding(16)
        };
        var notesBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            TabStop = false,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = TechTheme.BgSurface,
            ForeColor = TechTheme.TextPrimary,
            AccessibleName = "更新说明",
            Dock = DockStyle.Fill,
            Text = string.IsNullOrWhiteSpace(_info.ReleaseNotes)
                ? "此版本未提供更新说明。"
                : _info.ReleaseNotes.ReplaceLineEndings()
        };
        notesCard.Controls.Add(notesBox);

        _statusLabel = new Label
        {
            ForeColor = TechTheme.TextSecondary,
            Bounds = new Rectangle(24, 312, 488, 44),
            TextAlign = ContentAlignment.MiddleLeft,
            UseMnemonic = false,
            AutoEllipsis = true
        };
        _progressBar = new TechProgressBar
        {
            Bounds = new Rectangle(24, 364, 488, 8),
            Visible = false
        };
        DisplayRoute();

        _btnInstall = new TechButton
        {
            Text = _useFastPatch ? "更新并重启" : "下载并安装",
            Variant = TechButtonVariant.Primary,
            Bounds = new Rectangle(380, 396, 132, 36),
            Enabled = _useFastPatch || !string.IsNullOrWhiteSpace(_info.InstallerDownloadUrl)
        };
        _btnInstall.Click += async (_, _) => await StartUpdateAsync();

        _btnBrowser = new TechButton
        {
            Text = "浏览器下载",
            Bounds = new Rectangle(260, 396, 112, 36)
        };
        _btnBrowser.Click += (_, _) =>
        {
            OpenUrl(_info.ReleasePageUrl);
            Close();
        };

        _btnSkip = new TechButton
        {
            Text = "跳过此版本",
            Variant = TechButtonVariant.Quiet,
            Bounds = new Rectangle(24, 396, 100, 36)
        };
        _btnSkip.Click += (_, _) =>
        {
            SkipThisVersion = true;
            Close();
        };

        Controls.AddRange([header, _btnRoute, subHeader, notesCard, _statusLabel,
            _progressBar, _btnSkip, _btnBrowser, _btnInstall]);
        Shown += (_, _) => ActiveControl = null;
        FormClosing += (_, _) => _cts?.Cancel();
        ResumeLayout(true);
    }

    private void DisplayRoute()
    {
        bool direct = _routeMode == DownloadRouteMode.DirectGitHub;
        bool canVerify = !string.IsNullOrWhiteSpace(_useFastPatch ? _info.PatchSha256 : _info.InstallerSha256);
        _btnRoute.Text = direct ? "线路 · GitHub 直连" : "线路 · 自动选择";
        _statusLabel.ForeColor = TechTheme.TextSecondary;
        _statusLabel.Text = !canVerify
            ? "此版本未提供校验值，将从 GitHub 直接下载。"
            : direct ? "从 GitHub 直接下载，完成后校验 SHA-256。"
                     : "优先使用镜像，连接失败时自动切换。下载后校验 SHA-256。";
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Win32.ApplyDarkWindowChrome(Handle, TechTheme.BgWindow, TechTheme.BorderSubtle);
    }

    private async Task StartUpdateAsync()
    {
        ActiveControl = null;
        _btnInstall.Enabled = false;
        _btnSkip.Enabled = false;
        _btnRoute.Enabled = false;
        _progressBar.Visible = true;
        _progressBar.Percent = 0;
        _statusLabel.ForeColor = TechTheme.TextPrimary;
        _statusLabel.Text = "正在连接下载线路…";

        _cts = new CancellationTokenSource();
        var progress = new Progress<DownloadProgress>(p =>
        {
            if (!string.IsNullOrWhiteSpace(p.PhaseMessage))
            {
                _statusLabel.Text = p.PhaseMessage;
                return;
            }

            string speedStr = p.BytesPerSecond > 0 ? $" · {FormatBytes((long)p.BytesPerSecond)}/s" : string.Empty;
            if (p.TotalBytes.HasValue && p.TotalBytes.Value > 0)
            {
                int pct = (int)Math.Clamp(p.BytesDownloaded * 100L / p.TotalBytes.Value, 0, 100);
                _progressBar.Percent = pct;
                _statusLabel.Text = $"[{p.RouteLabel}] {FormatBytes(p.BytesDownloaded)} / {FormatBytes(p.TotalBytes.Value)}{speedStr} ({pct}%)";
            }
            else
            {
                _statusLabel.Text = $"[{p.RouteLabel}] 已下载 {FormatBytes(p.BytesDownloaded)}{speedStr}";
            }
        });

        try
        {
            if (_useFastPatch)
            {
                string zipPath = await UpdateService.DownloadPatchAsync(_info, _routeMode, progress, _cts.Token);
                _progressBar.Percent = 100;
                _statusLabel.Text = "正在应用增量更新并重启…";

                UpdateService.ApplyPatchAndLaunchRestart(zipPath, _info.Version);
                LaunchInstallerAndExit = true;
                Close();
            }
            else
            {
                string installerPath = await UpdateService.DownloadInstallerAsync(_info, _routeMode, progress, _cts.Token);
                _progressBar.Percent = 100;
                _statusLabel.Text = "正在启动安装向导…";

                Process.Start(new ProcessStartInfo
                {
                    FileName = installerPath,
                    UseShellExecute = true
                });

                LaunchInstallerAndExit = true;
                Close();
            }
        }
        catch (OperationCanceledException)
        {
            // User closed dialog
        }
        catch (Exception ex)
        {
            _btnInstall.Enabled = true;
            _btnSkip.Enabled = true;
            _btnRoute.Enabled = true;
            _progressBar.Visible = false;
            _statusLabel.ForeColor = TechTheme.Error;
            _statusLabel.Text = $"更新失败：{ex.Message}";
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "未知大小";
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F0} KB";
        return $"{bytes / (1024.0 * 1024.0):F1} MB";
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
        }
    }
}
