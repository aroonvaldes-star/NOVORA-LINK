use crate::adb::{self, AdbDevice, AndroidDeviceMetrics};
use crate::control::{
    self, ControlIdentity, ControlInvitation, ControlPushState, ControlServerStatus,
    CONTROL_LAN_PORT, CONTROL_USB_PORT, PROTOCOL_VERSION,
};
use crate::vision_engine::VisionLiveBridge;
use crate::exin::{ControllerArtKind, ExInSettings, GamepadSnapshot, NativeGamepadPoller};
use crate::integration::IntegrationState;
use crate::layout::UiLayoutSpec;
use crate::link_engine::{self, InternetProbeResult, LinkEngineState, LinkLiveBridge};
use crate::platform::{self, HostSystemMetrics};
use crate::storage::AppPersistentSettings;
use crate::streaming::{self, StartStreamParams, StreamingBridge, StreamingState};
use crate::vision::{self, HwAccelProbeResult, VisionRuntimeState};
use std::collections::HashMap;
use std::net::Ipv4Addr;
use std::path::PathBuf;
use std::sync::{mpsc, Arc};
use std::time::Instant;
use tokio::sync::{watch, Mutex};

pub enum AppEvent {
    StatusMessage(String, StatusKind),
    AdbDevices(Result<Vec<AdbDevice>, String>),
    AndroidMetrics(Result<AndroidDeviceMetrics, String>),
    ControlEvent { message: String, peer: Option<String> },
    ControlError(String),
    HwProbeDone(HwAccelProbeResult),
    InternetProbeDone(InternetProbeResult),
    FilePushDone(Result<(String, String, u64, String), String>),
    NovoraPullDone(Result<(u64, u64, Vec<String>), String>),
    NovoraFolderListed(Result<Vec<String>, String>),
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum StatusKind {
    Info,
    Success,
    Warning,
    Error,
}

pub struct AppState {
    pub rt: tokio::runtime::Runtime,
    pub event_tx: mpsc::Sender<AppEvent>,
    pub event_rx: mpsc::Receiver<AppEvent>,

    // UI & layout
    pub layout: UiLayoutSpec,
    pub active_tab: String,
    pub dark: bool,
    pub language: String,
    pub qr_mode_pairing: bool,
    pub dynamic_mode: bool,
    pub tab_changed_at: Instant,
    pub card_hover_progress: HashMap<String, f32>,
    pub show_guide_modal: bool,
    pub status_message: String,
    pub status_kind: StatusKind,
    #[allow(dead_code)]
    pub update_status: String,

    // Host & ADB
    pub host_metrics: HostSystemMetrics,
    pub last_host_sample: Instant,
    pub last_metrics_poll: Instant,
    pub lan_ips: Vec<Ipv4Addr>,
    pub selected_lan_ip: usize,
    pub adb_devices: Vec<AdbDevice>,
    pub selected_adb_idx: usize,
    pub adb_status: String,
    pub android_metrics: Option<AndroidDeviceMetrics>,

    // Control TLS/LAN + USB servers (run simultaneously just like LinuxControlHost!)
    pub identity: Option<ControlIdentity>,
    pub control_status: ControlServerStatus,
    pub lan_pairing_shared: Arc<Mutex<(String, String, i64)>>,
    pub usb_pairing_shared: Arc<Mutex<(String, String, i64)>>,
    pub control_push_tx: watch::Sender<ControlPushState>,
    pub last_control_revision: i64,
    pub lan_shutdown: Option<watch::Sender<bool>>,
    pub usb_shutdown: Option<watch::Sender<bool>>,
    pub usb_bootstrapped_serial: Option<String>,

