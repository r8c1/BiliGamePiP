use crate::desktop::trusted;
use semver::Version;
use serde::{Deserialize, Serialize};
use std::{process::Command, time::Duration};
use tauri::{AppHandle, Webview};
use tauri_plugin_updater::UpdaterExt;

const RELEASES: &str = "https://github.com/r8c1/BiliGamePiP/releases";
const MANIFEST: &str = "https://github.com/r8c1/BiliGamePiP/releases/latest/download/latest.json";
const API: &str = "https://api.github.com/repos/r8c1/BiliGamePiP/releases/latest";
pub const KEY: Option<&str> = option_env!("BGP_UPDATER_PUBLIC_KEY");

#[derive(Deserialize)]
struct Release {
    tag_name: String,
}

#[derive(Serialize)]
pub struct Available {
    version: String,
    signed: bool,
}

async fn signed_update(app: &AppHandle) -> Result<Option<tauri_plugin_updater::Update>, String> {
    if KEY.is_none_or(|key| key.trim().is_empty()) {
        return Err("当前构建未启用签名更新".into());
    }
    app.updater_builder()
        .endpoints(vec![MANIFEST.parse().unwrap()])
        .map_err(|e| e.to_string())?
        .timeout(Duration::from_secs(30))
        .build()
        .map_err(|e| e.to_string())?
        .check()
        .await
        .map_err(|_| "无法读取更新清单，请稍后重试".into())
}

#[tauri::command]
pub async fn check_update(webview: Webview, app: AppHandle) -> Result<Option<Available>, String> {
    trusted(&webview)?;
    let release = reqwest::Client::new()
        .get(API)
        .header(
            "User-Agent",
            concat!("BiliGamePiP/", env!("CARGO_PKG_VERSION")),
        )
        .timeout(Duration::from_secs(12))
        .send()
        .await
        .and_then(|r| r.error_for_status())
        .map_err(|_| "无法连接 GitHub，请稍后重试")?
        .json::<Release>()
        .await
        .map_err(|_| "无法读取版本信息")?;
    let version =
        Version::parse(release.tag_name.trim_start_matches('v')).map_err(|_| "版本号无效")?;
    if version <= app.package_info().version {
        return Ok(None);
    }
    let signed = signed_update(&app)
        .await
        .ok()
        .flatten()
        .is_some_and(|u| u.version == version.to_string());
    Ok(Some(Available {
        version: version.to_string(),
        signed,
    }))
}

#[tauri::command]
pub async fn install_update(
    webview: Webview,
    app: AppHandle,
    version: String,
) -> Result<(), String> {
    trusted(&webview)?;
    if webview.label() != "preferences" {
        return Err("请在设置中确认更新".into());
    }
    let update = signed_update(&app)
        .await?
        .filter(|u| u.version == version)
        .ok_or("版本已变化，请重新检查")?;
    // The updater verifies the package against the embedded public key before installation.
    update
        .download_and_install(|_, _| {}, || {})
        .await
        .map_err(|_| "更新下载或签名验证失败，请前往发布页".into())
}

#[tauri::command]
pub async fn releases(webview: Webview) -> Result<(), String> {
    trusted(&webview)?;
    Command::new("explorer.exe")
        .arg(RELEASES)
        .spawn()
        .map(|_| ())
        .map_err(|e| e.to_string())
}
