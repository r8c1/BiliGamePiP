use serde::{Deserialize, Serialize};
use std::{fs, io, path::Path};
use url::Url;

pub const HOME: &str = "https://www.bilibili.com/";

pub fn allowed(url: &Url) -> bool {
    url.scheme() == "https"
        && url.username().is_empty()
        && url.password().is_none()
        && url.port().is_none()
        && url.domain().is_some_and(|host| {
            matches!(host, "bilibili.com" | "b23.tv") || host.ends_with(".bilibili.com")
        })
}

// A transient sign-in redirect is never a useful startup page.
pub fn restorable(url: &Url) -> bool {
    allowed(url)
        && !matches!(url.domain(), Some("passport.bilibili.com"))
        && !url.query_pairs().any(|(key, _)| {
            matches!(
                key.to_ascii_lowercase().as_str(),
                "access_key"
                    | "access_token"
                    | "refresh_token"
                    | "sessdata"
                    | "bili_jct"
                    | "auth_code"
                    | "ticket"
            )
        })
}

pub fn destination(input: &str) -> Result<Url, String> {
    let text = input.trim();
    let address = if text.is_empty() {
        HOME.into()
    } else if text.len() == 12
        && text.get(..2).is_some_and(|p| p.eq_ignore_ascii_case("bv"))
        && text.bytes().all(|b| b.is_ascii_alphanumeric())
    {
        format!("{HOME}video/BV{}", &text[2..])
    } else if text.contains("://") {
        text.to_owned()
    } else {
        format!("https://{text}")
    };
    let mut url = Url::parse(&address).map_err(|_| "请输入有效的 B 站链接或 BV 号")?;
    if url.scheme() == "http" {
        let _ = url.set_scheme("https");
    }
    if allowed(&url) {
        Ok(url)
    } else {
        Err("仅支持 bilibili.com 和 b23.tv 链接".into())
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct Binding {
    pub modifiers: u32,
    pub virtual_key: u32,
}
impl Binding {
    fn new(virtual_key: u32) -> Self {
        Self {
            modifiers: 0,
            virtual_key,
        }
    }
    fn valid(self) -> bool {
        self.modifiers <= 15
            && self.virtual_key <= 254
            && !matches!(self.virtual_key, 1..=7 | 16..=18 | 91 | 92 | 160..=165)
    }
}

#[derive(Debug, Default, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Theme {
    #[default]
    System,
    Light,
    Dark,
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(default, rename_all = "PascalCase")]
pub struct Preferences {
    pub seek_backward: Binding,
    pub play_pause: Binding,
    pub seek_forward: Binding,
    pub toggle_click_through: Binding,
    pub toggle_mini_mode: Binding,
    pub seek_seconds: u32,
    pub mini_opacity: f64,
    pub theme: Theme,
    pub check_updates: bool,
}

impl Default for Preferences {
    fn default() -> Self {
        Self {
            seek_backward: Binding::new(103),
            play_pause: Binding::new(104),
            seek_forward: Binding::new(105),
            toggle_click_through: Binding::new(96),
            toggle_mini_mode: Binding::new(110),
            seek_seconds: 5,
            mini_opacity: 1.0,
            theme: Theme::System,
            check_updates: true,
        }
    }
}

impl Preferences {
    pub fn bindings(&self) -> [Binding; 5] {
        [
            self.seek_backward,
            self.play_pause,
            self.seek_forward,
            self.toggle_click_through,
            self.toggle_mini_mode,
        ]
    }
    pub fn validate(&self) -> Result<(), String> {
        if !(1..=60).contains(&self.seek_seconds) || !(0.35..=1.).contains(&self.mini_opacity) {
            return Err("快进秒数或不透明度超出范围".into());
        }
        let keys = self.bindings();
        for (i, key) in keys.iter().enumerate() {
            if !key.valid() {
                return Err("请重新录制快捷键".into());
            }
            if key.virtual_key != 0 && keys[..i].contains(key) {
                return Err("两个操作不能使用相同的快捷键".into());
            }
        }
        Ok(())
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(default, rename_all = "PascalCase")]
pub struct Settings {
    #[serde(flatten)]
    pub prefs: Preferences,
    pub mini_x: i32,
    pub mini_y: i32,
    pub mini_width: u32,
    pub mini_height: u32,
    pub last_url: String,
    pub skipped_update_version: String,
}
impl Default for Settings {
    fn default() -> Self {
        Self {
            prefs: Preferences::default(),
            mini_x: -1,
            mini_y: -1,
            mini_width: 480,
            mini_height: 270,
            last_url: HOME.into(),
            skipped_update_version: String::new(),
        }
    }
}

impl Settings {
    pub fn load(path: &Path, legacy: &Path) -> io::Result<Self> {
        // 旧客户端可能将空绑定保存为 null。只从 1.x 读取一次，永不写回。
        let backup = path.with_file_name("settings.v1.4.json");
        let source = if path.try_exists()? {
            path
        } else if backup.try_exists()? {
            &backup
        } else {
            legacy
        };
        let mut settings = match fs::read_to_string(source) {
            Ok(raw) => {
                let mut json: serde_json::Value =
                    serde_json::from_str(raw.trim_start_matches('\u{feff}'))?;
                if let Some(object) = json.as_object_mut() {
                    object.retain(|_, value| !value.is_null());
                }
                serde_json::from_value::<Self>(json)?
            }
            Err(e) if e.kind() == io::ErrorKind::NotFound => Self::default(),
            Err(e) => return Err(e),
        };
        settings.prefs.seek_seconds = settings.prefs.seek_seconds.clamp(1, 60);
        settings.prefs.mini_opacity = settings.prefs.mini_opacity.clamp(0.35, 1.);
        settings.mini_width = settings.mini_width.clamp(280, 7680);
        settings.mini_height = settings.mini_height.clamp(160, 4320);
        settings.last_url = destination(&settings.last_url)
            .ok()
            .filter(restorable)
            .map(|url| url.to_string())
            .unwrap_or_else(|| HOME.into());
        if !path.exists() {
            settings.save(path)?;
        }
        Ok(settings)
    }

    pub fn save(&self, path: &Path) -> io::Result<()> {
        if let Some(parent) = path.parent() {
            fs::create_dir_all(parent)?;
        }
        let temp = path.with_extension("tmp");
        fs::write(&temp, serde_json::to_vec_pretty(self)?)?;
        fs::rename(temp, path)
    }
}

#[derive(Default, Clone, Copy, Debug, PartialEq, Eq)]
pub enum Mode {
    #[default]
    Browse,
    Mini,
    PassThrough,
}
impl Mode {
    pub fn toggle_mini(self) -> Self {
        if self == Self::Browse {
            Self::Mini
        } else {
            Self::Browse
        }
    }
    pub fn toggle_lock(self) -> Self {
        if self == Self::PassThrough {
            Self::Mini
        } else {
            Self::PassThrough
        }
    }
    pub fn bar(self, hover: bool, scale: f64) -> u32 {
        let height = match self {
            Self::Browse => 56.,
            Self::Mini if hover => 32.,
            _ => 0.,
        };
        (height * scale).round() as u32
    }
}

#[derive(Clone, Copy, Debug, PartialEq, Eq)]
pub struct Bounds {
    pub x: i32,
    pub y: i32,
    pub width: u32,
    pub height: u32,
}

impl Bounds {
    pub fn fit(self, area: Self) -> Self {
        let width = self.width.min(area.width);
        let height = self.height.min(area.height);
        let right = area.x + (area.width - width) as i32;
        let bottom = area.y + (area.height - height) as i32;
        let (x, y) = if (self.x, self.y) == (-1, -1)
            || self.x >= area.x + area.width as i32
            || self.y >= area.y + area.height as i32
            || self.x.saturating_add(width as i32) <= area.x
            || self.y.saturating_add(height as i32) <= area.y
        {
            (right - 24, area.y + 24)
        } else {
            (self.x, self.y)
        };
        Self {
            x: x.clamp(area.x, right),
            y: y.clamp(area.y, bottom),
            width,
            height,
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn normalize_bili() {
        assert_eq!(
            destination(" bv1Q541167Qg ").unwrap().as_str(),
            "https://www.bilibili.com/video/BV1Q541167Qg"
        );
        assert_eq!(
            destination("http://live.bilibili.com/6").unwrap().as_str(),
            "https://live.bilibili.com/6"
        );
        assert!(destination("b23.tv/abc").is_ok());
        for unsafe_url in [
            "javascript:alert(1)",
            "file:///tmp/x",
            "https://bilibili.com.evil.org",
            "https://bilibili.com@x.io/",
            "https://user@bilibili.com",
            "http://localhost:1420",
            "bilibili.com:444",
        ] {
            assert!(destination(unsafe_url).is_err(), "{unsafe_url}");
        }
    }

    #[test]
    fn restore_episodes_without_login_redirects() {
        assert!(restorable(
            &destination("www.bilibili.com/video/BV1Q541167Qg?p=8").unwrap()
        ));
        assert!(!restorable(
            &destination("passport.bilibili.com/login").unwrap()
        ));
        assert!(!restorable(
            &destination("www.bilibili.com/?access_token=example").unwrap()
        ));
    }

    #[test]
    fn migrate_once_and_preserve_legacy() {
        let dir = std::env::temp_dir().join(format!("bgp-migration-{}", std::process::id()));
        fs::create_dir_all(&dir).unwrap();
        let old = dir.join("v1.json");
        let new = dir.join("v2/settings.json");
        let raw = r#"{"SeekSeconds":90,"MiniOpacity":0.1,"MiniX":-800,"LastUrl":"https://bad.test","PlayPause":{"Modifiers":2,"VirtualKey":83,"IsValid":true},"SeekBackward":null}"#;
        fs::write(&old, raw).unwrap();
        let mut settings = Settings::load(&new, &old).unwrap();
        assert_eq!(
            settings.prefs.play_pause,
            Binding {
                modifiers: 2,
                virtual_key: 83
            }
        );
        assert_eq!(settings.prefs.seek_backward.virtual_key, 103);
        assert_eq!(settings.prefs.seek_seconds, 60);
        assert_eq!(settings.prefs.mini_opacity, 0.35);
        assert_eq!(settings.last_url, HOME);
        assert_eq!(settings.mini_x, -800);
        settings.prefs.seek_seconds = 9;
        settings.save(&new).unwrap();
        assert_eq!(Settings::load(&new, &old).unwrap().prefs.seek_seconds, 9);
        assert_eq!(fs::read_to_string(old).unwrap(), raw);
        fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn installer_backup_survives_legacy_removal_and_never_overrides_v2() {
        let dir = std::env::temp_dir().join(format!("bgp-backup-{}", std::process::id()));
        fs::create_dir_all(&dir).unwrap();
        let old = dir.join("removed/settings.json");
        let new = dir.join("settings.json");
        let backup = dir.join("settings.v1.4.json");
        let raw = r#"{"SeekSeconds":17,"MiniX":-472,"MiniOpacity":0.65,"PlayPause":{"Modifiers":2,"VirtualKey":83}}"#;
        fs::write(&backup, raw).unwrap();
        let mut settings = Settings::load(&new, &old).unwrap();
        assert_eq!(settings.prefs.seek_seconds, 17);
        assert_eq!(settings.prefs.mini_opacity, 0.65);
        assert_eq!(settings.prefs.play_pause.virtual_key, 83);
        assert_eq!(settings.mini_x, -472);
        settings.prefs.seek_seconds = 11;
        settings.save(&new).unwrap();
        assert_eq!(Settings::load(&new, &old).unwrap().prefs.seek_seconds, 11);
        assert_eq!(fs::read_to_string(backup).unwrap(), raw);
        fs::remove_dir_all(dir).unwrap();
    }

    #[test]
    fn duplicate_shortcuts_except_disabled() {
        let mut prefs = Preferences::default();
        assert!(prefs.validate().is_ok());
        prefs.play_pause = prefs.seek_forward;
        assert!(prefs.validate().is_err());
        prefs.play_pause = Binding::new(0);
        prefs.seek_forward = Binding::new(0);
        assert!(prefs.validate().is_ok());
    }

    #[test]
    fn locked_window_always_has_an_exit() {
        let locked = Mode::Browse.toggle_lock();
        assert_eq!(locked, Mode::PassThrough);
        assert_eq!(locked.toggle_mini(), Mode::Browse);
        assert_eq!(locked.toggle_lock(), Mode::Mini);
        for scale in [1., 1.25, 1.5, 1.75, 2.] {
            assert_eq!(locked.bar(true, scale), 0);
            assert_eq!(Mode::Mini.bar(false, scale), 0);
            assert_eq!(Mode::Mini.bar(true, scale), (32. * scale) as u32);
            assert_eq!(Mode::Browse.bar(false, scale), (56. * scale) as u32);
        }
    }

    #[test]
    fn restore_negative_monitor_and_missing_display() {
        let area = Bounds {
            x: -1920,
            y: 0,
            width: 1920,
            height: 1040,
        };
        let saved = Bounds {
            x: -660,
            y: 72,
            width: 480,
            height: 270,
        };
        assert_eq!(saved.fit(area), saved);
        let primary = Bounds { x: 0, ..area };
        assert_eq!(
            saved.fit(primary),
            Bounds {
                x: 1416,
                y: 24,
                ..saved
            }
        );
        assert_eq!(area.fit(saved), saved);
    }
}