    // Engines
    pub vision: VisionRuntimeState,
    pub vision_bridge: VisionLiveBridge,
    pub vision_window_open: bool,
    pub link: LinkEngineState,
    pub link_bridge: LinkLiveBridge,
    pub exin_settings: ExInSettings,
    pub controller_art_kind: ControllerArtKind,
    pub gamepad_poller: NativeGamepadPoller,
    pub virtual_gamepad: GamepadSnapshot,
    pub streaming: StreamingState,
    pub streaming_bridge: StreamingBridge,
    pub integration: IntegrationState,
}

impl AppState {
    pub fn new() -> Self {
        let rt = tokio::runtime::Builder::new_multi_thread()
            .enable_all()
            .worker_threads(4)
            .build()
            .expect("Failed to create Tokio runtime");

        let (event_tx, event_rx) = mpsc::channel();
        let layout = UiLayoutSpec::load_embedded();
        let saved_app = AppPersistentSettings::load();
        let active_tab = saved_app
            .as_ref()
            .map(|s| s.active_tab.clone())
            .unwrap_or_else(|| layout.active_tab.clone());
        let dark = saved_app.as_ref().map(|s| s.dark).unwrap_or(layout.dark);
        let language = saved_app
            .as_ref()
            .map(|s| s.language.clone())
            .unwrap_or_else(|| "es".to_string());
        let controller_art_kind = saved_app
            .as_ref()
            .map(|s| {
                if s.controller_art == "DualShock4" {
                    ControllerArtKind::DualShock4
                } else {
                    ControllerArtKind::Xbox
                }
            })
            .unwrap_or(ControllerArtKind::Xbox);
        let mut vision = VisionRuntimeState::default();
        let mut link = LinkEngineState::default();
        let mut integration = IntegrationState::default();
        if let Some(ref s) = saved_app {
            vision.settings = s.vision.clone();
            link.experimental.enabled = s.link_exp_enabled;
            link.experimental.le_cap_mbps = s.link_le_cap_mbps;
            link.experimental.ve_cap_mbps = s.link_ve_cap_mbps;
            link.experimental.files_cap_mbps = s.link_files_cap_mbps;
            integration.clipboard_sync_enabled = s.clipboard_sync_enabled;
        }
        let lan_ips = platform::detect_lan_ipv4s();

        let identity = ControlIdentity::load_or_create().ok();
        let mut control_status = ControlServerStatus::default();
        if let Some(ip) = lan_ips.first() {
            control_status.bind_ip = ip.to_string();
        }
        if let Some(ref id) = identity {
            control_status.fingerprint = id.fingerprint.clone();
        }

        let exin_settings = ExInSettings::load();
        let host_metrics = platform::sample_host_metrics();

        let (control_push_tx, _) = watch::channel(ControlPushState::default());
        let vision_bridge = VisionLiveBridge::new();
        let link_bridge = LinkLiveBridge::new();

        let mut app = Self {
            rt,
            event_tx,
            event_rx,
            layout,
            active_tab,
            dark,
            language,
            qr_mode_pairing: false,
            dynamic_mode: false,
            tab_changed_at: Instant::now(),
            card_hover_progress: HashMap::new(),
            show_guide_modal: false,
            status_message: "NOVORA listo.".to_string(),
            status_kind: StatusKind::Success,
            update_status: "Versión instalada: NOVORA-LINK 1.4.13".to_string(),
            host_metrics,
            last_host_sample: Instant::now(),
            last_metrics_poll: Instant::now(),
            lan_ips,
            selected_lan_ip: 0,
            adb_devices: Vec::new(),
            selected_adb_idx: 0,
            adb_status: "Buscando teléfonos ADB...".to_string(),
            android_metrics: None,
            identity,
            control_status,
            lan_pairing_shared: Arc::new(Mutex::new(("------".to_string(), String::new(), 0))),
            usb_pairing_shared: Arc::new(Mutex::new(("------".to_string(), String::new(), 0))),
            control_push_tx,
            last_control_revision: 1,
            lan_shutdown: None,
            usb_shutdown: None,
            usb_bootstrapped_serial: None,
            vision,
            vision_bridge,
            vision_window_open: false,
            link,
            link_bridge,
            exin_settings,
            controller_art_kind,
            gamepad_poller: NativeGamepadPoller::new(),
            virtual_gamepad: GamepadSnapshot::default(),
            streaming: StreamingState::default(),
            streaming_bridge: StreamingBridge::new(),
            integration,
        };

        // Auto-start LAN Control + UDP Discovery (27215 / 27216) & ADB discovery right on startup!
        app.start_lan_control();
        app.refresh_adb_devices();
        app.probe_vision_hwaccel();
        app
    }

    pub fn set_status(&mut self, msg: impl Into<String>, kind: StatusKind) {
        self.status_message = msg.into();
        self.status_kind = kind;
    }

    pub fn save_app_settings(&self) {
        let s = AppPersistentSettings {
            dark: self.dark,
            language: self.language.clone(),
            active_tab: self.active_tab.clone(),
            controller_art: match self.controller_art_kind {
                ControllerArtKind::DualShock4 => "DualShock4".to_string(),
                ControllerArtKind::Xbox => "Xbox".to_string(),
            },
            vision: self.vision.settings.clone(),
            link_exp_enabled: self.link.experimental.enabled,
            link_le_cap_mbps: self.link.experimental.le_cap_mbps,
            link_ve_cap_mbps: self.link.experimental.ve_cap_mbps,
            link_files_cap_mbps: self.link.experimental.files_cap_mbps,
            clipboard_sync_enabled: self.integration.clipboard_sync_enabled,
        };
        s.save();
    }

    pub fn revoke_all_trusted_devices(&mut self) {
        if let Some(id) = self.identity.clone() {
            let tx = self.event_tx.clone();
            self.rt.spawn(async move {
                let n = id.revoke_all_trusted().await;
                let _ = tx.send(AppEvent::StatusMessage(
                    format!("Acceso revocado ({} dispositivo(s) eliminados del almacén de confianza).", n),
                    StatusKind::Info,
                ));
            });
        }
    }

