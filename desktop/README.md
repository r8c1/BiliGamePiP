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

### 2.0.3 操作与恢复

- “试按”只匹配当前草稿中的键位，不控制播放器。保存时会检查 Windows 热键占用。新增常用单键绑定时需勾选确认。重复打开设置会保留未保存的修改。
- 输入地址有误时，点击提示可以继续修改，按 Esc 恢复当前网址。
- 开启穿透时会提示可用的解锁键和托盘入口。切换失败时会尝试恢复选片窗口，仍无法操作时可左键点托盘重试。
- 播放控制会核对播放状态与进度。小窗会等待延迟加载的播放器，无法识别时会提示返回选片。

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

2.0.2 起，安装版读取 GitHub 最新正式版的 `latest.json`，通过 Tauri updater 校验 NSIS 安装包和签名中的版本号，安装完成后自动重启。免安装版保留发布页入口。2.0.0 和 2.0.1 需要手动安装一次。Windows CI 用独立临时密钥和本地服务测试损坏的下载、签名版本不符，以及候选版更新到实际发布包和自动重启。

正式版由发布者在本地签名。配置中的公钥和签名私钥必须配套，请单独加密备份私钥，切勿上传到仓库、构建产物或 Release。不要随意替换公钥，已有客户端只信任内置公钥。

1. 下载并核对通过测试的 Windows 构建产物，解压到 `publish/<版本号>/`。
2. 在 `desktop` 目录运行 `node scripts/sign-update.mjs ../publish/<版本号>`。默认使用 `~/.tauri/biligamepip-updater.key` 和对应的 `.pub` 文件，也可以通过 `TAURI_SIGNING_PRIVATE_KEY_PATH` 和 `TAURI_SIGNING_PRIVATE_KEY_PASSWORD` 指定密钥位置和密码。
3. 将原始安装包、免安装 ZIP、`SHA256SUMS.txt`、安装包的 `.sig` 和 `latest.json` 一起发布到同一 GitHub 正式版本。检查最新清单的 `windows-x86_64` 地址、版本和签名与安装包一致。更新签名与 Windows Authenticode 代码签名相互独立。
