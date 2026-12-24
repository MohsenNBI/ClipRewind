use std::{
    ffi::c_void,
    ptr::null_mut,
    sync::atomic::{AtomicBool, AtomicU32, Ordering::*},
};
type H = *mut c_void;
#[repr(C)]
#[derive(Default, Copy, Clone, PartialEq, Eq)]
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
    fn UnhookWindowsHookEx(handle: H) -> i32;
    fn GetCursorPos(point: *mut Point) -> i32;
    fn CallNextHookEx(h: H, c: i32, w: usize, l: isize) -> isize;
    #[cfg(not(test))]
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
    fn PostThreadMessageW(thread: u32, msg: u32, w: usize, l: isize) -> i32;
    fn GetForegroundWindow() -> H;
    fn WindowFromPoint(point: Point) -> H;
    fn GetAncestor(window: H, flag: u32) -> H;
    fn GetClassNameW(window: H, name: *mut u16, count: i32) -> i32;
}
extern "system" {
    fn GetCurrentThreadId() -> u32;
    fn GetTickCount64() -> u64;
    fn GetModuleHandleW(name: *const u16) -> H;
}
static MS: AtomicU32 = AtomicU32::new(0);
static THREAD: AtomicU32 = AtomicU32::new(0);
static REPAIR: AtomicBool = AtomicBool::new(false);
static ACTIVE: AtomicU32 = AtomicU32::new(0);
// All state below is owned exclusively by the one listener thread. The WPF
// thread only accesses the atomics above.
static mut WINDOW: H = null_mut();
static mut HANDLE: H = null_mut();
static mut TARGET: H = null_mut();
static mut START: Point = Point { x: 0, y: 0 };
static mut TIMER: usize = 0;
static mut OPEN: bool = false;
static mut GENERATION: u32 = 0;
static mut LAST_INPUT: u64 = 0;
static mut LAST_RENEWAL: u64 = 0;
static mut HOLD_STARTED: u64 = 0;
static mut PREVIOUS: Option<Point> = None;
static mut ACTIVE_SINCE_POLL: bool = false;
static mut BROKEN: bool = false;
const SHOW: u32 = 0x8100;
const RELEASE: u32 = 0x8101;
const FAILED: u32 = 0x8102;
const WHEEL: u32 = 0x8103;
const DISMISS: u32 = 0x8104;
const RESTORED: u32 = 0x8105;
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
#[cfg(not(test))]
unsafe fn post(msg: u32, w: usize, l: isize) -> bool {
    PostMessageW(WINDOW, msg, w, l) != 0
}
#[cfg(test)]
unsafe fn post(_msg: u32, _w: usize, _l: isize) -> bool {
    true
}

unsafe fn stop_timer() {
    if TIMER != 0 {
        KillTimer(null_mut(), TIMER);
        TIMER = 0;
    }
}
unsafe fn dismiss() {
    stop_timer();
    ACTIVE.store(0, Release);
    if OPEN {
        OPEN = false;
        post(DISMISS, 0, 0);
    }
}

unsafe extern "system" fn tick(_: H, _: u32, id: usize, _: u32) {
    if id == 0 || TIMER != id {
        return;
    }
    // A recycled timer ID can still have a queued tick from a prior press.
    let elapsed = GetTickCount64().saturating_sub(HOLD_STARTED);
    if elapsed + 20 < MS.load(Relaxed) as u64 {
        return;
    }
    stop_timer();
    if elapsed >= 4000 || MS.load(Relaxed) == 0 || REPAIR.load(Acquire) {
        return;
    }
    GENERATION = GENERATION.wrapping_add(1).max(1);
    ACTIVE.store(GENERATION, Release);
    OPEN = post(SHOW, TARGET as usize, GENERATION as isize);
    if !OPEN {
        ACTIVE.store(0, Release);
    }
}

unsafe fn begin_hold(point: Point, delay: u32) -> bool {
    // A second physical press implies a missing release (desktop switch,
    // suspended machine, disconnected mouse). Never paste the stale choice.
    dismiss();
    if delay == 0 || tray_hit(point) {
        return false;
    }
    START = point;
    TARGET = GetForegroundWindow();
    HOLD_STARTED = GetTickCount64();
    TIMER = SetTimer(null_mut(), 0, delay, tick);
    TIMER != 0
}