    pub fn copy_text_to_clipboard(&mut self, text: &str, ok_msg: &str) {
        match arboard::Clipboard::new().and_then(|mut cb| cb.set_text(text.to_string())) {
            Ok(()) => self.set_status(ok_msg, StatusKind::Success),
            Err(e) => self.set_status(format!("Portapapeles no disponible: {}", e), StatusKind::Warning),
        }
    }

    pub fn switch_tab(&mut self, tab: &str) {
        if self.active_tab != tab {
            self.active_tab = tab.to_string();
            self.tab_changed_at = Instant::now();
            self.save_app_settings();
        }
    }

    pub fn selected_adb_serial(&self) -> Option<String> {
        self.adb_devices
            .get(self.selected_adb_idx)
            .map(|d| d.serial.clone())
    }

    pub fn active_device_label(&self) -> String {
        if let Some(ref peer) = self.control_status.connected_peer {
            return peer.clone();
        }
        if let Some(dev) = self.adb_devices.get(self.selected_adb_idx) {
            return dev.display_name();
        }
        "Sin dispositivo".to_string()
    }

    pub fn is_connected(&self) -> bool {
        self.control_status.connected_peer.is_some()
            || self
                .adb_devices
                .get(self.selected_adb_idx)
                .map(|d| d.state == "device")
                .unwrap_or(false)
    }

    /// Merges live physical gamepad input with interactive mouse/canvas virtual gamepad input.
    pub fn combined_gamepad(&self) -> GamepadSnapshot {
        let p = &self.gamepad_poller.physical;
        let v = &self.virtual_gamepad;
        GamepadSnapshot {
            connected: p.connected,
            device_name: if p.connected {
                p.device_name.clone()
            } else {
                "Simulador interactivo (sin mando físico)".to_string()
            },
            backend_name: p.backend_name.clone(),
            lx: if v.lx.abs() > 0.01 { v.lx } else { p.lx },
            ly: if v.ly.abs() > 0.01 { v.ly } else { p.ly },
            rx: if v.rx.abs() > 0.01 { v.rx } else { p.rx },
            ry: if v.ry.abs() > 0.01 { v.ry } else { p.ry },
            lt: v.lt.max(p.lt),
            rt: v.rt.max(p.rt),
            btn_a: v.btn_a || p.btn_a,
            btn_b: v.btn_b || p.btn_b,
            btn_x: v.btn_x || p.btn_x,
            btn_y: v.btn_y || p.btn_y,
            btn_lb: v.btn_lb || p.btn_lb,
            btn_rb: v.btn_rb || p.btn_rb,
            btn_l3: v.btn_l3 || p.btn_l3,
            btn_r3: v.btn_r3 || p.btn_r3,
            btn_start: v.btn_start || p.btn_start,
            btn_select: v.btn_select || p.btn_select,
            dpad_up: v.dpad_up || p.dpad_up,
            dpad_down: v.dpad_down || p.dpad_down,
            dpad_left: v.dpad_left || p.dpad_left,
            dpad_right: v.dpad_right || p.dpad_right,
        }
    }

    pub fn refresh_adb_devices(&mut self) {
        let tx = self.event_tx.clone();
        self.adb_status = "Consultando ADB...".to_string();
        self.rt.spawn(async move {
            let res = adb::get_devices().await;
            let _ = tx.send(AppEvent::AdbDevices(res));
        });
    }

    pub fn poll_android_metrics_now(&mut self) {
        let Some(serial) = self.selected_adb_serial() else {
            return;
        };
        let tx = self.event_tx.clone();
        self.rt.spawn(async move {
            let res = adb::poll_device_metrics(&serial).await;
            let _ = tx.send(AppEvent::AndroidMetrics(res));
        });
    }

