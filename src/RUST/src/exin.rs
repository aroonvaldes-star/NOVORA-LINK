use crate::platform::config_dir;
use serde::{Deserialize, Serialize};
use std::collections::HashMap;
use std::fs;

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum ControllerArtKind {
    Xbox,
    DualShock4,
}

pub const PADDLE_ACTIONS: &[&str] = &[
    "Sin asignar",
    "A (Salto)",
    "B (Agachar)",
    "X (Recargar)",
    "Y (Arma)",
    "LB",
    "RB",
    "L3",
    "R3",
    "D-Pad Arriba",
    "D-Pad Abajo",
];

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct ExInSettings {
    pub enabled: bool,
    pub mode: String,
    pub pointer_sensitivity: i32,
    pub ui_mouse_sensitivity: i32,
    pub game_stick_sensitivity: i32,
    pub game_trigger_sensitivity: i32,
    pub paddles: [String; 4],
    #[serde(default)]
    pub profiles_by_device: HashMap<String, [String; 4]>,
}

impl Default for ExInSettings {
    fn default() -> Self {
        Self {
            enabled: true,
            mode: "Juego".to_string(),
            pointer_sensitivity: 20,
            ui_mouse_sensitivity: 20,
            game_stick_sensitivity: 85,
            game_trigger_sensitivity: 100,
            paddles: [
                "A (Salto)".to_string(),
                "B (Agachar)".to_string(),
                "X (Recargar)".to_string(),
                "Y (Arma)".to_string(),
            ],
            profiles_by_device: HashMap::new(),
        }
    }
}

impl ExInSettings {
    pub fn load() -> Self {
        let path = config_dir().join("exin.json");
        if let Ok(raw) = fs::read_to_string(&path) {
            if let Ok(mut parsed) = serde_json::from_str::<Self>(&raw) {
                parsed.pointer_sensitivity = parsed.pointer_sensitivity.clamp(5, 40);
                parsed.ui_mouse_sensitivity = parsed.ui_mouse_sensitivity.clamp(5, 40);
                parsed.game_stick_sensitivity = parsed.game_stick_sensitivity.clamp(25, 150);
                parsed.game_trigger_sensitivity = parsed.game_trigger_sensitivity.clamp(25, 200);
                return parsed;
            }
        }
        Self::default()
    }

    pub fn save(&self) {
        let _ = crate::storage::write_json_atomic("exin.json", self, false);
    }

    #[allow(dead_code)]
    pub fn load_profile_for_device(&mut self, device_name: &str) {
        if let Some(paddles) = self.profiles_by_device.get(device_name) {
            self.paddles = paddles.clone();
        }
    }

    #[allow(dead_code)]
    pub fn save_profile_for_device(&mut self, device_name: &str) {
        let key = device_name.trim();
        if !key.is_empty() {
            self.profiles_by_device
                .insert(key.to_string(), self.paddles.clone());
        }
        self.save();
    }
}

#[derive(Debug, Clone, Default)]
pub struct GamepadSnapshot {
    pub connected: bool,
    pub device_name: String,
    pub backend_name: String,
    /// Sticks normalized in -1.0..=1.0
    pub lx: f32,
    pub ly: f32,
    pub rx: f32,
    pub ry: f32,
    /// Triggers normalized in 0.0..=1.0
    pub lt: f32,
    pub rt: f32,
    /// Buttons
    pub btn_a: bool,
    pub btn_b: bool,
    pub btn_x: bool,
    pub btn_y: bool,
    pub btn_lb: bool,
    pub btn_rb: bool,
    pub btn_l3: bool,
    pub btn_r3: bool,
    pub btn_start: bool,
    pub btn_select: bool,
    pub dpad_up: bool,
    pub dpad_down: bool,
    pub dpad_left: bool,
    pub dpad_right: bool,
}

impl GamepadSnapshot {
    pub fn apply_stick_sensitivity(&self, pct: i32) -> (f32, f32, f32, f32) {
        let scale = (pct as f32 / 100.0).clamp(0.25, 1.5);
        (
            (self.lx * scale).clamp(-1.0, 1.0),
            (self.ly * scale).clamp(-1.0, 1.0),
            (self.rx * scale).clamp(-1.0, 1.0),
            (self.ry * scale).clamp(-1.0, 1.0),
        )
    }

