<div align="center">
  <img src="docs/assets/logo.png" alt="BiliGamePiP Logo" width="112" height="112" />
  <h1>BiliGamePiP</h1>
  <p><strong>玩游戏时，不切屏掌控 B 站置顶小窗</strong></p>
  <p>专为《原神》《明日方舟：终末地》等 Windows 游戏玩家打造的 B 站独立置顶小窗 + 全局快捷键工具</p>

  <p>
    <a href="https://r8c1.github.io/BiliGamePiP/">
      <img src="https://img.shields.io/badge/%E4%BA%A7%E5%93%81%E5%AE%98%E7%BD%91-BiliGamePiP-fb7299?style=for-the-badge&logo=googlechrome&logoColor=white" alt="产品官网" />
    </a>
    <a href="https://github.com/r8c1/BiliGamePiP/releases/latest">
      <img src="https://img.shields.io/github/v/release/r8c1/BiliGamePiP?style=for-the-badge&color=38bdf8&label=%E6%9C%80%E6%96%B0%E7%89%88%E6%9C%AC" alt="最新版本" />
    </a>
    <a href="https://github.com/r8c1/BiliGamePiP/releases">
      <img src="https://img.shields.io/github/downloads/r8c1/BiliGamePiP/total?style=for-the-badge&color=22c55e&label=%E6%80%BB%E4%B8%8B%E8%BD%BD%E9%87%8F" alt="总下载量" />
    </a>
    <a href="LICENSE">
      <img src="https://img.shields.io/badge/License-MIT-8b5cf6?style=for-the-badge" alt="MIT License" />
    </a>
  </p>

  <p>
    <a href="https://github.com/r8c1/BiliGamePiP/releases/latest"><strong>⬇ 前往 Releases 下载 Windows 安装包</strong></a>
    &nbsp;·&nbsp;
    <a href="https://r8c1.github.io/BiliGamePiP/"><strong>🌐 访问官方介绍页</strong></a>
    &nbsp;·&nbsp;
    <a href="https://github.com/r8c1/BiliGamePiP/issues"><strong>💬 反馈建议 / Bug</strong></a>
  </p>
</div>

---

## Windows 2.0

BiliGamePiP 2.0 使用 Rust、Tauri 2 和 Svelte 5，支持 Windows 10 / 11 x64。通过 WebView2 打开 B 站，在选片页和置顶小窗之间切换时继续播放当前视频。窄窗口会收起工具栏文字，鼠标移出小窗后会隐藏工具栏。

## 安装和升级

从 [GitHub Releases](https://github.com/r8c1/BiliGamePiP/releases/latest) 选择一个版本下载。

| 文件 | 用途 |
| --- | --- |
| `BiliGamePiP-Setup-*.exe` | 安装到当前 Windows 用户目录 |
| `BiliGamePiP-*-windows-x64-portable.zip` | 免安装版，解压后运行 `biligamepip.exe`，需要 WebView2 运行时 |
| `SHA256SUMS.txt` | 核对安装包和免安装 ZIP 的 SHA-256 |

从 **1.4** 升级时，在设置中选择“检查更新 → 下载并安装”。也可退出旧版后直接运行 2.0.1 或更高版本的安装包。安装器会备份当前用户的设置并自动卸载已注册的 1.4，卸载时可能需要确认 Windows 管理员权限。首次启动会导入快捷键、小窗位置和上次网址等设置。已有的 2.x 设置优先保留，B 站账号需要重新登录。如需回退，可下载 [1.4.0](https://github.com/r8c1/BiliGamePiP/releases/tag/v1.4.0)。

从 **2.0.0、2.0.1 或 Beta 1** 升级时，退出客户端后手动运行一次 [最新安装包](https://github.com/r8c1/BiliGamePiP/releases/latest)，原有设置会保留。如果电脑上仍有 1.4，安装器也会将其卸载。

**2.0.2 起的安装版** 可在“设置 → 版本更新 → 检查更新”中选择“更新并重启”。下载过程中可以取消，签名和版本验证通过后才会启动安装。免安装版请下载新版 ZIP 并解压，不会自动安装或卸载程序。

## 使用

1. 粘贴 B 站链接或 BV 号，打开视频后点击“置顶小窗”。
2. 拖动顶栏调整位置，在设置里调整不透明度。若小窗被游戏遮住，尝试将游戏切换为无边框窗口。
3. 开启 Num Lock，使用小键盘控制播放。没有小键盘时，可在设置里录制其他组合键。

| 快捷键 | 操作 |
| --- | --- |
| `Num7` / `Num9` | 快退 / 快进，默认 5 秒，支持长按。直播不支持跳转 |
| `Num8` | 播放或暂停 |
| `Num0` | 开关鼠标穿透，开启后点击会落在小窗背后 |
| `Num.` | 切换置顶小窗和选片页 |

忘记解锁键时，左键点击系统托盘图标即可解除穿透并返回选片。右键菜单可以打开设置或退出。

**2.0.3 快捷键排查**　打开设置时全局快捷键会暂停。点击“试按”可检查当前键位对应的操作，试按不会控制视频。标有“已占用”的组合需要更换或清除。单独使用字母、主键盘数字或空格等常用键时，请确认不会影响游戏或打字，再勾选确认并保存。

## 开发

主分支的 Windows 客户端位于 [desktop/](desktop/)。请参阅 [构建和测试说明](desktop/README.md) 及 [Windows 构建记录](https://github.com/r8c1/BiliGamePiP/actions/workflows/desktop-windows.yml)。1.4 的源码、安装脚本和构建流程保存在 [legacy/1.4 分支](https://github.com/r8c1/BiliGamePiP/tree/legacy/1.4)。

[MIT 开源协议](LICENSE)