    pub fn start_lan_control(&mut self) {
        if let Some(tx) = self.lan_shutdown.take() {
            let _ = tx.send(true);
        }
        let Some(identity) = self.identity.clone() else {
            self.set_status("No se pudo inicializar la identidad TLS.", StatusKind::Error);
            return;
        };
        let bind_ip = self
            .lan_ips
            .get(self.selected_lan_ip)
            .copied()
            .unwrap_or(Ipv4Addr::LOCALHOST);
        let code = control::generate_pairing_code();
        let expires = control::unix_now() + 600;
        self.control_status.running = true;
        self.control_status.transport = "LAN".to_string();
        self.control_status.bind_ip = bind_ip.to_string();
        self.control_status.port = CONTROL_LAN_PORT;
        self.control_status.pairing_code = code.clone();
        self.control_status.pairing_expires_unix = expires;
        self.control_status.last_message = format!(
            "Control LAN activo en {}:{} · Código {}",
            bind_ip, CONTROL_LAN_PORT, code
        );

        let secret = control::generate_secret_hex();
        let pairing_shared = self.lan_pairing_shared.clone();
        self.rt.spawn(async move {
            let mut lock = pairing_shared.lock().await;
            *lock = (code, secret, expires);
        });

        let (shut_tx, shut_rx) = watch::channel(false);
        self.lan_shutdown = Some(shut_tx);

        let tx = self.event_tx.clone();
        let tx_err = self.event_tx.clone();
        let pairing_for_srv = self.lan_pairing_shared.clone();
        let push_tx = self.control_push_tx.clone();
        let bridge = self.vision_bridge.clone();
        let l_bridge = self.link_bridge.clone();
        self.rt.spawn(async move {
            let cb = Arc::new(move |message: String, peer: Option<String>| {
                let _ = tx.send(AppEvent::ControlEvent { message, peer });
            });
            if let Err(err) = control::run_control_host(
                identity,
                bind_ip,
                CONTROL_LAN_PORT,
                "LAN".to_string(),
                pairing_for_srv,
                push_tx,
                bridge,
                l_bridge,
                shut_rx,
                cb,
            )
            .await
            {
                let _ = tx_err.send(AppEvent::ControlError(err));
            }
        });

        self.set_status(
            format!("Control LAN listo en {}:{} · Código {}", bind_ip, CONTROL_LAN_PORT, self.control_status.pairing_code),
            StatusKind::Success,
        );
    }

    pub fn prepare_usb_route(&mut self) {
        let Some(serial) = self.selected_adb_serial() else {
            self.set_status(
                "No hay teléfono ADB seleccionado. Conecta por USB o usa el código LAN.",
                StatusKind::Warning,
            );
            return;
        };
        let Some(identity) = self.identity.clone() else {
            self.set_status("Identidad TLS no disponible.", StatusKind::Error);
            return;
        };

        // Keep LAN Control Server running while ALSO starting USB loopback server on 127.0.0.1:27214!
        if let Some(tx) = self.usb_shutdown.take() {
            let _ = tx.send(true);
        }
        let code = control::generate_pairing_code();
        let expires = control::unix_now() + 600;
        let secret = control::generate_secret_hex();
        self.control_status.running = true;
        self.usb_bootstrapped_serial = Some(serial.clone());

        let secret_for_srv = secret.clone();
        let pairing_shared = self.usb_pairing_shared.clone();
        self.rt.spawn(async move {
            let mut lock = pairing_shared.lock().await;
            *lock = (code, secret_for_srv, expires);
        });

        // Push active usb_serial immediately into ControlPushState so startAppVideo has it!
        self.push_vision_settings_to_control(None);

        let (shut_tx, shut_rx) = watch::channel(false);
        self.usb_shutdown = Some(shut_tx);

        let tx_srv = self.event_tx.clone();
        let tx_err = self.event_tx.clone();
        let id_srv = identity.clone();
        let pairing_srv = self.usb_pairing_shared.clone();
        let push_tx = self.control_push_tx.clone();
        let bridge = self.vision_bridge.clone();
        let l_bridge = self.link_bridge.clone();
        self.rt.spawn(async move {
            let cb = Arc::new(move |message: String, peer: Option<String>| {
                let _ = tx_srv.send(AppEvent::ControlEvent { message, peer });
            });
            if let Err(err) = control::run_control_host(
                id_srv,
                Ipv4Addr::LOCALHOST,
                CONTROL_USB_PORT,
                "USB".to_string(),
                pairing_srv,
                push_tx,
                bridge,
                l_bridge,
                shut_rx,
                cb,
            )
            .await
            {
                let _ = tx_err.send(AppEvent::ControlError(err));
            }
        });

        let invitation = ControlInvitation {
            version: PROTOCOL_VERSION,
            host: "127.0.0.1".to_string(),
            port: CONTROL_USB_PORT,
            fingerprint: identity.fingerprint.clone(),
            secret,
            expires_unix: expires,
        };
        let tx = self.event_tx.clone();
        self.link.route = "USB".to_string();
        self.link.state_label = "Preparando USB...".to_string();
        self.set_status("Preparando ruta USB (ADB reverse tcp:27214 → LINK Control)...", StatusKind::Info);

        self.rt.spawn(async move {
            // Brief 150ms settle so 127.0.0.1:27214 is listening before Android UsbBootstrapActivity connects!
            tokio::time::sleep(std::time::Duration::from_millis(150)).await;
            match adb::prepare_usb_control(&serial, &invitation).await {
                Ok(msg) => {
                    let _ = tx.send(AppEvent::StatusMessage(msg, StatusKind::Success));
                }
                Err(err) => {
                    let _ = tx.send(AppEvent::StatusMessage(err, StatusKind::Warning));
                }
            }
        });
    }