    pub fn apply_trigger_sensitivity(&self, pct: i32) -> (f32, f32) {
        let scale = (pct as f32 / 100.0).clamp(0.25, 2.0);
        (
            (self.lt * scale).clamp(0.0, 1.0),
            (self.rt * scale).clamp(0.0, 1.0),
        )
    }

    /// Clears all live axes/buttons and connection state while preserving backend_name.
    pub fn reset_inputs(&mut self) {
        let backend = std::mem::take(&mut self.backend_name);
        *self = Self {
            backend_name: backend,
            ..Default::default()
        };
    }

    /// Encodes the current gamepad state into a compact 16-bit button bitmask
    /// compatible with standard Xbox/HID layouts (A..DpadRight).
    #[allow(dead_code)]
    pub fn button_bitmask(&self) -> u16 {
        let mut mask = 0u16;
        if self.btn_a { mask |= 1 << 0; }
        if self.btn_b { mask |= 1 << 1; }
        if self.btn_x { mask |= 1 << 2; }
        if self.btn_y { mask |= 1 << 3; }
        if self.btn_lb { mask |= 1 << 4; }
        if self.btn_rb { mask |= 1 << 5; }
        if self.btn_select { mask |= 1 << 6; }
        if self.btn_start { mask |= 1 << 7; }
        if self.btn_l3 { mask |= 1 << 8; }
        if self.btn_r3 { mask |= 1 << 9; }
        if self.dpad_up { mask |= 1 << 10; }
        if self.dpad_down { mask |= 1 << 11; }
        if self.dpad_left { mask |= 1 << 12; }
        if self.dpad_right { mask |= 1 << 13; }
        mask
    }
}

/// Pure-Rust cross-platform physical gamepad poller:
/// - Linux: reads kernel `/dev/input/js0..js7` joystick events without external C libraries.
/// - Windows: dynamically loads `xinput1_4.dll` / `xinput9_1_0.dll` via Win32 FFI.
pub struct NativeGamepadPoller {
    pub physical: GamepadSnapshot,
    #[cfg(target_os = "linux")]
    linux_file: Option<std::fs::File>,
    #[cfg(target_os = "linux")]
    linux_path: Option<String>,
    #[cfg(target_os = "linux")]
    scan_cooldown: u32,
    #[cfg(target_os = "windows")]
    xinput_fn: Option<XInputGetStateFn>,
}

#[cfg(target_os = "windows")]
#[repr(C)]
#[derive(Default, Clone, Copy)]
struct XInputGamepad {
    w_buttons: u16,
    b_left_trigger: u8,
    b_right_trigger: u8,
    s_thumb_lx: i16,
    s_thumb_ly: i16,
    s_thumb_rx: i16,
    s_thumb_ry: i16,
}

#[cfg(target_os = "windows")]
#[repr(C)]
#[derive(Default, Clone, Copy)]
struct XInputState {
    dw_packet_number: u32,
    gamepad: XInputGamepad,
}

#[cfg(target_os = "windows")]
type XInputGetStateFn = unsafe extern "system" fn(u32, *mut XInputState) -> u32;

impl NativeGamepadPoller {
    pub fn new() -> Self {
        #[cfg(target_os = "windows")]
        let xinput_fn = load_xinput();

        Self {
            physical: GamepadSnapshot {
                backend_name: if cfg!(target_os = "windows") {
                    "XInput Nativo".to_string()
                } else {
                    "Linux Joystick (/dev/input/js*)".to_string()
                },
                ..Default::default()
            },
            #[cfg(target_os = "linux")]
            linux_file: None,
            #[cfg(target_os = "linux")]
            linux_path: None,
            #[cfg(target_os = "linux")]
            scan_cooldown: 0,
            #[cfg(target_os = "windows")]
            xinput_fn,
        }
    }

    pub fn poll(&mut self) {
        #[cfg(target_os = "linux")]
        self.poll_linux();

        #[cfg(target_os = "windows")]
        self.poll_windows();
    }

