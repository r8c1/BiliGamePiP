use crate::{desktop, model::Mode};
use std::{sync::mpsc, thread, time::Duration};
use tauri::{AppHandle, Manager, Webview};

// Run off the UI thread so WebView2 can deliver navigation, IPC and JS
// completions. Exit codes identify the failing step even in the GUI build.
fn rendered(view: &Webview, condition: &str) -> bool {
    for _ in 0..60 {
        let (tx, rx) = mpsc::channel();
        let result = view.eval_with_callback(format!("Boolean({condition})"), move |value| {
            let _ = tx.send(value);
        });
        if result.is_err() {
            return false;
        }
        match rx.recv_timeout(Duration::from_secs(3)) {
            Ok(value) if value == "true" => return true,
            Err(_) => return false,
            _ => thread::sleep(Duration::from_millis(80)),
        }
    }
    false
}

fn check(app: &AppHandle) -> Result<(), i32> {
    if (std::env::args().any(|arg| arg == "--expect-installed") && !crate::updates::installed())
        || (std::env::args().any(|arg| arg == "--expect-portable") && crate::updates::installed())
    {
        return Err(16);
    }
    let window = app.get_window("main").ok_or(2)?;
    let controls = app.get_webview("controls").ok_or(2)?;
    let player = app.get_webview("player").ok_or(2)?;
    let settings = app.get_webview("preferences").ok_or(2)?;
    if !rendered(&controls, "document.querySelector('nav.main')") {
        return Err(3);
    }
    if !rendered(
        &player,
        "window.__bgp && document.querySelector('#bilibili-player')",
    ) {
        return Err(4);
    }
    let height = |mode: Mode| -> bool {
        let Ok(scale) = window.scale_factor() else {
            return false;
        };
        let Ok(frame) = window.inner_size() else {
            return false;
        };
        let Ok(page) = player.size() else {
            return false;
        };
        page.height + mode.bar(true, scale) == frame.height && frame.width == page.width
    };
    if !height(Mode::Browse) {
        return Err(5);
    }
    controls
        .eval("document.querySelector('.primary').click()")
        .map_err(|_| 6)?;
    if !rendered(&controls, "document.querySelector('nav.mini')")
        || !height(Mode::Mini)
        || !window.is_always_on_top().unwrap_or(false)
    {
        return Err(6);
    }
    if !rendered(
        &player,
        "document.documentElement.classList.contains('biligamepip-mini-active')",
    ) {
        return Err(7);
    }
    desktop::dispatch(app, "lock");
    if !rendered(
        &player,
        "['穿透已开启','Num0','托盘'].every(s => document.querySelector('#biligamepip-osd')?.textContent.includes(s))",
    ) || !height(Mode::PassThrough)
    {
        return Err(8);
    }
    desktop::dispatch(app, "lock");
    desktop::dispatch(app, "restore");
    if !rendered(&controls, "document.querySelector('nav.main')")
        || !height(Mode::Browse)
        || window.is_always_on_top().unwrap_or(true)
    {
        return Err(9);
    }
    desktop::dispatch(app, "settings");
    if !rendered(
        &settings,
        "document.querySelectorAll('.binding').length === 5 && document.querySelector('.paused')?.textContent.includes('已暂停')",
    ) {
        return Err(10);
    }
    // Only the disposable CI debug client drives an update. The release
    // installer restarts into the ordinary offline smoke test.
    #[cfg(debug_assertions)]
    if std::env::args().any(|arg| arg == "--test-update") {
        return exercise_update(&settings);
    }
    desktop::dispatch(app, "cancel");
    Ok(())
}

#[cfg(debug_assertions)]
fn exercise_update(settings: &Webview) -> Result<(), i32> {
    if !rendered(settings, "document.visibilityState === 'visible' && document.querySelector('.updates h2 small').textContent.endsWith('-rc.1')") {
        return Err(11);
    }
    settings
        .eval("document.querySelector('.updates h2 button').click()")
        .map_err(|_| 11)?;
    for (code, expected) in [(12, "签名验证失败"), (13, "签名版本不匹配"), (14, "")] {
        if !rendered(
            settings,
            "document.querySelector('.update button.primary:enabled')",
        ) {
            return Err(code);
        }
        settings
            .eval("document.querySelector('.update button.primary').click()")
            .map_err(|_| code)?;
        if !expected.is_empty() && !rendered(settings, &format!("document.querySelector('.updates [role=status]').textContent.includes('{expected}')")) {
            return Err(code);
        }
    }
    // On success the updater exits this process and launches NSIS.
    thread::sleep(Duration::from_secs(30));
    Err(15)
}

pub fn start(app: AppHandle) {
    thread::spawn(move || {
        let code = check(&app).err().unwrap_or(0);
        app.exit(code);
    });
}