    pub fn renew_pairing_code(&mut self) {
        let code = control::generate_pairing_code();
        let secret = control::generate_secret_hex();
        let expires = control::unix_now() + 600;
        self.control_status.pairing_code = code.clone();
        self.control_status.pairing_expires_unix = expires;
        let pairing_shared = self.lan_pairing_shared.clone();
        self.rt.spawn(async move {
            let mut lock = pairing_shared.lock().await;
            *lock = (code, secret, expires);
        });
        self.set_status("Código de enlace LAN renovado (válido 10 minutos).", StatusKind::Info);
    }

    pub fn push_vision_settings_to_control(&mut self, request_video: Option<bool>) {
        let mut next = self.control_push_tx.borrow().clone();
        next.revision += 1;
        next.bitrate = self.vision.settings.bitrate.clone();
        next.profile = match self.vision.settings.profile.as_str() {
            "Automático" => "Automatic",
            "Competitivo" => "Competitive",
            "Balanceado" => "Balanced",
            "Calidad" => "Quality",
            "Fluidez" => "Smooth",
            "Software" => "Software",
            other => other,
        }
        .to_string();
        next.max_size = self.vision.settings.resolution as i32;
        next.fps = self.vision.settings.fps as i32;
        next.audio_enabled = self.vision.settings.audio_output != "Silenciado";
        next.hw_preference = self.vision.settings.hw_accel_mode.clone();
        next.usb_serial = self.selected_adb_serial();
        if let Some(req) = request_video {
            next.video_requested = req;
            if req {
                next.video_request_id += 1;
            }
        }
        self.last_control_revision = next.revision;
        let _ = self.control_push_tx.send(next);
    }

    pub fn stop_control_server(&mut self) {
        if let Some(tx) = self.lan_shutdown.take() {
            let _ = tx.send(true);
        }
        if let Some(tx) = self.usb_shutdown.take() {
            let _ = tx.send(true);
        }
        self.usb_bootstrapped_serial = None;
        self.control_status.running = false;
        self.control_status.connected_peer = None;
    }

    pub fn toggle_vision_session(&mut self) {
        if self.vision.running || self.vision_window_open || self.vision_bridge.is_active() {
            self.vision_bridge.stop();
            self.vision.running = false;
            self.vision_window_open = false;
            self.vision.state_label = "Detenido".to_string();
            self.vision.message = "Sesión VisionEngine detenida.".to_string();
            self.vision.live_fps = 0.0;
            self.vision.live_bitrate_mbps = 0.0;
            self.vision.latency_ms = 0.0;
            self.push_vision_settings_to_control(Some(false));
            self.set_status("VisionEngine detenido.", StatusKind::Info);
        } else {
            // Ensure USB route is bootstrapped if an authorized ADB phone is plugged in
            if let Some(serial) = self.selected_adb_serial() {
                let is_ready_adb = self
                    .adb_devices
                    .get(self.selected_adb_idx)
                    .map(|d| d.state == "device")
                    .unwrap_or(false);
                if is_ready_adb && self.usb_bootstrapped_serial.as_deref() != Some(serial.as_str()) {
                    self.prepare_usb_route();
                }
            } else if self.lan_shutdown.is_none() {
                self.start_lan_control();
            }
            self.vision.running = true;
            self.vision_window_open = true;
            self.vision.transport = if self.usb_shutdown.is_some() && self.selected_adb_serial().is_some() {
                "USB".to_string()
            } else {
                "LAN".to_string()
            };
            self.vision.state_label = "Solicitando captura".to_string();
            self.vision.active_decoder = "Esperando primer fotograma".to_string();
            self.vision.message = format!(
                "Autoriza la captura en LINK Control ({}) · {}p @ {} FPS ({}).",
                self.vision.transport,
                self.vision.settings.resolution,
                self.vision.settings.fps,
                self.vision.settings.bitrate
            );
            self.push_vision_settings_to_control(Some(true));
            self.set_status(self.vision.message.clone(), StatusKind::Info);
        }
    }

    pub fn toggle_streaming_session(&mut self) {
        if self.streaming_bridge.is_active() || self.streaming.is_active() {
            self.streaming_bridge.stop();
            self.streaming.live_active = false;
            self.streaming.recording_active = false;
            self.set_status("Deteniendo sesión LIVE / REC...", StatusKind::Info);
        } else {
            self.streaming.save_config();
            let params = StartStreamParams {
                destination: self.streaming.destination,
                source: self.streaming.source,
                rtmp_url: self.streaming.rtmp_url.clone(),
                stream_key: self.streaming.stream_key.clone(),
                obs_host: self.streaming.obs_host.clone(),
                obs_port: self.streaming.obs_port,
                obs_password: self.streaming.obs_password.clone(),
                obs_scene: self.streaming.obs_scene.clone(),
                output_folder: self.streaming.output_folder.clone(),
                encoder: self.streaming.encoder.clone(),
                target_bitrate_kbps: self.streaming.target_bitrate_kbps,
                target_fps: self.streaming.target_fps,
            };
            let tx = self.event_tx.clone();
            let cb: Arc<dyn Fn(String, bool) + Send + Sync> = Arc::new(move |msg, ok| {
                let _ = tx.send(AppEvent::StatusMessage(
                    msg,
                    if ok { StatusKind::Success } else { StatusKind::Error },
                ));
            });
            streaming::launch_real_stream(
                self.rt.handle(),
                self.streaming_bridge.clone(),
                self.vision_bridge.clone(),
                params,
                cb,
            );
        }
    }