unsafe extern "system" fn hook(c: i32, w: usize, l: isize) -> isize {
    if c >= 0 {
        let e = &*(l as *const Event);
        ACTIVE_SINCE_POLL = true;
        LAST_INPUT = GetTickCount64();
        if e.flags & 1 == 0 {
            let delay = MS.load(Relaxed);
            if delay == 0 || REPAIR.load(Acquire) {
                if OPEN || TIMER != 0 {
                    dismiss();
                }
            } else {
                match w {
                    0x204 => {
                        if begin_hold(e.p, delay) {
                            return 1;
                        }
                    }
                    0x200 if TIMER != 0 && moved(START, e.p) => {
                        stop_timer();
                        mouse_event(8, 0, 0, 0, 0);
                    }
                    0x205 if TIMER != 0 => {
                        stop_timer();
                        mouse_event(8 | 16, 0, 0, 0, 0);
                        return 1;
                    }
                    0x20a if OPEN => {
                        let delta = (e.data >> 16) as i16;
                        if post(WHEEL, 0, delta as isize) {
                            return 1;
                        }
                        dismiss();
                    }
                    0x205 if OPEN => {
                        OPEN = false;
                        ACTIVE.store(0, Release);
                        if !post(RELEASE, e.p.x as usize, e.p.y as isize) {
                            post(DISMISS, 0, 0);
                        }
                        return 1;
                    }
                    0x201 | 0x207 if OPEN => dismiss(),
                    _ => {}
                }
            }
        }
    }
    CallNextHookEx(null_mut(), c, w, l)
}

// Windows may silently discard a low-level hook after a timeout. No synthetic
// clicks are used for health checks. Only sample the pointer on this desktop.
fn needs_repair(
    requested: bool,
    missing: bool,
    idle_ms: u64,
    changed: bool,
    holding: bool,
    age_ms: u64,
) -> bool {
    // Movement alone cannot prove that the right button still reaches us.
    // Renew periodically between gestures, including on a stationary desktop.
    requested
        || missing
        || (idle_ms >= 1500 && changed)
        || (!holding && (idle_ms >= 10000 || age_ms >= 30000))
}
unsafe fn renew() {
    #[cfg(not(test))]
    let callback = hook;
    #[cfg(test)]
    let callback = pass_through;
    let next = SetWindowsHookExW(14, callback, GetModuleHandleW(std::ptr::null()), 0);
    if next.is_null() {
        if !BROKEN {
            post(FAILED, 0, 0);
        }
        BROKEN = true;
        return;
    }
    // Swap on the message-loop thread, never start a second listener.
    let previous = HANDLE;
    HANDLE = next;
    if !previous.is_null() && previous != next {
        UnhookWindowsHookEx(previous);
    }
    LAST_INPUT = GetTickCount64();
    LAST_RENEWAL = LAST_INPUT;
    if BROKEN {
        post(RESTORED, 0, 0);
    }
    BROKEN = false;
}
unsafe extern "system" fn health(_: H, _: u32, _: usize, _: u32) {
    let mut point = Point::default();
    let sample = if MS.load(Relaxed) != 0 && GetCursorPos(&mut point) != 0 {
        Some(point)
    } else {
        None
    };
    check_listener(sample);
}
unsafe fn check_listener(sample: Option<Point>) {
    let forced = REPAIR.swap(false, AcqRel);
    if MS.load(Relaxed) == 0 {
        dismiss();
        PREVIOUS = None;
        if !HANDLE.is_null() {
            UnhookWindowsHookEx(HANDLE);
            HANDLE = null_mut();
        }
        if BROKEN {
            post(RESTORED, 0, 0);
            BROKEN = false;
        }
        return;
    }
    let now = GetTickCount64();
    // A desktop may not expose cursor coordinates during a lock or session
    // transition. Installation and explicit recovery do not need coordinates.
    let changed = match (PREVIOUS, sample) {
        (Some(p), Some(q)) => p != q,
        _ => false,
    };
    // Keep the previous position until a callback or a successful refresh.
    // A single movement may have stopped by the next timer tick.
    if matches!(PREVIOUS, None) || ACTIVE_SINCE_POLL || forced {
        PREVIOUS = sample;
    }
    ACTIVE_SINCE_POLL = false;
    let idle = now.saturating_sub(LAST_INPUT);
    if (OPEN && idle >= 60000) || (TIMER != 0 && now.saturating_sub(HOLD_STARTED) >= 4000) {
        dismiss();
    }
    if needs_repair(
        forced,
        HANDLE.is_null() || BROKEN,
        idle,
        changed,
        OPEN || TIMER != 0,
        now.saturating_sub(LAST_RENEWAL),
    ) {
        dismiss();
        renew();
        PREVIOUS = sample;
    }
}

