use crate::{
    hotkeys::{lock_notice, Hotkeys},
    model::{self, Binding, Bounds, Mode, Preferences, Settings},
    native::{self, Result as DesktopResult},
};
use serde::Serialize;
use std::{path::PathBuf, sync::Mutex, time::Duration};
use tauri::{
    menu::{Menu, MenuItem, PredefinedMenuItem},
    tray::{MouseButton, MouseButtonState, TrayIconBuilder, TrayIconEvent},
    webview::{NewWindowResponse, PageLoadEvent},
    App, AppHandle, Emitter, EventTarget, LogicalPosition, LogicalSize, Manager, Webview,
    WebviewBuilder, WebviewUrl, WebviewWindowBuilder, Window, WindowBuilder, WindowEvent,
};
use url::Url;

struct Session {
    settings: Settings,
    mode: Mode,
    hover: bool,
    normal: Option<(Bounds, bool)>,
    warning: String,
    conflicts: Vec<Binding>,
    preferences_open: bool,
}
struct Desktop {
    path: PathBuf,
    session: Mutex<Session>,
    keys: Hotkeys,
    smoke: bool,
}

impl Desktop {
    fn read(&self) -> std::sync::MutexGuard<'_, Session> {
        self.session.lock().unwrap_or_else(|err| err.into_inner())
    }
    fn persist(&self) -> DesktopResult {
        if !self.smoke {
            self.read().settings.save(&self.path)?;
        }
        Ok(())
    }
    fn resume(&self) -> DesktopResult {
        if self.smoke {
            return Ok(());
        }
        let bindings = self.read().settings.prefs.bindings();
        let conflicts = self.keys.bind(Some(bindings))?;
        self.read().conflicts = conflicts;
        Ok(())
    }
}

#[derive(Clone, Serialize)]
#[serde(rename_all = "camelCase")]
pub struct Snapshot {
    prefs: Preferences,
    defaults: Preferences,
    url: String,
    mini: bool,
    locked: bool,
    warning: String,
    conflicts: Vec<Binding>,
    preferences_open: bool,
    version: String,
    skipped: String,
    smoke: bool,
}
fn snapshot(app: &AppHandle) -> Snapshot {
    let state = app.state::<Desktop>();
    let s = state.read();
    Snapshot {
        prefs: s.settings.prefs.clone(),
        defaults: Preferences::default(),
        url: s.settings.last_url.clone(),
        mini: s.mode != Mode::Browse,
        locked: s.mode == Mode::PassThrough,
        warning: s.warning.clone(),
        conflicts: s.conflicts.clone(),
        preferences_open: s.preferences_open,
        version: app.package_info().version.to_string(),
        skipped: s.settings.skipped_update_version.clone(),
        smoke: state.smoke,
    }
}
fn publish(app: &AppHandle) {
    let data = snapshot(app);
    for target in ["controls", "preferences"] {
        let _ = app.emit_to(EventTarget::webview(target), "snapshot", &data);
    }
}
fn local(url: &Url) -> bool {
    matches!(
        (url.scheme(), url.host_str()),
        ("http" | "https", Some("tauri.localhost")) | ("tauri", Some("localhost"))
    ) || (cfg!(debug_assertions) && url.origin().ascii_serialization() == "http://localhost:1420")
}
pub fn trusted(view: &Webview) -> Result<(), String> {
    if matches!(view.label(), "controls" | "preferences") && view.url().is_ok_and(|url| local(&url))
    {
        Ok(())
    } else {
        Err("仅允许本地控件调用".into())
    }
}

#[tauri::command]
pub async fn initial(webview: Webview, app: AppHandle) -> Result<Snapshot, String> {
    trusted(&webview)?;
    Ok(snapshot(&app))
}

fn main_window(app: &AppHandle) -> DesktopResult<Window> {
    app.get_window("main").ok_or_else(|| "主窗口未就绪".into())
}
fn player(app: &AppHandle) -> DesktopResult<Webview> {
    app.get_webview("player")
        .ok_or_else(|| "播放器未就绪".into())
}
fn remember(win: &Window, state: &Desktop) -> DesktopResult {
    if state.read().mode != Mode::Browse && !win.is_minimized()? && !win.is_maximized()? {
        let b = native::bounds(win)?;
        let mut s = state.read();
        s.settings.mini_x = b.x;
        s.settings.mini_y = b.y;
        s.settings.mini_width = b.width;
        s.settings.mini_height = b.height;
    }
    state.persist()
}