    pub fn probe_obs_now(&mut self) {
        self.streaming.save_config();
        let host = self.streaming.obs_host.clone();
        let port = self.streaming.obs_port;
        let pass = self.streaming.obs_password.clone();
        let tx = self.event_tx.clone();
        self.set_status(format!("Probando OBS WebSocket v5 en {}:{}...", host, port), StatusKind::Info);
        self.rt.spawn(async move {
            match streaming::probe_obs_connection(host, port, pass).await {
                Ok(msg) => {
                    let _ = tx.send(AppEvent::StatusMessage(msg, StatusKind::Success));
                }
                Err(err) => {
                    let _ = tx.send(AppEvent::StatusMessage(err, StatusKind::Warning));
                }
            }
        });
    }

    pub fn deactivate_all_engines(&mut self) {
        if self.vision.running || self.vision_window_open {
            self.toggle_vision_session();
        }
        if self.streaming_bridge.is_active() || self.streaming.is_active() {
            self.toggle_streaming_session();
        }
        self.link_bridge.stop();
        self.link.active = false;
        self.link.state_label = "Detenida".to_string();
        self.link.reset_session_metrics();
        self.stop_control_server();
        self.set_status("Todos los motores detenidos limpiamente.", StatusKind::Info);
    }

    pub fn start_tunnel_speedtest_now(&mut self) {
        let bind_ip = self
            .lan_ips
            .get(self.selected_lan_ip)
            .copied()
            .unwrap_or(Ipv4Addr::LOCALHOST);
        let usb_serial = if self.link.route == "USB" {
            self.selected_adb_serial()
        } else {
            None
        };
        let bridge = self.link_bridge.clone();
        let tx = self.event_tx.clone();
        self.set_status("Preparando servidor SpeedTest PC ↔ Android...", StatusKind::Info);
        self.rt.spawn(async move {
            match link_engine::start_tunnel_speedtest(bridge, bind_ip, usb_serial).await {
                Ok(url) => {
                    let _ = tx.send(AppEvent::StatusMessage(
                        format!("SpeedTest activo: abre {} en Android para medir el túnel.", url),
                        StatusKind::Success,
                    ));
                }
                Err(err) => {
                    let _ = tx.send(AppEvent::StatusMessage(err, StatusKind::Warning));
                }
            }
        });
    }

    pub fn probe_vision_hwaccel(&mut self) {
        let tx = self.event_tx.clone();
        self.rt.spawn(async move {
            let res = vision::probe_hw_acceleration().await;
            let _ = tx.send(AppEvent::HwProbeDone(res));
        });
    }

    pub fn probe_pc_internet(&mut self) {
        if self.link.testing_internet {
            return;
        }
        self.link.testing_internet = true;
        self.link.internet_status = "Midiendo conectividad desde esta PC...".to_string();
        let tx = self.event_tx.clone();
        self.rt.spawn(async move {
            let res = link_engine::probe_pc_internet().await;
            let _ = tx.send(AppEvent::InternetProbeDone(res));
        });
    }

    pub fn sync_staged_files_to_android(&mut self) {
        let Some(serial) = self.selected_adb_serial() else {
            self.set_status(
                "Conecta un teléfono por ADB para sincronizar /sdcard/NOVORA.",
                StatusKind::Warning,
            );
            return;
        };
        let files: Vec<PathBuf> = self
            .integration
            .staged_drop_files
            .drain(..)
            .map(PathBuf::from)
            .collect();
        let tx = self.event_tx.clone();
        if files.is_empty() {
            let local_dir = self.integration.receive_dir.clone();
            self.rt.spawn(async move {
                let pull_res = adb::pull_novora_folder(&serial, &local_dir).await;
                let _ = tx.send(AppEvent::NovoraPullDone(pull_res));
                let list_res = adb::list_novora_folder(&serial).await;
                let _ = tx.send(AppEvent::NovoraFolderListed(list_res));
            });
            self.set_status("Sincronizando /sdcard/NOVORA ↔ PC...", StatusKind::Info);
        } else {
            self.rt.spawn(async move {
                for path in files {
                    let name = path
                        .file_name()
                        .and_then(|s| s.to_str())
                        .unwrap_or("archivo")
                        .to_string();
                    let res = adb::push_file_to_novora(&serial, &path)
                        .await
                        .map(|(dest, bytes, sha)| (name, dest, bytes, sha));
                    let _ = tx.send(AppEvent::FilePushDone(res));
                }
                let list_res = adb::list_novora_folder(&serial).await;
                let _ = tx.send(AppEvent::NovoraFolderListed(list_res));
            });
            self.set_status("Enviando archivos con verificación SHA-256 a /sdcard/NOVORA...", StatusKind::Info);
        }
    }

