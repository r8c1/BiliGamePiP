use crate::desktop::{save_before_update, trusted};
use futures_util::future::{AbortHandle, Abortable};
use semver::Version;
use serde::{Deserialize, Serialize};
use std::{process::Command, sync::Mutex, time::Duration};
use tauri::{ipc::Channel, AppHandle, Webview};
use tauri_plugin_updater::{Error, Update, UpdaterExt};

const RELEASES: &str = "https://github.com/r8c1/BiliGamePiP/releases";
const API: &str = "https://api.github.com/repos/r8c1/BiliGamePiP/releases/latest";
static DOWNLOAD: Mutex<Option<AbortHandle>> = Mutex::new(None);

#[derive(Deserialize)]
struct Release {
    tag_name: String,
}

#[derive(Serialize)]
pub struct Available {
    version: String,
    signed: bool,
}

#[derive(Serialize)]
pub struct Progress {
    received: u64,
    total: Option<u64>,
}

pub fn installed() -> bool {
    if !cfg!(debug_assertions)
        && !matches!(
            tauri::utils::platform::bundle_type(),
            Some(tauri::utils::config::BundleType::Nsis)
        )
    {
        return false;
    }
    std::env::current_exe().is_ok_and(|exe| exe.with_file_name("uninstall.exe").is_file())
}

// A release manifest is public metadata. Accept only a stable version and
// its matching GitHub installer. The updater also verifies the bytes and
// the version in the signature's trusted comment before any execution.
fn expected_url(version: &Version, url: &str) -> bool {
    if !version.pre.is_empty() || !version.build.is_empty() {
        return false;
    }
    #[cfg(debug_assertions)]
    if url.starts_with("http://127.0.0.1:")
        && url.ends_with(&format!("/BiliGamePiP-Setup-{version}.exe"))
    {
        return true;
    }
    url == format!("{RELEASES}/download/v{version}/BiliGamePiP-Setup-{version}.exe")
}

async fn signed_update(app: &AppHandle) -> Result<Option<Update>, String> {
    let update = app
        .updater_builder()
        .timeout(Duration::from_secs(15))
        .build()
        .map_err(|_| "无法初始化更新服务")?
        .check()
        .await
        .map_err(|_| "无法读取更新清单，请稍后重试")?;
    if let Some(u) = &update {
        let version = Version::parse(&u.version).map_err(|_| "更新版本号无效")?;
        if u.signature.trim().is_empty() || !expected_url(&version, u.download_url.as_str()) {
            return Err("更新清单与安装包不匹配".into());
        }
    }
    Ok(update)
}

#[tauri::command]
pub async fn check_update(webview: Webview, app: AppHandle) -> Result<Option<Available>, String> {
    trusted(&webview)?;
    if let Ok(update) = signed_update(&app).await {
        return Ok(update.map(|u| Available {
            version: u.version,
            signed: installed(),
        }));
    }
    // Keep manual downloads available if a release has no usable manifest.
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
    Ok(
        (version > app.package_info().version && version.pre.is_empty()).then(|| Available {
            version: version.to_string(),
            signed: false,
        }),
    )
}

pub fn downloading() -> bool {
    DOWNLOAD.lock().unwrap().is_some()
}

pub fn cancel_download() {
    if let Some(handle) = DOWNLOAD.lock().unwrap().as_ref() {
        handle.abort();
    }
}

#[tauri::command]
pub async fn cancel_update(webview: Webview) -> Result<(), String> {
    trusted(&webview)?;
    if webview.label() != "preferences" {
        return Err("请在设置中取消更新".into());
    }
    cancel_download();
    Ok(())
}

async fn download(
    app: &AppHandle,
    version: String,
    progress: Channel<Progress>,
) -> Result<(Update, Vec<u8>), String> {
    let mut update = signed_update(app)
        .await?
        .filter(|u| u.version == version)
        .ok_or("版本已变化，请重新检查")?;
    update.timeout = Some(Duration::from_secs(300));
    let mut received = 0;
    let mut reported = 0;
    let bytes = update
        .download(
            |chunk, total| {
                received += chunk as u64;
                if reported == 0 || received - reported >= 65536 || total == Some(received) {
                    reported = received;
                    let _ = progress.send(Progress { received, total });
                }
            },
            || {},
        )
        .await
        .map_err(|e| match e {
            Error::Reqwest(_) | Error::Network(_) => "下载失败，请检查网络后重试",
            Error::SignedVersionMismatch { .. } | Error::MissingSignedVersion => {
                "签名版本不匹配，已停止安装"
            }
            _ => "签名验证失败，已停止安装",
        })?;
    Ok((update, bytes))
}

#[tauri::command]
pub async fn install_update(
    webview: Webview,
    app: AppHandle,
    version: String,
    progress: Channel<Progress>,
) -> Result<(), String> {
    trusted(&webview)?;
    if webview.label() != "preferences" || !installed() {
        return Err("请在安装版设置中确认更新".into());
    }
    let (handle, registration) = AbortHandle::new_pair();
    {
        let mut slot = DOWNLOAD.lock().unwrap();
        if slot.is_some() {
            return Err("正在下载更新".into());
        }
        *slot = Some(handle);
    }
    let result = Abortable::new(download(&app, version, progress), registration).await;
    let handle = DOWNLOAD.lock().unwrap().take().unwrap();
    if handle.is_aborted() {
        return Err("已取消下载".into());
    }
    let (update, bytes) = result.map_err(|_| "已取消下载")??;
    save_before_update(&app).map_err(|_| "无法保存设置，已停止安装")?;
    update
        .restart_after_install(true)
        .install(bytes)
        .map_err(|_| "无法启动安装程序，请重试或前往发布页".into())
}

#[tauri::command]
pub async fn releases(webview: Webview) -> Result<(), String> {
    trusted(&webview)?;
    Command::new("explorer.exe")
        .arg(format!("{RELEASES}/latest"))
        .spawn()
        .map_err(|e| e.to_string())?;
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn only_expected_stable_setup_is_eligible() {
        let stable = Version::new(2, 0, 3);
        let url = format!("{RELEASES}/download/v2.0.3/BiliGamePiP-Setup-2.0.3.exe");
        assert!(expected_url(&stable, &url));
        for bad in [
            url.replace("r8c1", "another"),
            url.replace("https:", "http:"),
            url.replace(".exe", ".zip"),
            url.replace("2.0.3", "2.0.2"),
        ] {
            assert!(!expected_url(&stable, &bad));
        }
        assert!(!expected_url(
            &Version::parse("2.0.3-beta.1").unwrap(),
            &url.replace("2.0.3", "2.0.3-beta.1")
        ));
    }
}
