//! Opt-in Windows companion. The only payload is a JPEG from the 3D pet canvas.
//! A one-slot channel decouples Tauri IPC from a slow USB/Wi-Fi client.
use std::{
    io::{BufRead, BufReader, Write},
    process::{Command, Stdio},
    sync::{atomic::{AtomicBool, Ordering}, mpsc::{sync_channel, SyncSender}, Arc, Mutex, OnceLock},
    time::Duration,
};
use tauri::{ipc::{InvokeBody,Request}, AppHandle, Emitter, Manager, WebviewWindow};

#[derive(Clone, Copy, Debug, PartialEq, Eq, serde::Serialize)]
pub struct MirrorView {
    epoch: u32,
    active: bool,
    prism: bool,
    size: u16,
    dx: i16,
    dy: i16,
    rotation: u8,
    mirror_x: bool,
    mirror_y: bool,
}

static VIEW: Mutex<MirrorView> = Mutex::new(MirrorView {
    // Older PetLink builds only issue VIEW when the display mode changes.
    epoch: 0, active: true, prism: false, size: 416, dx: 0, dy: 0,
    rotation: 0, mirror_x: false, mirror_y: true,
});

fn parse_view(line: &str, previous: MirrorView) -> Option<MirrorView> {
    fn flag(s: &str) -> Option<bool> {
        match s { "0" => Some(false), "1" => Some(true), _ => None }
    }
    let mut fields = line.split_ascii_whitespace();
    let command = fields.next()?;
    let epoch = fields.next()?.parse().ok()?;
    if command == "IDLE" && fields.next().is_none() {
        return Some(MirrorView { epoch, active: false, ..previous });
    }
    if command != "VIEW" { return None; }
    let v = MirrorView {
        epoch,
        active: true,
        prism: flag(fields.next()?)?,
        size: fields.next()?.parse().ok()?,
        dx: fields.next()?.parse().ok()?,
        dy: fields.next()?.parse().ok()?,
        rotation: fields.next()?.parse().ok()?,
        mirror_x: flag(fields.next()?)?,
        mirror_y: flag(fields.next()?)?,
    };
    if fields.next().is_some() || !(320..=480).contains(&v.size) || v.size % 8 != 0
        || v.rotation > 3 || v.dx.unsigned_abs() > (480 - v.size) / 2
        || v.dy.unsigned_abs() > ((640 - v.size) / 2).min(120) {
        return None;
    }
    Some(v)
}

struct Frame { epoch: u32, jpeg: Vec<u8> }
static QUEUE: OnceLock<SyncSender<Frame>> = OnceLock::new();
static PRIVACY: AtomicBool = AtomicBool::new(false);
static BLANK: AtomicBool = AtomicBool::new(false);
static LIVE: AtomicBool = AtomicBool::new(false);
static PORTABLE_LAUNCH: AtomicBool = AtomicBool::new(false);

// Windows login can start runtime/KuroCat.exe directly, without the launcher.
// Only adopt a previously initialized connection edition, never an unrelated
// desktop checkout. This runs before KuroCat loads settings or starts workers.
pub fn prepare_portable_launch() {
    if std::env::args_os().len() != 1 { return; }
    let Ok(exe) = std::env::current_exe() else { return };
    let Some(dir) = exe.parent() else { return };
    let Some(root) = dir.parent() else { return };
    let data = root.join(".local");
    if !dir.ends_with("runtime") || !dir.join("PetLink.exe").is_file()
        || !root.join("Start-KuroCat.cmd").is_file()
        || !data.join("kuro-cat-pet/settings.json").is_file() { return; }
    std::env::set_var("APPDATA", &data);
    std::env::set_var("WEBVIEW2_USER_DATA_FOLDER", data.join("WebView2"));
    PORTABLE_LAUNCH.store(true, Ordering::Release);
}

pub fn privacy(value: bool) {
    PRIVACY.store(value, Ordering::Release);
    if value { BLANK.store(true, Ordering::Release); }
}

fn blocked(paused: &AtomicBool) -> bool {
    // A locked session stops the renderer. Clear the last image even when
    // the WebView cannot deliver another frame or process a sleep event.
    #[cfg(windows)]
    if crate::input_hook::is_windows_display_sleeping() { return true; }
    paused.load(Ordering::Acquire) || PRIVACY.load(Ordering::Acquire)
}