    pub fn send_clipboard_to_android_now(&mut self) {
        match self.integration.read_system_clipboard_text() {
            Ok(text) => {
                if self.vision_bridge.is_active() {
                    let mut start = 0;
                    while start < text.len() {
                        let mut end = (start + 4096).min(text.len());
                        while end > start && !text.is_char_boundary(end) {
                            end -= 1;
                        }
                        if end == start {
                            end = text[start..]
                                .char_indices()
                                .nth(1)
                                .map(|(i, _)| start + i)
                                .unwrap_or(text.len());
                        }
                        self.vision_bridge.send_input(
                            &crate::vision_engine::VisionInputCommand::text(
                                text[start..end].to_string(),
                            ),
                        );
                        start = end;
                    }
                    self.set_status(self.integration.last_clipboard_status.clone(), StatusKind::Success);
                } else {
                    self.set_status(
                        "Portapapeles leído. Inicia VisionEngine para pegarlo en Android.",
                        StatusKind::Info,
                    );
                }
            }
            Err(e) => self.set_status(e, StatusKind::Warning),
        }
    }

    pub fn toggle_virtual_mic(&mut self) {
        match self.integration.mic_bridge.toggle() {
            Ok(msg) => self.set_status(msg, StatusKind::Success),
            Err(err) => self.set_status(err, StatusKind::Warning),
        }
    }

