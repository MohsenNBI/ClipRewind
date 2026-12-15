use std::{
    ffi::c_void,
    ptr::null_mut,
    sync::atomic::{AtomicU32, Ordering::*},
};
type H = *mut c_void;
#[repr(C)]
#[derive(Default, Copy, Clone)]
struct Point {
    x: i32,
    y: i32,
}
#[repr(C)]
struct Event {
    p: Point,
    data: u32,
    flags: u32,
    time: u32,
    extra: usize,
}
#[link(name = "user32")]
extern "system" {
    fn SetWindowsHookExW(
        id: i32,
        f: unsafe extern "system" fn(i32, usize, isize) -> isize,
        module: H,
        tid: u32,
    ) -> H;
    fn CallNextHookEx(h: H, c: i32, w: usize, l: isize) -> isize;
    fn PostMessageW(h: H, msg: u32, w: usize, l: isize) -> i32;
    fn mouse_event(flags: u32, x: u32, y: u32, data: u32, extra: usize);
    fn SetTimer(
        h: H,
        id: usize,
        ms: u32,
        f: unsafe extern "system" fn(H, u32, usize, u32),
    ) -> usize;
    fn KillTimer(h: H, id: usize) -> i32;
    fn GetMessageW(m: *mut usize, h: H, min: u32, max: u32) -> i32;
    fn DispatchMessageW(m: *const usize) -> isize;
    fn GetForegroundWindow() -> H;
    fn WindowFromPoint(point: Point) -> H;
    fn GetAncestor(window: H, flag: u32) -> H;
    fn GetClassNameW(window: H, name: *mut u16, count: i32) -> i32;
}
extern "system" {
    fn GetModuleHandleW(name: *const u16) -> H;
}
static MS: AtomicU32 = AtomicU32::new(0);
static mut WINDOW: H = null_mut();
static mut TARGET: H = null_mut();
static mut START: Point = Point { x: 0, y: 0 };
static mut TIMER: usize = 0;
static mut OPEN: bool = false;
fn moved(a: Point, b: Point) -> bool {
    a.x.abs_diff(b.x) > 6 || a.y.abs_diff(b.y) > 6
}
fn is_tray_class(class: &[u16]) -> bool {
    [
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "TrayNotifyWnd",
    ]
    .iter()
    .any(|name| class.iter().copied().eq(name.encode_utf16()))
}
unsafe fn tray_hit(p: Point) -> bool {
    let child = WindowFromPoint(p);
    if child.is_null() {
        return false;
    }
    let root = GetAncestor(child, 2); // GA_ROOT
    let mut name = [0u16; 96];
    let n = GetClassNameW(root, name.as_mut_ptr(), name.len() as i32);
    n > 0 && is_tray_class(&name[..n as usize])
}
unsafe fn cancel() {
    KillTimer(null_mut(), TIMER);
    TIMER = 0;
}
unsafe extern "system" fn tick(_: H, _: u32, id: usize, _: u32) {
    if TIMER == id {
        cancel();
        OPEN = true;
        PostMessageW(WINDOW, 0x8100, TARGET as usize, 0);
    }
}
unsafe extern "system" fn hook(c: i32, w: usize, l: isize) -> isize {
    if c >= 0 {
        let e = &*(l as *const Event);
        if e.flags & 1 == 0 {
            match w {
                0x204 if MS.load(Relaxed) > 0 && !OPEN && TIMER == 0 => {
                    // Preserve native taskbar and notification-area button-down/up events.
                    if tray_hit(e.p) {
                        return CallNextHookEx(null_mut(), c, w, l);
                    }
                    START = e.p;
                    TARGET = GetForegroundWindow();
                    TIMER = SetTimer(null_mut(), 0, MS.load(Relaxed), tick);
                    if TIMER != 0 {
                        return 1;
                    }
                }
                0x200 if TIMER != 0 && moved(START, e.p) => {
                    cancel();
                    mouse_event(8, 0, 0, 0, 0);
                }
                0x205 if TIMER != 0 => {
                    cancel();
                    mouse_event(8 | 16, 0, 0, 0, 0);
                    return 1;
                }
                0x20a if OPEN => {
                    let delta = (e.data >> 16) as i16;
                    PostMessageW(WINDOW, 0x8103, 0, delta as isize);
                    return 1;
                }
                0x205 if OPEN => {
                    OPEN = false;
                    PostMessageW(WINDOW, 0x8101, e.p.x as usize, e.p.y as isize);
                    return 1;
                }
                _ => {}
            }
        }
    }
    CallNextHookEx(null_mut(), c, w, l)
}
#[no_mangle]
pub extern "system" fn configure(ms: u32) {
    MS.store(ms, Relaxed)
}
#[no_mangle]
pub unsafe extern "system" fn gesture_listen(hwnd: H) {
    WINDOW = hwnd;
    if SetWindowsHookExW(14, hook, GetModuleHandleW(std::ptr::null()), 0).is_null() {
        PostMessageW(hwnd, 0x8102, 0, 0);
        return;
    }
    let mut msg = [0usize; 10];
    while GetMessageW(msg.as_mut_ptr(), null_mut(), 0, 0) > 0 {
        DispatchMessageW(msg.as_ptr());
    }
}
#[test]
fn tray_bypass() {
    for name in [
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow",
        "TopLevelWindowForOverflowXamlIsland",
        "TrayNotifyWnd",
    ] {
        assert!(is_tray_class(&name.encode_utf16().collect::<Vec<_>>()));
    }
    assert!(!is_tray_class(&"Edit".encode_utf16().collect::<Vec<_>>()));
}
#[test]
fn threshold() {
    let a = Point { x: -120, y: 70 };
    assert!(!moved(a, Point { x: -114, y: 69 }));
    assert!(moved(a, Point { x: -127, y: 70 }));
}

#[test]
fn long_press_and_release() {
    unsafe {
        configure(450);
        let e = Event {
            p: Point {
                x: -100000,
                y: -100000,
            },
            data: 0,
            flags: 0,
            time: 0,
            extra: 0,
        };
        let p = &e as *const Event as isize;
        assert_eq!(hook(0, 0x204, p), 1);
        assert!(TIMER != 0 && !OPEN);
        tick(null_mut(), 0, TIMER, 0);
        assert!(OPEN && TIMER == 0);
        let wheel = Event {
            data: (-120i16 as u16 as u32) << 16,
            ..e
        };
        assert_eq!(hook(0, 0x20a, &wheel as *const Event as isize), 1);
        assert!(OPEN);
        assert_eq!(hook(0, 0x205, p), 1);
        assert!(!OPEN);
    }
}
