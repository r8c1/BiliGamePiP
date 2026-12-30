use crate::model::Binding;
use std::{ptr::null_mut, sync::mpsc, thread, time::Duration};
use tauri::AppHandle;
use windows_sys::Win32::{
    System::Threading::GetCurrentThreadId,
    UI::{
        Input::KeyboardAndMouse::{
            GetKeyNameTextW, GetKeyState, MapVirtualKeyW, RegisterHotKey, UnregisterHotKey,
            MAPVK_VK_TO_VSC_EX, MOD_NOREPEAT, VK_NUMLOCK,
        },
        WindowsAndMessaging::{
            GetMessageW, PeekMessageW, PostThreadMessageW, MSG, PM_NOREMOVE, WM_APP, WM_HOTKEY,
            WM_QUIT,
        },
    },
};

const REBIND: u32 = WM_APP + 1;
const ACTIONS: [&str; 5] = ["backward", "play", "forward", "lock", "mini"];
type Request = (Option<[Binding; 5]>, mpsc::Sender<Vec<Binding>>);

pub fn lock_notice(binding: Option<Binding>) -> String {
    let tray = "左键点托盘返回选片";
    let Some(key) = binding.filter(|b| b.virtual_key != 0) else {
        return format!("鼠标穿透已开启，{tray}");
    };
    let vk = key.virtual_key;
    let name = match vk {
        96..=105 => format!("Num{}", vk - 96),
        110 => "Num.".into(),
        48..=57 | 65..=90 => (vk as u8 as char).to_string(),
        _ => {
            let mut buf = [0u16; 64];
            let scan = unsafe { MapVirtualKeyW(vk, MAPVK_VK_TO_VSC_EX) };
            let extended = if scan & 0xff00 == 0xe000 { 1 << 24 } else { 0 };
            let code = ((scan & 0xff) << 16) | extended;
            let len = unsafe { GetKeyNameTextW(code as i32, buf.as_mut_ptr(), buf.len() as i32) };
            if len <= 0 {
                return format!("鼠标穿透已开启，{tray}");
            }
            String::from_utf16_lossy(&buf[..len as usize])
        }
    };
    let mut parts: Vec<_> = [(2, "Ctrl"), (1, "Alt"), (4, "Shift"), (8, "Win")]
        .into_iter()
        .filter_map(|(flag, label)| (key.modifiers & flag != 0).then_some(label))
        .collect();
    parts.push(&name);
    let prefix =
        if matches!(vk, 96..=105 | 110) && unsafe { GetKeyState(VK_NUMLOCK as i32) } & 1 == 0 {
            "开启 Num Lock 后"
        } else {
            ""
        };
    format!(
        "鼠标穿透已开启，{prefix}按 {} 解锁，或{tray}",
        parts.join(" + ")
    )
}

pub struct Hotkeys {
    id: u32,
    tx: mpsc::Sender<Request>,
}

impl Hotkeys {
    pub fn start(app: AppHandle) -> Result<Self, String> {
        let (ready, wait) = mpsc::channel();
        let (tx, rx) = mpsc::channel::<Request>();
        thread::Builder::new()
            .name("global-shortcuts".into())
            .spawn(move || {
                // Null HWND associates the hotkeys with this thread's queue. Create it
                // before publishing the thread ID, then block instead of busy polling.
                unsafe {
                    let mut msg = MSG::default();
                    PeekMessageW(&mut msg, null_mut(), 0, 0, PM_NOREMOVE);
                    if ready.send(GetCurrentThreadId()).is_err() {
                        return;
                    }
                    let mut registered = Vec::new();
                    while GetMessageW(&mut msg, null_mut(), 0, 0) > 0 {
                        match msg.message {
                            REBIND => {
                                let Ok((bindings, reply)) = rx.recv() else {
                                    break;
                                };
                                for id in registered.drain(..) {
                                    UnregisterHotKey(null_mut(), id);
                                }
                                let mut conflicts = Vec::new();
                                if let Some(bindings) = bindings {
                                    for (i, key) in bindings.iter().enumerate() {
                                        if key.virtual_key == 0 {
                                            continue;
                                        }
                                        let flags = if i == 0 || i == 2 { 0 } else { MOD_NOREPEAT };
                                        if RegisterHotKey(
                                            null_mut(),
                                            i as i32,
                                            key.modifiers | flags,
                                            key.virtual_key,
                                        ) != 0
                                        {
                                            registered.push(i as i32);
                                        } else {
                                            conflicts.push(*key);
                                        }
                                    }
                                }
                                let _ = reply.send(conflicts);
                            }
                            WM_HOTKEY => {
                                if let Some(action) = ACTIONS.get(msg.wParam) {
                                    crate::desktop::dispatch(&app, action);
                                }
                            }
                            _ => {}
                        }
                    }
                    for id in registered {
                        UnregisterHotKey(null_mut(), id);
                    }
                }
            })
            .map_err(|e| e.to_string())?;
        Ok(Self {
            id: wait.recv().map_err(|e| e.to_string())?,
            tx,
        })
    }

    pub fn bind(&self, keys: Option<[Binding; 5]>) -> Result<Vec<Binding>, String> {
        let (tx, rx) = mpsc::channel();
        self.tx.send((keys, tx)).map_err(|e| e.to_string())?;
        if unsafe { PostThreadMessageW(self.id, REBIND, 0, 0) } == 0 {
            return Err("无法更新系统快捷键".into());
        }
        rx.recv_timeout(Duration::from_secs(2))
            .map_err(|_| "快捷键注册超时".into())
    }
}

impl Drop for Hotkeys {
    fn drop(&mut self) {
        unsafe {
            PostThreadMessageW(self.id, WM_QUIT, 0, 0);
        }
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn lock_notice_uses_only_an_available_shortcut() {
        let key = Binding {
            modifiers: 6,
            virtual_key: 75,
        };
        let notice = lock_notice(Some(key));
        assert!(notice.contains("Ctrl + Shift + K"));
        assert!(notice.contains("左键点托盘"));
        let disabled = Binding {
            modifiers: 0,
            virtual_key: 0,
        };
        assert_eq!(lock_notice(Some(disabled)), lock_notice(None));
        assert!(lock_notice(None).contains("左键点托盘"));
        assert!(!lock_notice(None).contains("按 "));
    }
}