pub fn save_before_update(app: &AppHandle) -> DesktopResult {
    remember(&main_window(app)?, &app.state::<Desktop>())
}

fn place(win: &Window, mode: Mode, placement: Option<(Bounds, bool)>) -> DesktopResult {
    if let Some((bounds, maximized)) = placement {
        native::place(win, bounds, mode != Mode::Browse)?;
        if maximized {
            win.maximize()?;
        }
    }
    Ok(())
}

fn switch(app: &AppHandle, next: Mode) -> DesktopResult {
    let state = app.state::<Desktop>();
    let win = main_window(app)?;
    let (previous, settings, mut normal, unlock) = {
        let s = state.read();
        let key = s.settings.prefs.toggle_click_through;
        let available = !s.preferences_open && !s.conflicts.contains(&key);
        (
            s.mode,
            s.settings.clone(),
            s.normal,
            available.then_some(key),
        )
    };
    if win.is_minimized()? {
        win.unminimize()?;
    }
    // A failed recovery retains the normal bounds for the next tray click.
    if previous == next && !(next == Mode::Browse && normal.is_some()) {
        return Ok(());
    }
    state.read().warning.clear();
    let placement = if next == Mode::Browse {
        if previous != Mode::Browse {
            if let Err(e) = remember(&win, &state) {
                state.read().warning = e.to_string();
            }
        }
        normal
    } else if previous == Mode::Browse {
        let maximized = win.is_maximized()?;
        if maximized {
            win.unmaximize()?;
        }
        normal = Some((native::bounds(&win)?, maximized));
        Some((
            Bounds {
                x: settings.mini_x,
                y: settings.mini_y,
                width: settings.mini_width,
                height: settings.mini_height,
            },
            false,
        ))
    } else {
        None
    };

    // Placement may synchronously trigger resize callbacks. Publish only
    // after the layout, interaction flags and page commands have succeeded.
    let change = || -> DesktopResult {
        if next == Mode::Browse {
            native::interaction(&win, next, 1.)?;
        }
        place(&win, next, placement)?;
        native::layout(&win, next, next == Mode::Mini)?;
        if next != Mode::Browse {
            native::interaction(&win, next, settings.prefs.mini_opacity)?;
        }
        let view = player(app)?;
        match next {
            Mode::Browse => view.eval("window.__bgp?.restore()")?,
            Mode::PassThrough => {
                let notice = serde_json::to_string(&lock_notice(unlock))?;
                view.eval(format!(
                    "window.__bgp?.mini(); window.__bgp?.osd({notice}, 3200)"
                ))?;
            }
            Mode::Mini if previous == Mode::PassThrough => {
                view.eval("window.__bgp?.osd('已解除穿透')")?
            }
            Mode::Mini => view.eval("if (window.__bgp?.mini()) window.__bgp.osd('小窗已置顶')")?,
        }
        Ok(())
    };
    if let Err(error) = change() {
        // Never roll back to a click-through window. Try all recovery steps,
        // including restoring the page if the normal window bounds are no longer valid.
        let interaction = native::interaction(&win, Mode::Browse, 1.);
        let placement = place(&win, Mode::Browse, normal);
        let layout = native::layout(&win, Mode::Browse, false);
        let page = player(app).and_then(|view| Ok(view.eval("window.__bgp?.restore()")?));
        let recovered = interaction.is_ok() && placement.is_ok() && layout.is_ok() && page.is_ok();
        let message = if recovered {
            "切换失败，已返回选片"
        } else {
            "切换失败，请左键点托盘重试恢复"
        };
        {
            let mut s = state.read();
            if interaction.is_ok() {
                s.mode = Mode::Browse;
                s.hover = false;
            }
            s.normal = if recovered { None } else { normal };
            s.warning = message.into();
        }
        publish(app);
        if let Ok(view) = player(app) {
            let _ = view.eval(format!("window.__bgp?.osd('{message}', 3200)"));
        }
        return Err(format!("{message}（{error}）").into());
    }
    {
        let mut s = state.read();
        s.normal = if next == Mode::Browse { None } else { normal };
        s.mode = next;
        s.hover = next == Mode::Mini;
    }
    publish(app);
    Ok(())
}