pub fn start(paused: Arc<AtomicBool>, app: AppHandle) {
    if !std::env::args_os().any(|a| a == "--p4")
        && !(PORTABLE_LAUNCH.load(Ordering::Acquire) && crate::config::load_settings().autostart) {
        return;
    }
    let Ok(exe) = std::env::current_exe() else { return };
    let Some(dir) = exe.parent() else { return };
    let Ok(mut child) = Command::new(dir.join("PetLink.exe"))
        .current_dir(dir).env("PETLINK_PIPE_V3", "1").env("PETLINK_CAPTURE", "1")
        .stdin(Stdio::piped()).stdout(Stdio::piped()).spawn() else { return };
    let Some(mut out) = child.stdin.take() else { return };
    let Some(control) = child.stdout.take() else { return };
    let (tx,rx) = sync_channel::<Frame>(1);
    if QUEUE.set(tx).is_err() { return; }
    LIVE.store(true,Ordering::Release);
    std::thread::spawn(move || {
        for line in BufReader::new(control).lines().map_while(Result::ok) {
            let view = {
                let mut current = VIEW.lock().unwrap();
                let Some(view) = parse_view(&line, *current) else { continue };
                if *current == view { continue; }
                *current = view;
                view
            };
            let _ = app.emit_to("main", "pet-mirror-view", view);
        }
        // An idle renderer may never call pet_frame again to observe EOF.
        LIVE.store(false, Ordering::Release);
        let view = {
            let mut current = VIEW.lock().unwrap();
            current.active = false;
            *current
        };
        let _ = app.emit_to("main", "pet-mirror-view", view);
    });
    std::thread::spawn(move || {
        let smoke = std::env::var_os("CAT_PET_PIPE_TEST").is_some();
        let mut count=0;
        let mut blank_epoch = None;
        loop {
            let frame = rx.recv_timeout(Duration::from_millis(100)).ok();
            if !LIVE.load(Ordering::Acquire) || !matches!(child.try_wait(), Ok(None)) { break; }
            let blank = BLANK.swap(false,Ordering::AcqRel);
            let view = *VIEW.lock().unwrap();
            if !view.active {
                blank_epoch = None;
                continue;
            }
            let hide = blank || blocked(&paused);
            let epoch = view.epoch;
            let frame = frame.filter(|f| f.epoch == epoch);
            // Repeat a privacy blank after a view switch, even with no WebView frames.
            let bytes = if hide || (blank_epoch.is_some() && frame.is_none()) {
                if blank_epoch == Some(epoch) { continue; }
                blank_epoch = Some(epoch);
                Vec::new()
            } else if let Some(data) = frame {
                blank_epoch = None;
                data.jpeg
            } else { continue; };
            let mut header = [0; 8];
            header[..4].copy_from_slice(&(bytes.len() as u32).to_le_bytes());
            header[4..].copy_from_slice(&epoch.to_le_bytes());
            if out.write_all(&header).is_err()
                || out.write_all(&bytes).is_err() { break; }
            if smoke && !bytes.is_empty() {
                count+=1;
                if count==1 || count==10 || count==30 {
                    eprintln!("PetLink JPEG frames written: {count} ({} bytes)",bytes.len());
                }
            }
        }
        LIVE.store(false,Ordering::Release);
        drop(out);
        let _ = child.wait();
    });
}

#[tauri::command]
pub fn pet_ready(window: WebviewWindow) -> Option<MirrorView> {
    (window.label()=="main" && LIVE.load(Ordering::Acquire))
        .then(|| *VIEW.lock().unwrap())
}

#[tauri::command]
pub fn pet_blank(window: WebviewWindow) {
    if window.label()=="main" { BLANK.store(true,Ordering::Release); }
}

#[tauri::command]
pub fn pet_frame(window: WebviewWindow, request: Request<'_>) -> bool {
    if window.label()!="main" || !LIVE.load(Ordering::Acquire) { return false; }
    if blocked(&window.state::<crate::AppState>().paused_guard) {
        return true;
    }
    if let (Some(q),InvokeBody::Raw(data))=(QUEUE.get(),request.body()) {
        // Epoch belongs to the canvas sample, not the time the async encoder finished.
        let epoch = request.headers().get("x-pet-epoch")
            .and_then(|v| v.to_str().ok()).and_then(|v| v.parse::<u32>().ok());
        let view = *VIEW.lock().unwrap();
        if let Some(epoch) = epoch.filter(|e| view.active && *e == view.epoch) {
            if (32..=131072).contains(&data.len()) && data.starts_with(&[255,216]) && data.ends_with(&[255,217]) {
                let _ = q.try_send(Frame { epoch, jpeg: data.clone() });
            }
        }
    }
    true
}