#[no_mangle]
pub extern "system" fn configure(ms: u32) {
    let previous = MS.swap(ms, AcqRel);
    if ms != previous {
        gesture_repair();
    }
}
#[no_mangle]
pub extern "system" fn gesture_repair() {
    REPAIR.store(true, Release);
    let thread = THREAD.load(Acquire);
    if thread != 0 {
        unsafe {
            PostThreadMessageW(thread, 0x8106, 0, 0);
        }
    }
}
#[no_mangle]
pub extern "system" fn gesture_active(id: u32) -> i32 {
    (id != 0 && ACTIVE.load(Acquire) == id && !REPAIR.load(Acquire)) as i32
}

#[no_mangle]
pub unsafe extern "system" fn gesture_listen(hwnd: H) {
    WINDOW = hwnd;
    let monitor = SetTimer(null_mut(), 0, 1000, health);
    if monitor == 0 {
        BROKEN = true;
        post(FAILED, 0, 0);
        return;
    }
    THREAD.store(GetCurrentThreadId(), Release);
    health(null_mut(), 0, monitor, 0);
    let mut msg = [0usize; 10];
    while GetMessageW(msg.as_mut_ptr(), null_mut(), 0, 0) > 0 {
        // MSG starts with HWND then UINT message on x64.
        if msg[0] == 0 && msg[1] as u32 == 0x8106 && REPAIR.load(Acquire) {
            health(null_mut(), 0, monitor, 0);
        } else {
            DispatchMessageW(msg.as_ptr());
        }
    }
    THREAD.store(0, Release);
    KillTimer(null_mut(), monitor);
    dismiss();
    if !HANDLE.is_null() {
        UnhookWindowsHookEx(HANDLE);
        HANDLE = null_mut();
    }
    PREVIOUS = None;
    BROKEN = true;
    post(FAILED, 0, 0);
}