fn open_preferences(app: &AppHandle) -> DesktopResult {
    let state = app.state::<Desktop>();
    let window = app
        .get_webview_window("preferences")
        .ok_or("设置窗口未就绪")?;
    let pinned = state.read().mode != Mode::Browse;
    window.set_always_on_top(pinned)?;
    window.unminimize()?;
    let opening = !state.read().preferences_open;
    if opening {
        state.keys.bind(None)?;
        state.read().preferences_open = true;
        publish(app);
    }
    if let Err(e) = window.show().and_then(|_| window.set_focus()) {
        if opening {
            let _ = window.hide();
            state.read().preferences_open = false;
            let resumed = state.resume();
            publish(app);
            resumed?;
        }
        return Err(e.into());
    }
    Ok(())
}

// The caller has registered the saved bindings, either during save or cancel.
// Keep them suspended if Windows leaves the editing window open.
fn hide_preferences(app: &AppHandle) -> DesktopResult {
    let state = app.state::<Desktop>();
    let window = app
        .get_webview_window("preferences")
        .ok_or("设置窗口未就绪")?;
    if let Err(e) = window.hide() {
        state.keys.bind(None)?;
        return Err(e.into());
    }
    state.read().preferences_open = false;
    publish(app);
    Ok(())
}

fn run_action(
    app: &AppHandle,
    action: &str,
    input: Option<String>,
    prefs: Option<Preferences>,
) -> DesktopResult {
    let win = main_window(app)?;
    let state = app.state::<Desktop>();
    let (mode, seconds) = {
        let s = state.read();
        (s.mode, s.settings.prefs.seek_seconds as i32)
    };
    match action {
        "navigate" => player(app)?.navigate(model::destination(&input.unwrap_or_default())?)?,
        "back" => player(app)?.eval("history.back()")?,
        "refresh" => player(app)?.reload()?,
        "play" => player(app)?.eval("window.__bgp?.toggle()")?,
        "backward" | "forward" => {
            let delta = if action == "forward" {
                seconds
            } else {
                -seconds
            };
            player(app)?.eval(format!("window.__bgp?.seek({delta})"))?;
        }
        "drag" if mode == Mode::Mini => win.start_dragging()?,
        "mini" | "lock" => {
            switch(
                app,
                if action == "mini" {
                    mode.toggle_mini()
                } else {
                    mode.toggle_lock()
                },
            )?;
            if !win.is_visible()? {
                win.show()?;
            }
        }
        "hide" => win.hide()?,
        "restore" => {
            let restored = switch(app, Mode::Browse);
            win.unminimize()?;
            win.show()?;
            restored?;
            win.set_focus()?;
        }
        "settings" => open_preferences(app)?,
        "cancel" => {
            crate::updates::cancel_download();
            state.resume()?;
            hide_preferences(app)?;
        }
        "save" => {
            let new = prefs.ok_or("缺少设置")?;
            new.validate()?;
            let conflicts = if state.smoke {
                Vec::new()
            } else {
                state.keys.bind(Some(new.bindings()))?
            };
            if !conflicts.is_empty() {
                state.keys.bind(None)?;
                state.read().conflicts = conflicts;
                publish(app);
                return Err("快捷键被占用，请更换或清除标记的按键".into());
            }
            let mut settings = state.read().settings.clone();
            settings.prefs = new;
            if !state.smoke {
                if let Err(e) = settings.save(&state.path) {
                    state.keys.bind(None)?;
                    return Err(e.into());
                }
            }
            let opacity = settings.prefs.mini_opacity;
            {
                let mut s = state.read();
                s.settings = settings;
                s.conflicts.clear();
                s.warning.clear();
            }
            hide_preferences(app)?;
            if mode != Mode::Browse && native::interaction(&win, mode, opacity).is_err() {
                switch(app, Mode::Browse)?;
                player(app)?.eval("window.__bgp?.osd('小窗透明度设置失败，已返回选片')")?;
            }
        }
        "skip" => {
            let version = input.ok_or("缺少版本号")?.parse::<semver::Version>()?;
            state.read().settings.skipped_update_version = version.to_string();
            state.persist()?;
            publish(app);
        }
        "quit" => {
            let _ = remember(&win, &state);
            app.exit(0);
        }
        _ => return Err("操作不可用".into()),
    }
    Ok(())
}

// All mutations run on the event loop. Never hold a session lock across window
// operations: resizing may synchronously deliver another window event.
#[tauri::command]
pub async fn action(
    webview: Webview,
    app: AppHandle,
    name: String,
    input: Option<String>,
    prefs: Option<Preferences>,
) -> Result<(), String> {
    trusted(&webview)?;
    if matches!(name.as_str(), "save" | "cancel" | "skip") && webview.label() != "preferences" {
        return Err("请在设置窗口中操作".into());
    }
    let (tx, rx) = std::sync::mpsc::channel();
    let handle = app.clone();
    app.run_on_main_thread(move || {
        let _ = tx.send(run_action(&handle, &name, input, prefs).map_err(|e| e.to_string()));
    })
    .map_err(|e| e.to_string())?;
    tauri::async_runtime::spawn_blocking(move || rx.recv())
        .await
        .map_err(|e| e.to_string())?
        .map_err(|e| e.to_string())?
}