    #[cfg(target_os = "linux")]
    fn poll_linux(&mut self) {
        use std::io::Read;
        use std::os::unix::fs::OpenOptionsExt;

        if self.linux_file.is_none() {
            if self.scan_cooldown > 0 {
                self.scan_cooldown -= 1;
                return;
            }
            self.scan_cooldown = 45;
            for idx in 0..8 {
                let path = format!("/dev/input/js{}", idx);
                if let Ok(file) = fs::OpenOptions::new()
                    .read(true)
                    .custom_flags(0x800) // O_NONBLOCK
                    .open(&path)
                {
                    let name = read_linux_js_name(idx).unwrap_or_else(|| format!("Mando USB/BT (js{})", idx));
                    self.linux_file = Some(file);
                    self.linux_path = Some(path);
                    self.physical.connected = true;
                    self.physical.device_name = name;
                    break;
                }
            }
            return;
        }

        let Some(file) = self.linux_file.as_mut() else {
            return;
        };

        let mut buf = [0u8; 8];
        loop {
            match file.read(&mut buf) {
                Ok(8) => {
                    let value = i16::from_le_bytes([buf[4], buf[5]]);
                    let ev_type = buf[6] & !0x80; // strip JS_EVENT_INIT
                    let number = buf[7];
                    match ev_type {
                        1 => {
                            let pressed = value != 0;
                            match number {
                                0 => self.physical.btn_a = pressed,
                                1 => self.physical.btn_b = pressed,
                                2 => self.physical.btn_x = pressed,
                                3 => self.physical.btn_y = pressed,
                                4 => self.physical.btn_lb = pressed,
                                5 => self.physical.btn_rb = pressed,
                                6 => self.physical.btn_select = pressed,
                                7 => self.physical.btn_start = pressed,
                                9 => self.physical.btn_l3 = pressed,
                                10 => self.physical.btn_r3 = pressed,
                                _ => {}
                            }
                        }
                        2 => {
                            let norm = (value as f32 / 32767.0).clamp(-1.0, 1.0);
                            let dead = if norm.abs() < 0.06 { 0.0 } else { norm };
                            match number {
                                0 => self.physical.lx = dead,
                                1 => self.physical.ly = dead,
                                2 => self.physical.lt = ((norm + 1.0) * 0.5).clamp(0.0, 1.0),
                                3 => self.physical.rx = dead,
                                4 => self.physical.ry = dead,
                                5 => self.physical.rt = ((norm + 1.0) * 0.5).clamp(0.0, 1.0),
                                6 => {
                                    self.physical.dpad_left = value < -10000;
                                    self.physical.dpad_right = value > 10000;
                                }
                                7 => {
                                    self.physical.dpad_up = value < -10000;
                                    self.physical.dpad_down = value > 10000;
                                }
                                _ => {}
                            }
                        }
                        _ => {}
                    }
                }
                Ok(_) => break,
                Err(e) if e.kind() == std::io::ErrorKind::WouldBlock => break,
                Err(_) => {
                    self.linux_file = None;
                    self.linux_path = None;
                    self.physical.reset_inputs();
                    break;
                }
            }
        }
    }

    #[cfg(target_os = "windows")]
    fn poll_windows(&mut self) {
        let Some(get_state) = self.xinput_fn else {
            return;
        };
        let mut found = false;
        for idx in 0..4u32 {
            let mut st = XInputState::default();
            let res = unsafe { get_state(idx, &mut st) };
            if res == 0 {
                let g = st.gamepad;
                let norm_stick = |v: i16| {
                    let n = (v as f32 / 32767.0).clamp(-1.0, 1.0);
                    if n.abs() < 0.08 { 0.0 } else { n }
                };
                self.physical.connected = true;
                self.physical.device_name = format!("Mando XInput #{}", idx + 1);
                self.physical.lx = norm_stick(g.s_thumb_lx);
                self.physical.ly = -norm_stick(g.s_thumb_ly);
                self.physical.rx = norm_stick(g.s_thumb_rx);
                self.physical.ry = -norm_stick(g.s_thumb_ry);
                self.physical.lt = g.b_left_trigger as f32 / 255.0;
                self.physical.rt = g.b_right_trigger as f32 / 255.0;
                self.physical.dpad_up = (g.w_buttons & 0x0001) != 0;
                self.physical.dpad_down = (g.w_buttons & 0x0002) != 0;
                self.physical.dpad_left = (g.w_buttons & 0x0004) != 0;
                self.physical.dpad_right = (g.w_buttons & 0x0008) != 0;
                self.physical.btn_start = (g.w_buttons & 0x0010) != 0;
                self.physical.btn_select = (g.w_buttons & 0x0020) != 0;
                self.physical.btn_l3 = (g.w_buttons & 0x0040) != 0;
                self.physical.btn_r3 = (g.w_buttons & 0x0080) != 0;
                self.physical.btn_lb = (g.w_buttons & 0x0100) != 0;
                self.physical.btn_rb = (g.w_buttons & 0x0200) != 0;
                self.physical.btn_a = (g.w_buttons & 0x1000) != 0;
                self.physical.btn_b = (g.w_buttons & 0x2000) != 0;
                self.physical.btn_x = (g.w_buttons & 0x4000) != 0;
                self.physical.btn_y = (g.w_buttons & 0x8000) != 0;
                found = true;
                break;
            }
        }
        if !found {
            self.physical.reset_inputs();
        }
    }
}

