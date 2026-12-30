use crate::model::{Bounds, Mode};
use tauri::{LogicalSize, Manager, PhysicalPosition, PhysicalSize, Rect, Window};
use windows_sys::Win32::Foundation::{GetLastError, SetLastError};
use windows_sys::Win32::UI::WindowsAndMessaging::{
    GetWindowLongPtrW, SetLayeredWindowAttributes, SetWindowLongPtrW, GWL_EXSTYLE, LWA_ALPHA,
    WS_EX_LAYERED,
};

pub type Result<T = ()> = std::result::Result<T, Box<dyn std::error::Error>>;

pub fn bounds(win: &Window) -> Result<Bounds> {
    let pos = win.outer_position()?;
    let size = win.inner_size()?;
    Ok(Bounds {
        x: pos.x,
        y: pos.y,
        width: size.width,
        height: size.height,
    })
}

pub fn place(win: &Window, saved: Bounds, mini: bool) -> Result {
    let monitor = if (saved.x, saved.y) == (-1, -1) {
        win.current_monitor()?
    } else {
        win.monitor_from_point(
            saved.x as f64 + saved.width as f64 / 2.,
            saved.y as f64 + saved.height as f64 / 2.,
        )?
    }
    .or(win.primary_monitor()?)
    .ok_or("找不到显示器")?;
    let area = monitor.work_area();
    let minimum: LogicalSize<f64> = if mini {
        LogicalSize::new(280., 160.)
    } else {
        LogicalSize::new(380., 300.)
    };
    let min = minimum.to_physical::<u32>(monitor.scale_factor());
    let adjusted = Bounds {
        width: saved.width.max(min.width),
        height: saved.height.max(min.height),
        ..saved
    }
    .fit(Bounds {
        x: area.position.x,
        y: area.position.y,
        width: area.size.width,
        height: area.size.height,
    });
    win.set_min_size(Some(minimum))?;
    win.set_decorations(!mini)?;
    win.set_always_on_top(mini)?;
    win.set_position(PhysicalPosition::new(adjusted.x, adjusted.y))?;
    win.set_size(PhysicalSize::new(adjusted.width, adjusted.height))?;
    Ok(())
}

pub fn interaction(win: &Window, mode: Mode, opacity: f64) -> Result {
    let locked = mode == Mode::PassThrough;
    win.set_ignore_cursor_events(locked)?;
    win.set_focusable(!locked)?;
    let alpha = if mode == Mode::Browse {
        255
    } else {
        (255. * opacity).round() as u8
    };
    let hwnd = win.hwnd()?.0;
    // Tauri manages WS_EX_TRANSPARENT. Keep WS_EX_LAYERED for translucent
    // unlocked windows too, and remove it again when returning to the browser.
    unsafe {
        // Both APIs may return zero on success when the original style is empty.
        SetLastError(0);
        let style = GetWindowLongPtrW(hwnd, GWL_EXSTYLE);
        if style == 0 && GetLastError() != 0 {
            return Err(std::io::Error::last_os_error().into());
        }
        let layered = alpha < 255 || locked;
        let next = if layered {
            style | WS_EX_LAYERED as isize
        } else {
            style & !(WS_EX_LAYERED as isize)
        };
        if next != style {
            SetLastError(0);
            if SetWindowLongPtrW(hwnd, GWL_EXSTYLE, next) == 0 && GetLastError() != 0 {
                return Err(std::io::Error::last_os_error().into());
            }
        }
        if layered && SetLayeredWindowAttributes(hwnd, 0, alpha, LWA_ALPHA) == 0 {
            return Err(std::io::Error::last_os_error().into());
        }
    }
    Ok(())
}

pub fn layout(win: &Window, mode: Mode, hover: bool) -> Result {
    let size = win.inner_size()?;
    if size.width == 0 || size.height == 0 {
        return Ok(());
    }
    let height = mode.bar(hover, win.scale_factor()?).min(size.height - 1);
    let rect = |top: u32, height: u32| Rect {
        position: PhysicalPosition::new(0, top as i32).into(),
        size: PhysicalSize::new(size.width, height).into(),
    };
    let bar = win.get_webview("controls").ok_or("工具栏未就绪")?;
    let player = win.get_webview("player").ok_or("播放器未就绪")?;
    if height == 0 {
        bar.hide()?;
    } else {
        bar.set_bounds(rect(0, height))?;
        bar.show()?;
    }
    player.set_bounds(rect(height, size.height - height))?;
    Ok(())
}

pub fn hovered(win: &Window) -> Result<bool> {
    if !win.is_visible()? || win.is_minimized()? {
        return Ok(false);
    }
    let p = win.cursor_position()?;
    let b = bounds(win)?;
    Ok((b.x..b.x + b.width as i32).contains(&(p.x as i32))
        && (b.y..b.y + b.height as i32).contains(&(p.y as i32)))
}