pub fn dispatch(app: &AppHandle, name: &'static str) {
    let handle = app.clone();
    let _ = app.run_on_main_thread(move || {
        if let Err(error) = run_action(&handle, name, None, None) {
            handle.state::<Desktop>().read().warning = error.to_string();
            publish(&handle);
        }
    });
}

fn tray(app: &App) -> DesktopResult {
    let menu = Menu::new(app)?;
    for (id, label) in [
        ("restore", "返回选片"),
        ("mini", "切换置顶小窗"),
        ("lock", "切换鼠标穿透"),
        ("hide", "隐藏到托盘"),
        ("", ""),
        ("backward", "快退"),
        ("play", "播放 / 暂停"),
        ("forward", "快进"),
        ("", ""),
        ("settings", "设置与更新"),
        ("quit", "退出"),
    ] {
        if id.is_empty() {
            menu.append(&PredefinedMenuItem::separator(app)?)?;
        } else {
            menu.append(&MenuItem::with_id(app, id, label, true, None::<&str>)?)?;
        }
    }
    TrayIconBuilder::with_id("tray")
        .icon(app.default_window_icon().ok_or("缺少托盘图标")?.clone())
        .tooltip("BiliGamePiP")
        .menu(&menu)
        .show_menu_on_left_click(false)
        .on_menu_event(|app, event| {
            if let Err(e) = run_action(app, event.id.as_ref(), None, None) {
                app.state::<Desktop>().read().warning = e.to_string();
                publish(app);
            }
        })
        .on_tray_icon_event(|tray, event| {
            if matches!(
                event,
                TrayIconEvent::Click {
                    button: MouseButton::Left,
                    button_state: MouseButtonState::Up,
                    ..
                }
            ) {
                dispatch(tray.app_handle(), "restore");
            }
        })
        .build(app)?;
    Ok(())
}

fn watch_pointer(app: AppHandle) {
    std::thread::spawn(move || loop {
        std::thread::sleep(Duration::from_millis(140));
        let state = app.state::<Desktop>();
        if state.read().mode != Mode::Mini {
            continue;
        }
        let Ok(win) = main_window(&app) else { break };
        let Ok(hover) = native::hovered(&win) else {
            continue;
        };
        if hover != state.read().hover {
            let window = win.clone();
            let _ = win.run_on_main_thread(move || {
                let state = window.state::<Desktop>();
                {
                    let s = state.read();
                    if s.mode != Mode::Mini || hover == s.hover {
                        return;
                    }
                }
                if native::layout(&window, Mode::Mini, hover).is_ok() {
                    state.read().hover = hover;
                }
            });
        }
    });
}

fn remember_page(app: &AppHandle, url: &Url) {
    if !model::restorable(url) {
        return;
    }
    let state = app.state::<Desktop>();
    {
        let mut s = state.read();
        if s.settings.last_url == url.as_str() {
            return;
        }
        s.settings.last_url = url.to_string();
    }
    publish(app);
}

// WebView2 SourceChanged also fires for pushState / replaceState, including
// episodes selected without a full navigation. The player has no IPC grant.
fn watch_source(view: &Webview) -> DesktopResult {
    use webview2_com::{take_pwstr, SourceChangedEventHandler};
    let app = view.app_handle().clone();
    view.with_webview(move |platform| unsafe {
        let Ok(core) = platform.controller().CoreWebView2() else {
            return;
        };
        let handler = SourceChangedEventHandler::create(Box::new(move |sender, _| {
            if let Some(sender) = sender {
                let mut source = Default::default();
                sender.Source(&mut source)?;
                if let Ok(url) = Url::parse(&take_pwstr(source)) {
                    remember_page(&app, &url);
                }
            }
            Ok(())
        }));
        // WebView2 owns the handler for the life of the player. Full navigations
        // are still tracked by on_page_load if this hook is unavailable.
        let mut token = 0;
        let _ = core.add_SourceChanged(&handler, &mut token);
    })?;
    Ok(())
}