#[cfg(target_os = "linux")]
fn read_linux_js_name(idx: usize) -> Option<String> {
    let sysfs = format!("/sys/class/input/js{}/device/name", idx);
    fs::read_to_string(sysfs)
        .ok()
        .map(|s| s.trim().to_string())
        .filter(|s| !s.is_empty())
}

#[cfg(target_os = "windows")]
fn load_xinput() -> Option<XInputGetStateFn> {
    use std::ffi::c_void;
    extern "system" {
        fn LoadLibraryA(name: *const u8) -> *mut c_void;
        fn GetProcAddress(module: *mut c_void, proc_name: *const u8) -> *mut c_void;
    }
    for dll in [b"xinput1_4.dll\0".as_slice(), b"xinput9_1_0.dll\0".as_slice()] {
        let handle = unsafe { LoadLibraryA(dll.as_ptr()) };
        if !handle.is_null() {
            let sym = unsafe { GetProcAddress(handle, b"XInputGetState\0".as_ptr()) };
            if !sym.is_null() {
                let func: XInputGetStateFn = unsafe { std::mem::transmute(sym) };
                return Some(func);
            }
        }
    }
    None
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn resets_stuck_gamepad_inputs_on_disconnect() {
        let mut snap = GamepadSnapshot {
            connected: true,
            device_name: "Xbox Controller".to_string(),
            backend_name: "Linux Joystick (/dev/input/js*)".to_string(),
            lx: 0.9,
            ry: -0.7,
            lt: 1.0,
            btn_a: true,
            dpad_up: true,
            ..Default::default()
        };
        assert_ne!(snap.button_bitmask(), 0);
        snap.reset_inputs();
        assert!(!snap.connected);
        assert!(snap.device_name.is_empty());
        assert_eq!(snap.backend_name, "Linux Joystick (/dev/input/js*)");
        assert_eq!(snap.lx, 0.0);
        assert_eq!(snap.ry, 0.0);
        assert_eq!(snap.lt, 0.0);
        assert_eq!(snap.button_bitmask(), 0);
    }

    #[test]
    fn scales_sticks_and_triggers_within_bounds() {
        let snap = GamepadSnapshot {
            lx: 0.8,
            ly: -0.8,
            lt: 0.7,
            rt: 0.3,
            ..Default::default()
        };
        let (lx, ly, _, _) = snap.apply_stick_sensitivity(150);
        assert_eq!(lx, 1.0);
        assert_eq!(ly, -1.0);
        let (lt, rt) = snap.apply_trigger_sensitivity(200);
        assert_eq!(lt, 1.0);
        assert!((rt - 0.6).abs() < 1e-5);
    }

    #[test]
    fn roundtrips_exin_settings_and_device_profiles() {
        let mut settings = ExInSettings::default();
        settings.paddles = [
            "LB".into(),
            "RB".into(),
            "L3".into(),
            "R3".into(),
        ];
        settings
            .profiles_by_device
            .insert("DualShock 4".into(), settings.paddles.clone());
        let raw = serde_json::to_string(&settings).unwrap();
        let mut restored: ExInSettings = serde_json::from_str(&raw).unwrap();
        restored.paddles = Default::default();
        restored.load_profile_for_device("DualShock 4");
        assert_eq!(restored.paddles[0], "LB");
        assert_eq!(restored.paddles[3], "R3");
    }
}
