use crate::model::Binding;
use std::{ptr::null_mut, sync::mpsc, thread, time::Duration};
use tauri::AppHandle;
use windows_sys::Win32::{
    System::Threading::GetCurrentThreadId,
    UI::{
        Input::KeyboardAndMouse::{RegisterHotKey, UnregisterHotKey, MOD_NOREPEAT},
        WindowsAndMessaging::{
            GetMessageW, PeekMessageW, PostThreadMessageW, MSG, PM_NOREMOVE, WM_APP, WM_HOTKEY,
            WM_QUIT,
        },
    },
};

const REBIND: u32 = WM_APP + 1;
const ACTIONS: [&str; 5] = ["backward", "play", "forward", "lock", "mini"];
const LABELS: [&str; 5] = ["快退", "播放 / 暂停", "快进", "鼠标穿透", "置顶小窗"];
type Request = (Option<[Binding; 5]>, mpsc::Sender<Vec<&'static str>>);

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
                                            conflicts.push(LABELS[i]);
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

    pub fn bind(&self, keys: Option<[Binding; 5]>) -> Result<Vec<&'static str>, String> {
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