fn create_windows(app: &App, smoke: bool, url: Url) -> DesktopResult {
    let win = WindowBuilder::new(app, "main")
        .title("BiliGamePiP")
        .inner_size(1120., 752.)
        .min_inner_size(380., 300.)
        .center()
        .visible(false)
        .build()?;
    win.add_child(
        WebviewBuilder::new("controls", WebviewUrl::App("index.html".into()))
            .on_navigation(local)
            .on_new_window(|_, _| NewWindowResponse::Deny),
        LogicalPosition::new(0., 0.),
        LogicalSize::new(1120., 56.),
    )?;
    let handle = app.handle().clone();
    let page = if smoke {
        WebviewUrl::App("smoke.html".into())
    } else {
        WebviewUrl::External(url)
    };
    let builder = WebviewBuilder::new("player", page)
        .initialization_script(include_str!("player.js"))
        .on_navigation(move |url| {
            if smoke {
                local(url)
            } else {
                model::allowed(url)
            }
        })
        .on_new_window(move |url, _| {
            if model::allowed(&url) {
                let app = handle.clone();
                tauri::async_runtime::spawn(async move {
                    if let Ok(view) = player(&app) {
                        let _ = view.navigate(url);
                    }
                });
            }
            NewWindowResponse::Deny
        })
        .on_page_load(|view, payload| {
            if payload.event() != PageLoadEvent::Finished || !model::allowed(payload.url()) {
                return;
            }
            remember_page(view.app_handle(), payload.url());
            let mini = view.state::<Desktop>().read().mode != Mode::Browse;
            if mini {
                let _ = view.eval("window.__bgp?.mini()");
            }
        });
    let webview = win.add_child(
        builder,
        LogicalPosition::new(0., 56.),
        LogicalSize::new(1120., 696.),
    )?;
    watch_source(&webview)?;
    native::layout(&win, Mode::Browse, false)?;
    let main = win.clone();
    win.on_window_event(move |event| {
        let state = main.state::<Desktop>();
        match event {
            WindowEvent::Resized(_) | WindowEvent::ScaleFactorChanged { .. } => {
                let (mode, hover) = {
                    let s = state.read();
                    (s.mode, s.hover)
                };
                let _ = native::layout(&main, mode, hover);
            }
            WindowEvent::CloseRequested { .. } => {
                let _ = remember(&main, &state);
                main.app_handle().exit(0);
            }
            _ => {}
        }
    });
    let prefs = WebviewWindowBuilder::new(
        app,
        "preferences",
        WebviewUrl::App("index.html?settings".into()),
    )
    .title("BiliGamePiP 设置")
    .inner_size(500., 650.)
    .min_inner_size(360., 400.)
    .visible(false)
    .center()
    .on_navigation(local)
    .on_new_window(|_, _| NewWindowResponse::Deny)
    .build()?;
    let handle = app.handle().clone();
    prefs.on_window_event(move |event| {
        if let WindowEvent::CloseRequested { api, .. } = event {
            api.prevent_close();
            dispatch(&handle, "cancel");
        }
    });
    win.show()?;
    Ok(())
}

pub fn setup(app: &mut App) -> DesktopResult {
    let smoke = std::env::args().any(|arg| arg == "--smoke-test");
    let dir = app.path().app_local_data_dir()?;
    let path = dir.join("settings.json");
    let legacy = app
        .path()
        .local_data_dir()?
        .join("BiliGamePiP")
        .join("settings.json");
    let settings = if smoke {
        Settings::default()
    } else {
        match Settings::load(&path, &legacy) {
            Ok(settings) => settings,
            Err(e) if e.kind() == std::io::ErrorKind::InvalidData => {
                if path.exists() {
                    std::fs::copy(&path, dir.join("settings.invalid.json"))?;
                }
                let settings = Settings::default();
                settings.save(&path)?;
                settings
            }
            Err(e) => return Err(e.into()),
        }
    };
    let url = model::destination(&settings.last_url)?;
    app.manage(Desktop {
        path,
        keys: Hotkeys::start(app.handle().clone())?,
        smoke,
        session: Mutex::new(Session {
            settings,
            mode: Mode::Browse,
            hover: false,
            normal: None,
            warning: String::new(),
            conflicts: Vec::new(),
            preferences_open: false,
        }),
    });
    create_windows(app, smoke, url)?;
    tray(app)?;
    app.state::<Desktop>().resume()?;
    publish(app.handle());
    if smoke {
        crate::smoke::start(app.handle().clone());
    } else {
        watch_pointer(app.handle().clone());
    }
    Ok(())
}