// A test registration never captures, modifies or replays desktop input.
#[cfg(test)]
unsafe extern "system" fn pass_through(c: i32, w: usize, l: isize) -> isize {
    CallNextHookEx(null_mut(), c, w, l)
}
#[cfg(test)]
static TEST_LOCK: std::sync::Mutex<()> = std::sync::Mutex::new(());
#[test]
fn recover_removed_windows_registration() {
    let _lock = TEST_LOCK.lock().unwrap();
    unsafe {
        configure(450);
        check_listener(None);
        assert!(
            !HANDLE.is_null() && !BROKEN,
            "OS error {:?}, repair={} broken={}",
            std::io::Error::last_os_error(),
            REPAIR.load(Relaxed),
            { BROKEN }
        );
        // Simulate a silently removed hook: the owner retains a stale handle.
        assert_ne!(UnhookWindowsHookEx(HANDLE), 0);
        LAST_INPUT = GetTickCount64().saturating_sub(3000);
        ACTIVE_SINCE_POLL = false;
        PREVIOUS = Some(Point {
            x: -100000,
            y: -100000,
        });
        check_listener(Some(Point::default()));
        assert!(
            !HANDLE.is_null() && !BROKEN,
            "OS error {:?}, repair={} broken={}",
            std::io::Error::last_os_error(),
            REPAIR.load(Relaxed),
            { BROKEN }
        );
        assert_ne!(UnhookWindowsHookEx(HANDLE), 0);
        // Lost registration with no pointer sample, then sustained motion
        // with no right-button callbacks. Neither case relies on idle for 60s.
        LAST_INPUT = GetTickCount64().saturating_sub(25000);
        check_listener(None);
        assert_ne!(UnhookWindowsHookEx(HANDLE), 0);
        LAST_INPUT = GetTickCount64();
        LAST_RENEWAL = LAST_INPUT.saturating_sub(31000);
        check_listener(None);
        assert_ne!(UnhookWindowsHookEx(HANDLE), 0);
        // A session change must also recover without pointer motion.
        gesture_repair();
        check_listener(None);
        assert!(
            !HANDLE.is_null() && !BROKEN,
            "OS error {:?}, repair={} broken={}",
            std::io::Error::last_os_error(),
            REPAIR.load(Relaxed),
            { BROKEN }
        );
        configure(0);
        check_listener(None);
        assert!(HANDLE.is_null() && !OPEN && TIMER == 0);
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
fn hook_recovery_policy() {
    assert!(needs_repair(true, false, 0, false, true, 0)); // unlock or resume
    assert!(needs_repair(false, true, 0, false, false, 0)); // failed install
    assert!(needs_repair(false, false, 1800, true, false, 0)); // motion without callbacks
    assert!(needs_repair(false, false, 61000, false, false, 0));
    assert!(!needs_repair(false, false, 1200, true, true, 0));
    assert!(!needs_repair(false, false, 20000, false, true, 61000));
    assert!(needs_repair(false, false, 10000, false, false, 10000));
    assert!(needs_repair(false, false, 50, false, false, 31000));
    assert!(!needs_repair(false, false, 50, false, true, 31000));
}

#[test]
fn long_press_repeated_and_interrupted() {
    let _lock = TEST_LOCK.lock().unwrap();
    unsafe {
        configure(450);
        REPAIR.store(false, Release);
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
        let wheel = Event {
            data: (-120i16 as u16 as u32) << 16,
            ..e
        };
        assert_eq!(hook(0, 0x204, p), 1);
        tick(null_mut(), 0, TIMER, 0);
        assert!(!OPEN && TIMER != 0);
        HOLD_STARTED = GetTickCount64().saturating_sub(5000);
        tick(null_mut(), 0, TIMER, 0);
        assert!(!OPEN && TIMER == 0);
        for i in 0..2000 {
            assert_eq!(hook(0, 0x204, p), 1);
            assert!(TIMER != 0 && !OPEN);
            if i % 4 == 0 {
                // Another press before the pending timer received its release.
                assert_eq!(hook(0, 0x204, p), 1);
                assert!(TIMER != 0 && !OPEN);
            }
            HOLD_STARTED = GetTickCount64().saturating_sub(500);
            tick(null_mut(), 0, TIMER, 0);
            let id = GENERATION;
            assert!(OPEN && TIMER == 0 && gesture_active(id) == 1);
            assert_eq!(hook(0, 0x20a, &wheel as *const Event as isize), 1);
            if i % 3 == 0 {
                // New DOWN must recover even when the previous UP never arrived.
                assert_eq!(hook(0, 0x204, p), 1);
                assert!(!OPEN && TIMER != 0 && gesture_active(id) == 0);
                HOLD_STARTED = GetTickCount64().saturating_sub(500);
                tick(null_mut(), 0, TIMER, 0);
                assert!(OPEN && gesture_active(id) == 0);
            }
            assert_eq!(hook(0, 0x205, p), 1);
            assert!(!OPEN && TIMER == 0 && gesture_active(id) == 0);
        }
        assert_eq!(hook(0, 0x204, p), 1);
        gesture_repair();
        HOLD_STARTED = GetTickCount64().saturating_sub(500);
        tick(null_mut(), 0, TIMER, 0);
        assert!(!OPEN && TIMER == 0);
        configure(0);
        assert!(!begin_hold(e.p, 0));
    }
}
