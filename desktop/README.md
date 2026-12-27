# BiliGamePiP 2.0 · Windows x64

主分支的客户端位于 `desktop/`。Rust 负责窗口、全局热键、设置和更新。Svelte 5 与 TypeScript 绘制本地工具栏和设置页。Tauri 2 在同一个窗口中放置两个独立的 WebView2 视图。B 站页面没有桌面命令权限，切换置顶时保留同一个播放页面。

## 安装

打开 [最新正式版](https://github.com/r8c1/BiliGamePiP/releases/latest)，下载 `BiliGamePiP-Setup-*.exe` 安装，或解压 `BiliGamePiP-*-windows-x64-portable.zip` 运行 `biligamepip.exe`。免安装版需要 WebView2 运行时。两份文件的校验值在 `SHA256SUMS.txt` 中。

安装时请先退出旧版。自 2.0.1 起，Windows 安装器在用户点击安装后检查 1.4 的 Inno Setup 注册信息，先备份当前用户设置，再调用已验证的旧版卸载程序。旧版按整台电脑安装，卸载时可能需要 Windows 管理员确认。若旧版仍在运行、备份失败或卸载取消，安装会停止。请按提示处理后重新安装。免安装版不会卸载任何程序。

首次启动优先使用 `%LOCALAPPDATA%\io.github.r8c1.biligamepip\settings.json`，其次是同目录的备份 `settings.v1.4.json`，最后是原来的 `%LOCALAPPDATA%\BiliGamePiP\settings.json`。保留原文件，登录 Cookie 不迁移。安装版和免安装版共用 2.x 的配置。

安装器脚本位于 [src-tauri/windows](src-tauri/windows)。更新插图后，在 desktop 目录运行 `node scripts/installer-art.mjs` 重新生成两张位图。Windows 工作流在一次性构建机上安装经 SHA-256 核验的 1.4.0，检查取消、备份失败、自动卸载、保留设置和重复安装。

在地址栏粘贴 B 站链接、b23.tv 短链接或 BV 号，回车打开。小窗顶部可拖动，鼠标移出后工具栏收起。左键点托盘图标可解除穿透并返回选片，右键可控制播放和退出。

| 默认按键 | 操作 |
| --- | --- |
| Num7 / Num9 | 快退 / 快进，长按连续操作 |
| Num8 | 播放或暂停 |
| Num0 | 开关鼠标穿透，选片时直接进入穿透小窗 |
| Num. | 切换置顶小窗 |

使用小键盘时开启 Num Lock。打开设置时暂停全局热键，保存、取消或关闭后恢复。点击键位可录制新组合，Delete 清除，Esc 取消。设置支持 1 至 60 秒步长、35% 至 100% 不透明度和跟随系统、浅色、深色三种外观。直播不支持快进或快退。

## 在 Windows 上构建

安装 Visual Studio C++ 桌面开发工具、Windows SDK、Rust stable MSVC、Node.js 24 和 Microsoft Edge WebView2。下列命令在仓库的 desktop 目录执行。

```powershell
npm ci
npm run tauri -- dev
```

构建和验证使用以下命令。

```powershell
npm run build
npx playwright install chromium --only-shell
npm test
cargo fmt --manifest-path src-tauri/Cargo.toml --check
cargo clippy --manifest-path src-tauri/Cargo.toml --locked --all-targets --features custom-protocol -- -D warnings
cargo test --manifest-path src-tauri/Cargo.toml --locked
npm run tauri -- build --ci --bundles nsis -- --locked
```

安装程序输出到 `src-tauri/target/release/bundle/nsis/`。退出已运行的 2.0 后，用 `biligamepip.exe --smoke-test` 检查打包后的前端握手、小窗、穿透、恢复与设置窗口。该模式加载本地页面，跳过线上检查和全局快捷键注册。退出码 0 表示通过。非零退出码对应 src-tauri/src/smoke.rs 中的失败步骤。

Playwright 使用独立的桌面接口模拟和播放器页面，覆盖工具栏、改键、进度边界和动态直播容器。发布前仍需在 Windows 真机检查登录、弹幕、不同 DPI 显示器间拖动、游戏内热键和鼠标穿透。建议使用无边框窗口游戏。

## 更新和发布

[Windows 2.x 工作流](../.github/workflows/desktop-windows.yml) 在 main 上构建并测试客户端，上传安装包、免安装 ZIP 和校验值。发布时使用通过测试的提交和对应构建产物。1.4 的代码和工作流见 [legacy/1.4 分支](https://github.com/r8c1/BiliGamePiP/tree/legacy/1.4)。从 1.x 升级请用完整安装程序，切勿用 1.x 的补丁包覆盖。

客户端默认通过 GitHub Releases 检查稳定版，允许跳过更新和手动打开发布页。只有在构建时设置 `BGP_UPDATER_PUBLIC_KEY` 并提供匹配版本的 `latest.json` 时才显示安装操作。Tauri updater 会校验包签名。正式启用前需在受信任的发布环境配置独立签名密钥、生成签名更新包及清单，并在旧版和新版间实测。不要把私钥放进仓库或测试构建。
