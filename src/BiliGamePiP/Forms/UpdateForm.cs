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

        Text = "发现新版本 - BiliGamePiP";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.Dpi;
        BackColor = TechTheme.BgWindow;
        ForeColor = TechTheme.TextPrimary;
        Font = new Font("Microsoft YaHei UI", 9.5f);
        ClientSize = new Size(512, 404);

        var root = new Panel
        {
            Dock = DockStyle.Fill
        };

        var header = new Label
        {
            Text = $"✨ 发现新版本 {_info.TagName}",
            Font = new Font("Microsoft YaHei UI", 13.5f, FontStyle.Bold),
            ForeColor = TechTheme.TextPrimary,
            AutoSize = true,
            Location = new Point(22, 16)
        };

        string sizeText = _useFastPatch
            ? FormatBytes(_info.PatchSizeBytes)
            : FormatBytes(_info.InstallerSizeBytes);
        string modeDesc = _useFastPatch
            ? $"⚡ 极速增量热更新（仅 {sizeText} · 免向导自动重启）"
            : $"📦 完整安装包升级（{sizeText}）";

        var subHeader = new Label
        {
            Text = $"{UpdateService.CurrentVersionText}  →  {_info.TagName}   {modeDesc}",
            Font = new Font("Microsoft YaHei UI", 8.8f),
            ForeColor = _useFastPatch ? TechTheme.AccentCyan : TechTheme.AccentPink,
            AutoSize = true,
            Location = new Point(24, 46)
        };

        _btnRoute = new TechButton
        {
            Text = "⚡ 线路：自动优选加速",
            Variant = TechButtonVariant.CyanAccent,
            Font = new Font("Microsoft YaHei UI", 8.3f),
            Size = new Size(164, 26),
            Location = new Point(326, 18),
            CornerRadius = 13
        };
        _btnRoute.Click += (_, _) =>
        {
            _routeMode = _routeMode == DownloadRouteMode.AutoMirror
                ? DownloadRouteMode.DirectGitHub
                : DownloadRouteMode.AutoMirror;
            _btnRoute.Text = _routeMode == DownloadRouteMode.AutoMirror
                ? "⚡ 线路：自动优选加速"
                : "🌐 线路：GitHub 直连";
        };

        var notesCard = new TechCardPanel
        {
            Location = new Point(22, 76),
            Size = new Size(468, 200),
            Padding = new Padding(12)
        };

        var notesBox = new TextBox
        {
            Multiline = true,
            ReadOnly = true,
            TabStop = false,
            ScrollBars = ScrollBars.Vertical,
            BorderStyle = BorderStyle.None,
            BackColor = TechTheme.BgSurface,
            ForeColor = TechTheme.TextSecondary,
            Font = new Font("Microsoft YaHei UI", 9f),
            Dock = DockStyle.Fill,
            Text = string.IsNullOrWhiteSpace(_info.ReleaseNotes)
                ? "本次更新包含功能优化与问题修复，建议立即升级。"
                : _info.ReleaseNotes.Replace("\n", "\r\n")
        };
        notesCard.Controls.Add(notesBox);

        _statusLabel = new Label
        {
            Text = _useFastPatch
                ? "将优先走国内加速镜像下载极速补丁，并强制校验 SHA-256 完整性。"
                : "将优先走加速镜像下载安装包，并强制校验 SHA-256 完整性。",
            Font = new Font("Microsoft YaHei UI", 8.5f),
            ForeColor = TechTheme.TextSecondary,
            Location = new Point(22, 286),
            Size = new Size(468, 22)
        };

        _progressBar = new TechProgressBar
        {
            Location = new Point(22, 314),
            Size = new Size(468, 10),
            Visible = false
        };

        bool canDownload = _useFastPatch || !string.IsNullOrWhiteSpace(_info.InstallerDownloadUrl);
        _btnInstall = new TechButton
        {
            Text = _useFastPatch ? "⚡ 一键极速更新" : "⬇ 一键下载并安装",
            Variant = TechButtonVariant.PrimaryGradient,
            Font = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold),
            Size = new Size(156, 36),
            Location = new Point(334, 344),
            Enabled = canDownload
        };
        _btnInstall.Click += async (_, _) => await StartUpdateAsync();

        _btnBrowser = new TechButton
        {
            Text = "浏览器下载",
            Variant = TechButtonVariant.CyanAccent,
            Size = new Size(106, 36),
            Location = new Point(218, 344)
        };
        _btnBrowser.Click += (_, _) =>
        {
            OpenUrl(_info.ReleasePageUrl);
            Close();
        };

        _btnSkip = new TechButton
        {
            Text = "跳过此版本",
            Variant = TechButtonVariant.Ghost,
            Size = new Size(104, 36),
            Location = new Point(22, 344)
        };
        _btnSkip.Click += (_, _) =>
        {
            SkipThisVersion = true;
            Close();
        };

        root.Controls.Add(header);
        root.Controls.Add(_btnRoute);
        root.Controls.Add(subHeader);
        root.Controls.Add(notesCard);
        root.Controls.Add(_statusLabel);
        root.Controls.Add(_progressBar);
        root.Controls.Add(_btnSkip);
        root.Controls.Add(_btnBrowser);
        root.Controls.Add(_btnInstall);
        Controls.Add(root);

        Shown += (_, _) => ActiveControl = null;
        FormClosing += (_, _) => _cts?.Cancel();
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
        _statusLabel.ForeColor = TechTheme.AccentCyan;
        _statusLabel.Text = "正在优选高速下载线路...";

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
                _statusLabel.Text = "校验通过，正在应用增量更新并重启软件...";

                UpdateService.ApplyPatchAndLaunchRestart(zipPath, _info.Version);
                LaunchInstallerAndExit = true;
                Close();
            }
            else
            {
                string installerPath = await UpdateService.DownloadInstallerAsync(_info, _routeMode, progress, _cts.Token);
                _progressBar.Percent = 100;
                _statusLabel.Text = "校验通过，正在启动安装向导...";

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
            _statusLabel.ForeColor = TechTheme.AccentPink;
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
