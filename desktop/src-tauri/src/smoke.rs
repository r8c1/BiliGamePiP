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
        "document.querySelector('#biligamepip-osd')?.textContent.includes('穿透已开启')",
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
        "document.querySelectorAll('.binding').length === 5",
    ) {
        return Err(10);
    }
    desktop::dispatch(app, "cancel");
    Ok(())
}

pub fn start(app: AppHandle) {
    thread::spawn(move || {
        let code = check(&app).err().unwrap_or(0);
        app.exit(code);
    });
}
