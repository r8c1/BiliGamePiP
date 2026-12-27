#![cfg_attr(all(windows, not(debug_assertions)), windows_subsystem = "windows")]

#[cfg(windows)]
mod desktop;
#[cfg(windows)]
mod hotkeys;
#[cfg(any(windows, test))]
mod model;
#[cfg(windows)]
mod native;
#[cfg(windows)]
mod smoke;
#[cfg(windows)]
mod updates;

#[cfg(windows)]
fn main() {
    let mut builder =
        tauri::Builder::default().plugin(tauri_plugin_single_instance::init(|app, _, _| {
            desktop::dispatch(app, "restore")
        }));
    if let Some(key) = updates::KEY.filter(|key| !key.trim().is_empty()) {
        builder = builder.plugin(
            tauri_plugin_updater::Builder::new()
                .pubkey(key.trim())
                .build(),
        );
    }
    builder
        .setup(desktop::setup)
        .invoke_handler(tauri::generate_handler![
            desktop::initial,
            desktop::action,
            updates::check_update,
            updates::install_update,
            updates::releases
        ])
        .run(tauri::generate_context!())
        .expect("BiliGamePiP 启动失败");
}

#[cfg(not(windows))]
fn main() {
    eprintln!("BiliGamePiP 2.0 暂仅支持 Windows 10/11。");
    std::process::exit(1);
}