    pub fn drain_events_and_tick(&mut self, _time_sec: f64) {
        // 1. Poll physical gamepad
        self.gamepad_poller.poll();

        // 2. Drain async events
        while let Ok(ev) = self.event_rx.try_recv() {
            match ev {
                AppEvent::StatusMessage(msg, kind) => {
                    if kind == StatusKind::Success && msg.contains("Ruta USB preparada") {
                        self.link.active = true;
                        self.link.state_label = "Ruta USB activa".to_string();
                        self.link.status_message = msg.clone();
                    }
                    self.set_status(msg, kind);
                }
                AppEvent::AdbDevices(res) => match res {
                    Ok(devs) => {
                        let count = devs.len();
                        self.adb_devices = devs;
                        if self.selected_adb_idx >= self.adb_devices.len() {
                            self.selected_adb_idx = 0;
                        }
                        self.adb_status = if count == 0 {
                            "Ningún teléfono detectado por ADB.".to_string()
                        } else {
                            format!("{} dispositivo(s) ADB detectado(s).", count)
                        };
                        if count > 0 {
                            self.poll_android_metrics_now();
                            // Auto-bootstrap USB Control when an authorized phone is connected!
                            if let Some(first) = self.adb_devices.get(self.selected_adb_idx) {
                                if first.state == "device"
                                    && self.usb_bootstrapped_serial.as_deref() != Some(first.serial.as_str())
                                {
                                    self.prepare_usb_route();
                                }
                            }
                        }
                    }
                    Err(e) => {
                        self.adb_status = e;
                    }
                },
                AppEvent::AndroidMetrics(Ok(m)) => {
                    self.android_metrics = Some(m);
                }
                AppEvent::AndroidMetrics(Err(_)) => {}
                AppEvent::ControlEvent { message, peer } => {
                    let remote_state = self.control_push_tx.borrow().clone();
                    if remote_state.revision > self.last_control_revision {
                        self.last_control_revision = remote_state.revision;
                        self.vision.settings.bitrate = remote_state.bitrate;
                        self.vision.settings.profile = match remote_state.profile.as_str() {
                            "Automatic" => "Automático",
                            "Competitive" => "Competitivo",
                            "Balanced" => "Balanceado",
                            "Quality" => "Calidad",
                            "Smooth" => "Fluidez",
                            "Software" => "Software",
                            other => other,
                        }
                        .to_string();
                        self.vision.settings.resolution = remote_state.max_size.max(1) as u32;
                        self.vision.settings.fps = remote_state.fps.max(1) as u32;
                        self.vision.settings.audio_output = if remote_state.audio_enabled {
                            "Audio en PC".to_string()
                        } else {
                            "Silenciado".to_string()
                        };
                    }
                    self.control_status.last_message = message.clone();
                    if let Some(p) = peer {
                        self.control_status.connected_peer = Some(p);
                        self.link.active = true;
                        self.link.state_label = format!("Conectado ({})", self.control_status.transport);
                    }
                    self.set_status(message, StatusKind::Success);
                }
                AppEvent::ControlError(err) => {
                    self.control_status.running = false;
                    self.control_status.last_message = err.clone();
                    self.set_status(err, StatusKind::Error);
                }
                AppEvent::HwProbeDone(probe) => {
                    let msg = probe.summary.clone();
                    self.vision.hw_probe = probe;
                    self.set_status(msg, StatusKind::Info);
                }
                AppEvent::InternetProbeDone(probe) => {
                    self.link.testing_internet = false;
                    self.link.internet_rtt_ms = if probe.reachable {
                        Some(probe.rtt_ms)
                    } else {
                        None
                    };
                    self.link.internet_status = probe.message.clone();
                    self.set_status(
                        probe.message,
                        if probe.reachable {
                            StatusKind::Success
                        } else {
                            StatusKind::Warning
                        },
                    );
                }
                AppEvent::FilePushDone(res) => match res {
                    Ok((name, dest, bytes, sha)) => {
                        self.integration.record_transfer(
                            name.clone(),
                            "PC → Android",
                            bytes,
                            sha.clone(),
                            "SHA-256 OK",
                        );
                        self.set_status(
                            format!("Enviado: {} → {} (SHA-256 {})", name, dest, sha),
                            StatusKind::Success,
                        );
                    }
                    Err(e) => {
                        self.set_status(e, StatusKind::Error);
                    }
                },
                AppEvent::NovoraPullDone(res) => match res {
                    Ok((count, bytes, names)) => {
                        if count > 0 {
                            if let Some(first) = names.first() {
                                self.integration.record_transfer(
                                    first.clone(),
                                    "Android → PC",
                                    bytes,
                                    String::new(),
                                    "Sincronizado",
                                );
                            }
                            self.integration.received_count = count;
                            self.integration.received_bytes = bytes;
                        }
                        self.set_status(
                            format!(
                                "Sincronizado /sdcard/NOVORA → {} ({}).",
                                self.integration.receive_dir.display(),
                                crate::integration::format_count_and_bytes(count, bytes)
                            ),
                            StatusKind::Success,
                        );
                    }
                    Err(e) => {
                        self.set_status(e, StatusKind::Warning);
                    }
                },
                AppEvent::NovoraFolderListed(Ok(list)) => {
                    self.integration.android_novora_files = list;
                    self.set_status(
                        format!(
                            "/sdcard/NOVORA sincronizado ({} elementos).",
                            self.integration.android_novora_files.len()
                        ),
                        StatusKind::Success,
                    );
                }
                AppEvent::NovoraFolderListed(Err(e)) => {
                    self.set_status(e, StatusKind::Warning);
                }
            }
        }

        // Auto-renew expired LAN pairing code while LAN server is running
        if self.lan_shutdown.is_some()
            && self.control_status.pairing_expires_unix > 0
            && control::unix_now() >= self.control_status.pairing_expires_unix - 10
        {
            self.renew_pairing_code();
        }

        // 3. Periodic host & Android telemetry refresh
        if self.last_host_sample.elapsed().as_secs_f32() >= 2.0 {
            self.host_metrics = platform::sample_host_metrics();
            self.last_host_sample = Instant::now();
        }
        if self.last_metrics_poll.elapsed().as_secs_f32() >= 4.0 && !self.adb_devices.is_empty() {
            self.last_metrics_poll = Instant::now();
            self.poll_android_metrics_now();
        }

        // 4. Sync real VisionEngine decoded metrics (never simulated)
        let vm = self.vision_bridge.snapshot_metrics();
        if self.vision_bridge.is_active() && (vm.connected || vm.frames_decoded > 0) {
            self.vision.running = true;
            self.vision_window_open = true;
            self.vision.state_label = "En vivo".to_string();
            self.vision.live_fps = vm.fps;
            self.vision.live_bitrate_mbps = vm.bitrate_mbps;
            self.vision.frame_counter = vm.frames_decoded;
            self.vision.active_decoder = vm.actual_decoder.clone();
            self.vision.message = format!(
                "{}×{} · {:.1} FPS · {:.1} Mbps · Decode real: {} · {}",
                vm.width, vm.height, vm.fps, vm.bitrate_mbps, vm.actual_decoder, vm.audio_status
            );
        } else if self.vision.running {
            if let Some(ref err) = vm.last_error {
                self.vision.state_label = "Error".to_string();
                self.vision.message = err.clone();
            } else if !vm.phase.is_empty() {
                self.vision.message = vm.phase.clone();
            }
        }

        // Sync real LinkEngine relay/gateway metrics (never simulated)
        if self.link_bridge.is_started() || self.link.relay_running {
            self.link.sync_from_bridge(&self.link_bridge);
        }

        self.streaming.sync_from_bridge(&self.streaming_bridge);
    }
}
