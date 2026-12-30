use crate::adb;
use crate::control::{read_frame, ControlIdentity, PROTOCOL_VERSION};
use crate::platform::{ffmpeg_binary, tokio_command_no_window};
use crate::vision::VideoCodec;
use rand::Rng;
use serde::{Deserialize, Serialize};
use std::net::{IpAddr, Ipv4Addr, SocketAddr};
use std::process::Stdio;
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::{Arc, Mutex as StdMutex};
use std::time::{Duration, Instant, SystemTime, UNIX_EPOCH};
use tokio::io::{AsyncReadExt, AsyncWriteExt};
use tokio::net::TcpListener;
use tokio::sync::{mpsc, watch};
use tokio_rustls::server::TlsStream;
use tokio_rustls::TlsAcceptor;

pub const OFFER_LIFETIME_SECS: i64 = 120;
pub const USB_DEVICE_VIDEO_PORT: u16 = 27215;
pub const USB_DEVICE_CONTROL_PORT: u16 = 27216;
pub const USB_DEVICE_AUDIO_PORT: u16 = 27217;
const MAX_VIDEO_PACKET_LEN: usize = 16 * 1024 * 1024;
const PACKET_LENGTH_UNIT: usize = 256 * 1024;
const CONFIG_FLAG: u64 = 1u64 << 62;
const KEYFRAME_FLAG: u64 = 1u64 << 61;

/// Exact USB offer matching `NLControlVideoSourceOffer` / `LinuxVideoSourceOffer` (`startAppVideo`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct UsbVideoSourceOffer {
    pub port: u16,
    pub token: String,
    pub bitrate: i32,
    pub max_size: i32,
    pub fps: i32,
    pub control_port: u16,
    pub control_token: String,
    pub audio_port: u16,
    pub audio_token: String,
    pub mute_device_audio: bool,
    pub audio_enabled: bool,
    pub files_port: u16,
    pub files_token: String,
    pub files_wire_version: i32,
    pub capture_generation: i64,
    pub audio_source: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct VisionLanEndpoint {
    pub port: u16,
    pub token: String,
    pub channel: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct VisionLanOffer {
    pub version: i32,
    pub session_id: String,
    pub host: String,
    pub fingerprint: String,
    pub expires_unix: i64,
    pub video: VisionLanEndpoint,
    pub control: VisionLanEndpoint,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub audio: Option<VisionLanEndpoint>,
    pub bitrate: i32,
    pub max_size: i32,
    pub fps: i32,
    pub mute_device_audio: bool,
    pub files_wire_version: i32,
    pub capture_generation: i64,
    pub audio_source: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct VisionLanHello {
    pub version: i32,
    pub session_id: String,
    pub channel: String,
    pub token: String,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct VideoSessionGeometry {
    pub width: u32,
    pub height: u32,
    pub rotation_degrees: u16,
    pub max_packet_length: usize,
}

impl VideoSessionGeometry {
    pub fn output_size(&self) -> (u32, u32) {
        if self.rotation_degrees == 90 || self.rotation_degrees == 270 {
            (self.height, self.width)
        } else {
            (self.width, self.height)
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum AudioCodec {
    Disabled = 0,
    ConfigurationError = 1,
    Opus = 0x6f707573,
    Aac = 0x00616163,
    Flac = 0x666c6163,
    Raw = 0x00726177,
}

impl AudioCodec {
    pub fn from_be_u32(v: u32) -> Option<Self> {
        match v {
            0 => Some(Self::Disabled),
            1 => Some(Self::ConfigurationError),
            0x6f707573 => Some(Self::Opus),
            0x00616163 => Some(Self::Aac),
            0x666c6163 => Some(Self::Flac),
            0x00726177 => Some(Self::Raw),
            _ => None,
        }
    }
}

/// Exact framed JSON input protocol matching `LinuxVisionInput.cs` / AppControl.
#[derive(Debug, Clone, Serialize)]
#[serde(rename_all = "PascalCase")]
pub struct VisionInputCommand {
    #[serde(rename = "Type")]
    pub kind: i32,
    pub key_action: i32,
    pub keycode: u32,
    pub repeat: u32,
    pub meta_state: u32,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub text: Option<String>,
    pub motion_action: i32,
    pub pointer_id: u64,
    pub x: i32,
    pub y: i32,
    pub screen_width: u16,
    pub screen_height: u16,
    pub pressure: f32,
    pub action_button: u32,
    pub buttons: u32,
    pub horizontal_scroll: f32,
    pub vertical_scroll: f32,
}

impl VisionInputCommand {
    pub fn touch(action: i32, x: i32, y: i32, w: u16, h: u16, down: bool) -> Self {
        Self {
            kind: 2,
            key_action: 0,
            keycode: 0,
            repeat: 0,
            meta_state: 0,
            text: None,
            motion_action: action,
            pointer_id: 1,
            x,
            y,
            screen_width: w,
            screen_height: h,
            pressure: if down { 1.0 } else { 0.0 },
            action_button: if action == 0 || action == 1 { 1 } else { 0 },
            buttons: if down { 1 } else { 0 },
            horizontal_scroll: 0.0,
            vertical_scroll: 0.0,
        }
    }

    pub fn scroll(x: i32, y: i32, w: u16, h: u16, h_scroll: f32, v_scroll: f32) -> Self {
        Self {
            kind: 3,
            key_action: 0,
            keycode: 0,
            repeat: 0,
            meta_state: 0,
            text: None,
            motion_action: 0,
            pointer_id: 0,
            x,
            y,
            screen_width: w,
            screen_height: h,
            pressure: 0.0,
            action_button: 0,
            buttons: 0,
            horizontal_scroll: h_scroll.clamp(-10.0, 10.0),
            vertical_scroll: v_scroll.clamp(-10.0, 10.0),
        }
    }

    pub fn key(key_action: i32, keycode: u32, meta_state: u32) -> Self {
        Self {
            kind: 0,
            key_action,
            keycode,
            repeat: 0,
            meta_state,
            text: None,
            motion_action: 0,
            pointer_id: 0,
            x: 0,
            y: 0,
            screen_width: 0,
            screen_height: 0,
            pressure: 0.0,
            action_button: 0,
            buttons: 0,
            horizontal_scroll: 0.0,
            vertical_scroll: 0.0,
        }
    }

    pub fn text(s: String) -> Self {
        Self {
            kind: 1,
            key_action: 0,
            keycode: 0,
            repeat: 0,
            meta_state: 0,
            text: Some(s),
            motion_action: 0,
            pointer_id: 0,
            x: 0,
            y: 0,
            screen_width: 0,
            screen_height: 0,
            pressure: 0.0,
            action_button: 0,
            buttons: 0,
            horizontal_scroll: 0.0,
            vertical_scroll: 0.0,
        }
    }

    pub fn encode_frame(&self) -> Result<Vec<u8>, String> {
        let json = serde_json::to_vec(self).map_err(|e| e.to_string())?;
        let mut frame = Vec::with_capacity(4 + json.len());
        frame.extend_from_slice(&(json.len() as u32).to_be_bytes());
        frame.extend_from_slice(&json);
        Ok(frame)
    }
}

#[derive(Clone)]
pub struct DecodedFrame {
    pub width: u32,
    pub height: u32,
    pub rgba: Vec<u8>,
    pub seq: u64,
}

#[derive(Debug, Clone, Default)]
pub struct LiveVisionMetrics {
    pub connected: bool,
    pub phase: String,
    pub actual_decoder: String,
    pub codec_name: String,
    pub width: u32,
    pub height: u32,
    pub fps: f32,
    pub bitrate_mbps: f32,
    pub audio_active: bool,
    pub audio_muted: bool,
    pub audio_status: String,
    pub frames_decoded: u64,
    pub last_error: Option<String>,
}

#[derive(Clone)]
pub struct EncodedVideoPacket {
    #[allow(dead_code)]
    pub codec: VideoCodec,
    pub payload: Vec<u8>,
    pub is_config: bool,
    pub is_keyframe: bool,
}

/// Shared handle held by UI and ControlServer to interact with the active VisionEngine session.
#[derive(Clone)]
pub struct VisionLiveBridge {
    pub latest_frame: Arc<StdMutex<Option<DecodedFrame>>>,
    pub metrics: Arc<StdMutex<LiveVisionMetrics>>,
    pub input_tx: Arc<StdMutex<Option<mpsc::UnboundedSender<Vec<u8>>>>>,
    pub audio_muted: Arc<StdMutex<bool>>,
    /// Real encoded video bitstream tap for zero-reencode MKV recording & RTMP LIVE streaming.
    pub stream_tap_tx: Arc<StdMutex<Option<mpsc::UnboundedSender<EncodedVideoPacket>>>>,
    pub last_video_config: Arc<StdMutex<Option<(VideoCodec, Vec<u8>)>>>,
    shutdown_tx: Arc<StdMutex<Option<watch::Sender<bool>>>>,
    session_gen: Arc<AtomicU64>,
}

impl VisionLiveBridge {
    pub fn new() -> Self {
        Self {
            latest_frame: Arc::new(StdMutex::new(None)),
            metrics: Arc::new(StdMutex::new(LiveVisionMetrics::default())),
            input_tx: Arc::new(StdMutex::new(None)),
            audio_muted: Arc::new(StdMutex::new(false)),
            stream_tap_tx: Arc::new(StdMutex::new(None)),
            last_video_config: Arc::new(StdMutex::new(None)),
            shutdown_tx: Arc::new(StdMutex::new(None)),
            session_gen: Arc::new(AtomicU64::new(0)),
        }
    }

    pub fn next_generation(&self) -> u64 {
        self.session_gen.fetch_add(1, Ordering::AcqRel) + 1
    }

    pub fn is_generation(&self, gen: u64) -> bool {
        self.session_gen.load(Ordering::Acquire) == gen
    }

    pub fn attach_stream_tap(&self) -> (mpsc::UnboundedReceiver<EncodedVideoPacket>, Option<(VideoCodec, Vec<u8>)>) {
        let (tx, rx) = mpsc::unbounded_channel();
        if let Ok(mut g) = self.stream_tap_tx.lock() {
            *g = Some(tx);
        }
        let cfg = self.last_video_config.lock().ok().and_then(|g| g.clone());
        (rx, cfg)
    }

    pub fn detach_stream_tap(&self) {
        if let Ok(mut g) = self.stream_tap_tx.lock() {
            *g = None;
        }
    }

    pub fn send_input(&self, cmd: &VisionInputCommand) {
        if let Ok(frame) = cmd.encode_frame() {
            if let Ok(guard) = self.input_tx.lock() {
                if let Some(ref tx) = *guard {
                    let _ = tx.send(frame);
                }
            }
        }
    }

    pub fn send_nav_key(&self, keycode: u32) {
        self.send_input(&VisionInputCommand::key(0, keycode, 0));
        self.send_input(&VisionInputCommand::key(1, keycode, 0));
    }

    pub fn set_muted(&self, muted: bool) {
        if let Ok(mut g) = self.audio_muted.lock() {
            *g = muted;
        }
        if let Ok(mut m) = self.metrics.lock() {
            m.audio_muted = muted;
        }
    }

    pub fn is_active(&self) -> bool {
        self.shutdown_tx
            .lock()
            .map(|g| g.is_some())
            .unwrap_or(false)
    }

    pub fn stop(&self) {
        if let Ok(mut g) = self.shutdown_tx.lock() {
            if let Some(tx) = g.take() {
                let _ = tx.send(true);
            }
        }
        if let Ok(mut tx) = self.input_tx.lock() {
            *tx = None;
        }
        if let Ok(mut f) = self.latest_frame.lock() {
            *f = None;
        }
        if let Ok(mut m) = self.metrics.lock() {
            m.connected = false;
            m.phase = "Detenido".to_string();
            m.fps = 0.0;
            m.bitrate_mbps = 0.0;
            m.audio_active = false;
            m.frames_decoded = 0;
        }
    }

    pub fn snapshot_metrics(&self) -> LiveVisionMetrics {
        self.metrics
            .lock()
            .map(|g| g.clone())
            .unwrap_or_default()
    }
}

pub fn parse_bitrate_bps(label: &str) -> i32 {
    let up = label.trim().to_uppercase();
    if let Some(m) = up.strip_suffix('M') {
        (m.parse::<f32>().unwrap_or(12.0) * 1_000_000.0) as i32
    } else if let Some(k) = up.strip_suffix('K') {
        (k.parse::<f32>().unwrap_or(2000.0) * 1_000.0) as i32
    } else {
        up.parse::<i32>().unwrap_or(12_000_000)
    }
}

fn rand_hex_32() -> String {
    let mut rng = rand::thread_rng();
    let bytes: [u8; 32] = rng.gen();
    hex::encode_upper(bytes)
}

fn rand_session_id() -> String {
    let mut rng = rand::thread_rng();
    let bytes: [u8; 16] = rng.gen();
    hex::encode(bytes)
}

fn unix_now() -> i64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_secs() as i64
}

pub struct PreparedVisionSession {
    pub offer_json: String,
    pub video_port: u16,
    pub control_port: u16,
}

pub fn clamp_capture_params(bitrate_bps: i32, max_size: i32, fps: i32) -> (i32, i32, i32) {
    let br = bitrate_bps.clamp(2_000_000, 15_000_000);
    let valid_sizes = [480, 720, 960, 1080, 1280, 1440, 1600, 1920, 2160];
    let sz = *valid_sizes
        .iter()
        .min_by_key(|&&s| (s - max_size).abs())
        .unwrap_or(&1080);
    let valid_fps = [15, 24, 30, 45, 60];
    let f = *valid_fps
        .iter()
        .min_by_key(|&&v| (v - fps).abs())
        .unwrap_or(&60);
    (br, sz, f)
}

/// Starts a REAL **USB** VisionEngine session (`startAppVideo` / `LinuxVisionEngine.cs` + `LinuxAppControlTransport.cs`):
/// - Binds ephemeral loopback listeners on `127.0.0.1:0`
/// - Maps `adb reverse tcp:27215 -> local_video`, `tcp:27216 -> local_control`, `tcp:27217 -> local_audio`
/// - Authenticates each channel via raw 32-byte binary token (plain TCP over loopback ADB)
/// - Returns exact `NLControlVideoSourceOffer` JSON with `AudioSource: "Output"`
#[allow(clippy::too_many_arguments)]
pub async fn start_real_usb_vision_session(
    bridge: VisionLiveBridge,
    usb_serial: String,
    bitrate_bps: i32,
    max_size: i32,
    fps: i32,
    audio_enabled: bool,
    hw_preference: String,
    on_status: Arc<dyn Fn(String) + Send + Sync>,
) -> Result<PreparedVisionSession, String> {
    bridge.stop();
    let (br, sz, f) = clamp_capture_params(bitrate_bps, max_size, fps);

    let video_listener = TcpListener::bind(SocketAddr::new(IpAddr::V4(Ipv4Addr::LOCALHOST), 0))
        .await
        .map_err(|e| format!("No se pudo abrir canal VIDEO USB: {}", e))?;
    let control_listener = TcpListener::bind(SocketAddr::new(IpAddr::V4(Ipv4Addr::LOCALHOST), 0))
        .await
        .map_err(|e| format!("No se pudo abrir canal CONTROL USB: {}", e))?;
    let audio_listener = TcpListener::bind(SocketAddr::new(IpAddr::V4(Ipv4Addr::LOCALHOST), 0))
        .await
        .map_err(|e| format!("No se pudo abrir canal AUDIO USB: {}", e))?;

    let local_video_port = video_listener.local_addr().map_err(|e| e.to_string())?.port();
    let local_control_port = control_listener.local_addr().map_err(|e| e.to_string())?.port();
    let local_audio_port = audio_listener.local_addr().map_err(|e| e.to_string())?.port();

    adb::add_usb_reverse_mapping(&usb_serial, USB_DEVICE_VIDEO_PORT, local_video_port).await?;
    adb::add_usb_reverse_mapping(&usb_serial, USB_DEVICE_CONTROL_PORT, local_control_port).await?;
    adb::add_usb_reverse_mapping(&usb_serial, USB_DEVICE_AUDIO_PORT, local_audio_port).await?;

    let video_token = rand_hex_32();
    let control_token = rand_hex_32();
    let audio_token = rand_hex_32();

    let offer = UsbVideoSourceOffer {
        port: USB_DEVICE_VIDEO_PORT,
        token: video_token.clone(),
        bitrate: br,
        max_size: sz,
        fps: f,
        control_port: USB_DEVICE_CONTROL_PORT,
        control_token: control_token.clone(),
        audio_port: USB_DEVICE_AUDIO_PORT,
        audio_token: audio_token.clone(),
        mute_device_audio: audio_enabled,
        audio_enabled,
        files_port: 0,
        files_token: String::new(),
        files_wire_version: 0,
        capture_generation: unix_now(),
        audio_source: "Output".to_string(),
    };
    let offer_json = serde_json::to_string(&offer).map_err(|e| e.to_string())?;

    let my_gen = bridge.next_generation();
    let (shut_tx, shut_rx) = watch::channel(false);
    if let Ok(mut g) = bridge.shutdown_tx.lock() {
        *g = Some(shut_tx);
    }
    if let Ok(mut m) = bridge.metrics.lock() {
        m.connected = false;
        m.phase = "Esperando flujo USB de LINK Control...".to_string();
        m.last_error = None;
        m.frames_decoded = 0;
        m.actual_decoder = "Esperando primer fotograma...".to_string();
    }

    tokio::spawn(async move {
        let wait_timeout = Duration::from_secs(OFFER_LIFETIME_SECS as u64);
        let mut s_rx = shut_rx.clone();
        let v_fut = accept_usb_raw_channel(video_listener, video_token, wait_timeout);
        let c_fut = accept_usb_raw_channel(control_listener, control_token, wait_timeout);

        let accepted = tokio::select! {
            _ = s_rx.changed() => None,
            res = async { tokio::try_join!(v_fut, c_fut) } => Some(res),
        };

        let res = match accepted {
            None => Ok(()),
            Some(Err(e)) => Err(e),
            Some(Ok((video_tcp, control_tcp))) => {
                let audio_tcp = if audio_enabled {
                    accept_usb_raw_channel(audio_listener, audio_token, Duration::from_secs(8))
                        .await
                        .ok()
                } else {
                    None
                };
                run_connected_streams(
                    bridge.clone(),
                    video_tcp,
                    control_tcp,
                    audio_tcp,
                    hw_preference,
                    shut_rx,
                    on_status.clone(),
                )
                .await
            }
        };

        if bridge.is_generation(my_gen) {
            for dev_port in [USB_DEVICE_VIDEO_PORT, USB_DEVICE_CONTROL_PORT, USB_DEVICE_AUDIO_PORT] {
                let _ = adb::remove_usb_reverse(&usb_serial, dev_port).await;
            }
            if let Err(err) = res {
                if let Ok(mut m) = bridge.metrics.lock() {
                    m.last_error = Some(err.clone());
                    m.phase = format!("Error VE USB: {}", err);
                    m.connected = false;
                }
                on_status(format!("VisionEngine USB finalizó: {}", err));
            }
            bridge.stop();
        }
    });

    Ok(PreparedVisionSession {
        offer_json,
        video_port: USB_DEVICE_VIDEO_PORT,
        control_port: USB_DEVICE_CONTROL_PORT,
    })
}

async fn accept_usb_raw_channel(
    listener: TcpListener,
    expected_hex_token: String,
    timeout: Duration,
) -> Result<tokio::net::TcpStream, String> {
    let expected = hex::decode(&expected_hex_token).map_err(|e| e.to_string())?;
    let deadline = tokio::time::Instant::now() + timeout;
    loop {
        let rem = deadline.saturating_duration_since(tokio::time::Instant::now());
        if rem.is_zero() {
            return Err("Tiempo agotado esperando canal USB de LINK Control.".to_string());
        }
        let (mut tcp, _) = tokio::time::timeout(rem, listener.accept())
            .await
            .map_err(|_| "Timeout aceptando canal USB.".to_string())?
            .map_err(|e| format!("Error TCP USB: {}", e))?;
        let _ = tcp.set_nodelay(true);
        let mut received = [0u8; 32];
        let rd = tokio::time::timeout(Duration::from_secs(3), tcp.read_exact(&mut received)).await;
        if let Ok(Ok(_)) = rd {
            if received.as_slice() == expected.as_slice() {
                return Ok(tcp);
            }
        }
    }
}

/// Starts a REAL **LAN** VisionEngine TLS session (`startVideoLan` / `LinuxVisionLanSession.cs`):
/// - Binds ephemeral TLS listeners on `0.0.0.0:0` and announces exact `host_ip`
/// - Authenticates each channel via TLS + `VisionLanHello`
/// - Returns exact `LinuxVisionLanOffer` JSON with `AudioSource: "Output"`
#[allow(clippy::too_many_arguments)]
pub async fn start_real_lan_vision_session(
    bridge: VisionLiveBridge,
    identity: ControlIdentity,
    host_ip: Ipv4Addr,
    bitrate_bps: i32,
    max_size: i32,
    fps: i32,
    audio_enabled: bool,
    hw_preference: String,
    on_status: Arc<dyn Fn(String) + Send + Sync>,
) -> Result<PreparedVisionSession, String> {
    bridge.stop();
    let (br, sz, f) = clamp_capture_params(bitrate_bps, max_size, fps);
    let acceptor = identity.build_tls_acceptor()?;

    let video_listener = TcpListener::bind(SocketAddr::new(IpAddr::V4(Ipv4Addr::UNSPECIFIED), 0))
        .await
        .map_err(|e| format!("No se pudo abrir canal VIDEO LAN: {}", e))?;
    let control_listener = TcpListener::bind(SocketAddr::new(IpAddr::V4(Ipv4Addr::UNSPECIFIED), 0))
        .await
        .map_err(|e| format!("No se pudo abrir canal CONTROL LAN: {}", e))?;
    let audio_listener = if audio_enabled {
        Some(
            TcpListener::bind(SocketAddr::new(IpAddr::V4(Ipv4Addr::UNSPECIFIED), 0))
                .await
                .map_err(|e| format!("No se pudo abrir canal AUDIO LAN: {}", e))?,
        )
    } else {
        None
    };

    let video_port = video_listener.local_addr().map_err(|e| e.to_string())?.port();
    let control_port = control_listener.local_addr().map_err(|e| e.to_string())?.port();
    let audio_port = audio_listener
        .as_ref()
        .and_then(|l| l.local_addr().ok())
        .map(|a| a.port());

    let session_id = rand_session_id();
    let expires_unix = unix_now() + OFFER_LIFETIME_SECS;

    let offer = VisionLanOffer {
        version: PROTOCOL_VERSION,
        session_id: session_id.clone(),
        host: host_ip.to_string(),
        fingerprint: identity.fingerprint.clone(),
        expires_unix,
        video: VisionLanEndpoint {
            port: video_port,
            token: rand_hex_32(),
            channel: "VIDEO".to_string(),
        },
        control: VisionLanEndpoint {
            port: control_port,
            token: rand_hex_32(),
            channel: "CONTROL".to_string(),
        },
        audio: audio_port.map(|p| VisionLanEndpoint {
            port: p,
            token: rand_hex_32(),
            channel: "AUDIO".to_string(),
        }),
        bitrate: br,
        max_size: sz,
        fps: f,
        mute_device_audio: audio_enabled,
        files_wire_version: 0,
        capture_generation: 0,
        audio_source: "Output".to_string(),
    };

    let offer_json = serde_json::to_string(&offer).map_err(|e| e.to_string())?;
    let my_gen = bridge.next_generation();
    let (shut_tx, shut_rx) = watch::channel(false);
    if let Ok(mut g) = bridge.shutdown_tx.lock() {
        *g = Some(shut_tx);
    }
    if let Ok(mut m) = bridge.metrics.lock() {
        m.connected = false;
        m.phase = "Esperando autorización y conexión LAN de LINK Control...".to_string();
        m.last_error = None;
        m.frames_decoded = 0;
        m.actual_decoder = "Esperando primer fotograma...".to_string();
    }

    let offer_clone = offer.clone();
    tokio::spawn(async move {
        let res = run_lan_vision_session_loop(
            bridge.clone(),
            acceptor,
            offer_clone,
            video_listener,
            control_listener,
            audio_listener,
            hw_preference,
            shut_rx,
            on_status.clone(),
        )
        .await;

        if bridge.is_generation(my_gen) {
            if let Err(err) = res {
                if let Ok(mut m) = bridge.metrics.lock() {
                    m.last_error = Some(err.clone());
                    m.phase = format!("Error VE LAN: {}", err);
                    m.connected = false;
                }
                on_status(format!("VisionEngine LAN finalizó: {}", err));
            }
            bridge.stop();
        }
    });

    Ok(PreparedVisionSession {
        offer_json,
        video_port,
        control_port,
    })
}

async fn accept_verified_channel(
    listener: TcpListener,
    acceptor: TlsAcceptor,
    expected_session: String,
    endpoint: VisionLanEndpoint,
    timeout: Duration,
) -> Result<TlsStream<tokio::net::TcpStream>, String> {
    let deadline = tokio::time::Instant::now() + timeout;
    loop {
        let rem = deadline.saturating_duration_since(tokio::time::Instant::now());
        if rem.is_zero() {
            return Err(format!("Tiempo agotado esperando canal {}", endpoint.channel));
        }
        let (tcp, _) = tokio::time::timeout(rem, listener.accept())
            .await
            .map_err(|_| format!("Timeout aceptando canal {}", endpoint.channel))?
            .map_err(|e| format!("Error TCP en {}: {}", endpoint.channel, e))?;
        let _ = tcp.set_nodelay(true);

        let Ok(Ok(mut tls)) = tokio::time::timeout(Duration::from_secs(5), acceptor.accept(tcp)).await else {
            continue;
        };
        let Ok(hello) = read_frame::<_, VisionLanHello>(&mut tls).await else {
            continue;
        };
        if hello.version == PROTOCOL_VERSION
            && hello.session_id == expected_session
            && hello.channel == endpoint.channel
            && hello.token.eq_ignore_ascii_case(&endpoint.token)
        {
            return Ok(tls);
        }
    }
}

#[allow(clippy::too_many_arguments)]
async fn run_lan_vision_session_loop(
    bridge: VisionLiveBridge,
    acceptor: TlsAcceptor,
    offer: VisionLanOffer,
    video_listener: TcpListener,
    control_listener: TcpListener,
    audio_listener: Option<TcpListener>,
    hw_preference: String,
    mut shut_rx: watch::Receiver<bool>,
    on_status: Arc<dyn Fn(String) + Send + Sync>,
) -> Result<(), String> {
    let wait_timeout = Duration::from_secs(OFFER_LIFETIME_SECS as u64);

    let video_fut = accept_verified_channel(
        video_listener,
        acceptor.clone(),
        offer.session_id.clone(),
        offer.video.clone(),
        wait_timeout,
    );
    let control_fut = accept_verified_channel(
        control_listener,
        acceptor.clone(),
        offer.session_id.clone(),
        offer.control.clone(),
        wait_timeout,
    );

    let (video_stream, control_stream) = tokio::select! {
        _ = shut_rx.changed() => return Ok(()),
        res = async { tokio::try_join!(video_fut, control_fut) } => res?,
    };

    let audio_stream = if let (Some(al), Some(ae)) = (audio_listener, offer.audio.clone()) {
        match accept_verified_channel(al, acceptor, offer.session_id.clone(), ae, Duration::from_secs(8)).await {
            Ok(s) => Some(s),
            Err(_) => {
                if let Ok(mut m) = bridge.metrics.lock() {
                    m.audio_status = "Audio degradado (canal silencioso)".to_string();
                }
                None
            }
        }
    } else {
        None
    };

    run_connected_streams(
        bridge,
        video_stream,
        control_stream,
        audio_stream,
        hw_preference,
        shut_rx,
        on_status,
    )
    .await
}

async fn run_connected_streams<S>(
    bridge: VisionLiveBridge,
    video_stream: S,
    control_stream: S,
    audio_stream: Option<S>,
    hw_preference: String,
    shut_rx: watch::Receiver<bool>,
    on_status: Arc<dyn Fn(String) + Send + Sync>,
) -> Result<(), String>
where
    S: tokio::io::AsyncRead + tokio::io::AsyncWrite + Unpin + Send + 'static,
{
    if let Ok(mut m) = bridge.metrics.lock() {
        m.connected = true;
        m.phase = "Recibiendo flujo de video en vivo".to_string();
    }
    on_status("VisionEngine conectado con LINK Control (Video + Control activos).".to_string());

    let (in_tx, mut in_rx) = mpsc::unbounded_channel::<Vec<u8>>();
    if let Ok(mut slot) = bridge.input_tx.lock() {
        *slot = Some(in_tx);
    }
    let mut ctl_shut = shut_rx.clone();
    let ctl_task = tokio::spawn(async move {
        let mut ctl = control_stream;
        loop {
            tokio::select! {
                _ = ctl_shut.changed() => break,
                maybe = in_rx.recv() => {
                    let Some(frame) = maybe else { break };
                    if ctl.write_all(&frame).await.is_err() || ctl.flush().await.is_err() {
                        break;
                    }
                }
            }
        }
    });

    let audio_task = audio_stream.map(|stream| {
        let b = bridge.clone();
        let s = shut_rx.clone();
        tokio::spawn(async move {
            let _ = run_audio_stream(stream, b, s).await;
        })
    });

    let vid_res = run_video_stream(video_stream, bridge.clone(), hw_preference, shut_rx.clone()).await;

    ctl_task.abort();
    if let Some(at) = audio_task {
        at.abort();
    }
    vid_res
}

fn parse_session_header(header: &[u8; 12]) -> Result<VideoSessionGeometry, String> {
    let width = u32::from_be_bytes([header[4], header[5], header[6], header[7]]);
    let height = u32::from_be_bytes([header[8], header[9], header[10], header[11]]);
    let rotation = (header[1] as u16) * 90;
    let advertised = if header[2] == 0 {
        MAX_VIDEO_PACKET_LEN
    } else {
        (header[2] as usize) * PACKET_LENGTH_UNIT
    };
    if width == 0 || width > 16384 || height == 0 || height > 16384 || ![0, 90, 180, 270].contains(&rotation) {
        return Err(format!("Geometría de sesión VE inválida: {}x{} {}°", width, height, rotation));
    }
    Ok(VideoSessionGeometry {
        width,
        height,
        rotation_degrees: rotation,
        max_packet_length: advertised.min(MAX_VIDEO_PACKET_LEN).max(PACKET_LENGTH_UNIT),
    })
}

fn build_ffmpeg_decode_args(codec: VideoCodec, geom: VideoSessionGeometry, backend: &str) -> Vec<String> {
    let demuxer = match codec {
        VideoCodec::H264 => "h264",
        VideoCodec::H265 => "hevc",
        VideoCodec::Av1 => "obu",
        VideoCodec::Vp8 | VideoCodec::Vp9 => "ivf",
    };
    let rotation = match geom.rotation_degrees {
        90 => ",transpose=clock",
        180 => ",hflip,vflip",
        270 => ",transpose=cclock",
        _ => "",
    };
    let mut args = vec![
        "-hide_banner".to_string(),
        "-loglevel".to_string(),
        "error".to_string(),
        "-flags".to_string(),
        "low_delay".to_string(),
    ];

    let lower = backend.to_lowercase();
    if lower != "software" {
        if lower == "vaapi" {
            args.extend(["-vaapi_device".into(), "/dev/dri/renderD128".into()]);
        }
        args.extend(["-hwaccel".into(), lower.clone()]);
        if lower != "d3d11va" && lower != "dxva2" {
            args.extend(["-hwaccel_output_format".into(), lower.clone()]);
        }
    }

    args.extend([
        "-probesize".into(),
        "32".into(),
        "-analyzeduration".into(),
        "0".into(),
        "-f".into(),
        demuxer.into(),
        "-i".into(),
        "pipe:0".into(),
    ]);

    let download = if lower == "software" || lower == "d3d11va" || lower == "dxva2" {
        ""
    } else {
        "hwdownload,format=nv12,"
    };
    let vf = format!(
        "{}scale={}:{}:flags=fast_bilinear{}",
        download, geom.width, geom.height, rotation
    );
    args.extend([
        "-an".into(),
        "-vf".into(),
        vf,
        "-flush_packets".into(),
        "1".into(),
        "-fps_mode".into(),
        "passthrough".into(),
        "-pix_fmt".into(),
        "rgba".into(),
        "-f".into(),
        "rawvideo".into(),
        "pipe:1".into(),
    ]);
    args
}

fn select_backend_candidates(preference: &str) -> Vec<String> {
    let pref = preference.trim().to_lowercase();
    if pref == "software" {
        return vec!["software".to_string()];
    }
    if pref != "automático" && pref != "automatico" && !pref.is_empty() {
        return vec![pref, "software".to_string()];
    }
    #[cfg(target_os = "windows")]
    {
        vec![
            "d3d11va".to_string(),
            "cuda".to_string(),
            "qsv".to_string(),
            "dxva2".to_string(),
            "software".to_string(),
        ]
    }
    #[cfg(not(target_os = "windows"))]
    {
        let mut candidates = Vec::new();
        if std::path::Path::new("/dev/dri/renderD128").exists() {
            candidates.push("vaapi".to_string());
        }
        for b in ["vulkan", "cuda", "qsv"] {
            candidates.push(b.to_string());
        }
        candidates.push("software".to_string());
        candidates
    }
}

struct ActiveDecoder {
    child: tokio::process::Child,
    stdin: tokio::process::ChildStdin,
    frame_task: tokio::task::JoinHandle<()>,
    backend: String,
    geom: VideoSessionGeometry,
    codec: VideoCodec,
}

impl ActiveDecoder {
    fn spawn(
        codec: VideoCodec,
        geom: VideoSessionGeometry,
        backend: &str,
        bridge: VisionLiveBridge,
    ) -> Result<Self, String> {
        let args = build_ffmpeg_decode_args(codec, geom, backend);
        let mut child = tokio_command_no_window(ffmpeg_binary())
            .args(&args)
            .stdin(Stdio::piped())
            .stdout(Stdio::piped())
            .stderr(Stdio::null())
            .kill_on_drop(true)
            .spawn()
            .map_err(|e| format!("No se pudo iniciar FFmpeg ({}): {}", backend, e))?;

        let stdin = child.stdin.take().ok_or("Sin stdin FFmpeg")?;
        let mut stdout = child.stdout.take().ok_or("Sin stdout FFmpeg")?;
        let (out_w, out_h) = geom.output_size();
        let frame_bytes = (out_w as usize) * (out_h as usize) * 4;
        let backend_label = backend.to_uppercase();

        let frame_task = tokio::spawn(async move {
            let mut buf = vec![0u8; frame_bytes];
            let mut seq = 0u64;
            let mut fps_window_start = Instant::now();
            let mut fps_window_frames = 0u32;

            loop {
                if stdout.read_exact(&mut buf).await.is_err() {
                    break;
                }
                seq = seq.wrapping_add(1);
                fps_window_frames += 1;

                if let Ok(mut slot) = bridge.latest_frame.lock() {
                    *slot = Some(DecodedFrame {
                        width: out_w,
                        height: out_h,
                        rgba: buf.clone(),
                        seq,
                    });
                }

                let elapsed = fps_window_start.elapsed().as_secs_f32();
                if let Ok(mut m) = bridge.metrics.lock() {
                    m.frames_decoded = seq;
                    m.width = out_w;
                    m.height = out_h;
                    m.actual_decoder = backend_label.clone();
                    if elapsed >= 0.5 {
                        m.fps = fps_window_frames as f32 / elapsed;
                        fps_window_frames = 0;
                        fps_window_start = Instant::now();
                    }
                }
            }
        });

        Ok(Self {
            child,
            stdin,
            frame_task,
            backend: backend.to_string(),
            geom,
            codec,
        })
    }

    async fn write_ivf_header_if_needed(&mut self) -> Result<(), String> {
        if self.codec != VideoCodec::Vp8 && self.codec != VideoCodec::Vp9 {
            return Ok(());
        }
        let mut hdr = [0u8; 32];
        hdr[0..4].copy_from_slice(b"DKIF");
        hdr[6..8].copy_from_slice(&32u16.to_le_bytes());
        hdr[8..12].copy_from_slice(if self.codec == VideoCodec::Vp8 { b"VP80" } else { b"VP90" });
        hdr[12..14].copy_from_slice(&(self.geom.width as u16).to_le_bytes());
        hdr[14..16].copy_from_slice(&(self.geom.height as u16).to_le_bytes());
        hdr[16..20].copy_from_slice(&1000u32.to_le_bytes());
        hdr[20..24].copy_from_slice(&1u32.to_le_bytes());
        self.stdin.write_all(&hdr).await.map_err(|e| e.to_string())
    }

    async fn write_packet(&mut self, payload: &[u8], pts_us: Option<i64>) -> Result<(), String> {
        if self.codec == VideoCodec::Vp8 || self.codec == VideoCodec::Vp9 {
            let mut ivf = [0u8; 12];
            ivf[0..4].copy_from_slice(&(payload.len() as u32).to_le_bytes());
            let ts = pts_us.unwrap_or(0).max(0) as u64 / 1000;
            ivf[4..12].copy_from_slice(&ts.to_le_bytes());
            self.stdin.write_all(&ivf).await.map_err(|e| e.to_string())?;
        }
        self.stdin.write_all(payload).await.map_err(|e| e.to_string())?;
        self.stdin.flush().await.map_err(|e| e.to_string())
    }

    async fn stop(mut self) {
        drop(self.stdin);
        let _ = self.child.kill().await;
        self.frame_task.abort();
    }
}

async fn run_video_stream<S: tokio::io::AsyncRead + Unpin>(
    mut stream: S,
    bridge: VisionLiveBridge,
    hw_preference: String,
    mut shut_rx: watch::Receiver<bool>,
) -> Result<(), String> {
    let mut codec_bytes = [0u8; 4];
    stream
        .read_exact(&mut codec_bytes)
        .await
        .map_err(|e| format!("Error leyendo codec VE: {}", e))?;
    let raw_codec = u32::from_be_bytes(codec_bytes);
    let codec = VideoCodec::from_be_u32(raw_codec)
        .ok_or_else(|| format!("Codec de video VE no soportado: 0x{:08x}", raw_codec))?;

    let mut hdr = [0u8; 12];
    stream
        .read_exact(&mut hdr)
        .await
        .map_err(|e| format!("Error leyendo cabecera de sesión VE: {}", e))?;
    if (hdr[0] & 0x80) == 0 {
        return Err("VisionEngine esperaba un encabezado de sesión inicial.".to_string());
    }
    let mut geom = parse_session_header(&hdr)?;

    if let Ok(mut m) = bridge.metrics.lock() {
        m.codec_name = format!("{:?}", codec);
        let (w, h) = geom.output_size();
        m.width = w;
        m.height = h;
    }

    let candidates = select_backend_candidates(&hw_preference);
    let mut candidate_idx = 0usize;
    let mut decoder = ActiveDecoder::spawn(codec, geom, &candidates[candidate_idx], bridge.clone())?;
    decoder.write_ivf_header_if_needed().await?;

    let mut config_packet: Option<Vec<u8>> = None;
    let mut bytes_window = 0usize;
    let mut bytes_timer = Instant::now();

    loop {
        tokio::select! {
            _ = shut_rx.changed() => {
                decoder.stop().await;
                return Ok(());
            }
            rd = stream.read_exact(&mut hdr) => {
                if rd.is_err() {
                    decoder.stop().await;
                    return Ok(());
                }
            }
        }

        if (hdr[0] & 0x80) != 0 {
            let next_geom = parse_session_header(&hdr)?;
            if next_geom.width != geom.width
                || next_geom.height != geom.height
                || next_geom.rotation_degrees != geom.rotation_degrees
            {
                geom = next_geom;
                decoder.stop().await;
                decoder = ActiveDecoder::spawn(codec, geom, &candidates[candidate_idx], bridge.clone())?;
                decoder.write_ivf_header_if_needed().await?;
                if let Some(ref cfg) = config_packet {
                    let _ = decoder.write_packet(cfg, None).await;
                }
            }
            continue;
        }

        let pts_flags = u64::from_be_bytes([hdr[0], hdr[1], hdr[2], hdr[3], hdr[4], hdr[5], hdr[6], hdr[7]]);
        let pkt_len = u32::from_be_bytes([hdr[8], hdr[9], hdr[10], hdr[11]]) as usize;
        if pkt_len == 0 || pkt_len > geom.max_packet_length {
            decoder.stop().await;
            return Err(format!("Paquete de video VE inválido: {} bytes", pkt_len));
        }

        let mut payload = vec![0u8; pkt_len];
        stream
            .read_exact(&mut payload)
            .await
            .map_err(|e| format!("Stream de video interrumpido: {}", e))?;

        let is_config = (pts_flags & CONFIG_FLAG) != 0;
        let is_key = (pts_flags & KEYFRAME_FLAG) != 0;
        let pts_us = if is_config {
            config_packet = Some(payload.clone());
            if let Ok(mut g) = bridge.last_video_config.lock() {
                *g = Some((codec, payload.clone()));
            }
            None
        } else {
            Some((pts_flags & (KEYFRAME_FLAG - 1)) as i64)
        };

        if let Ok(g) = bridge.stream_tap_tx.lock() {
            if let Some(ref tap_tx) = *g {
                let _ = tap_tx.send(EncodedVideoPacket {
                    codec,
                    payload: payload.clone(),
                    is_config,
                    is_keyframe: is_key,
                });
            }
        }

        bytes_window += pkt_len;
        let bt_elapsed = bytes_timer.elapsed().as_secs_f32();
        if bt_elapsed >= 0.5 {
            let mbps = (bytes_window as f32 * 8.0) / (bt_elapsed * 1_000_000.0);
            if let Ok(mut m) = bridge.metrics.lock() {
                m.bitrate_mbps = mbps;
            }
            bytes_window = 0;
            bytes_timer = Instant::now();
        }

        if decoder.write_packet(&payload, pts_us).await.is_err() {
            if candidate_idx + 1 < candidates.len() {
                candidate_idx += 1;
                decoder.stop().await;
                decoder = ActiveDecoder::spawn(codec, geom, &candidates[candidate_idx], bridge.clone())?;
                decoder.write_ivf_header_if_needed().await?;
                if let Some(ref cfg) = config_packet {
                    let _ = decoder.write_packet(cfg, None).await;
                }
                let _ = decoder.write_packet(&payload, pts_us).await;
            } else {
                let backend_name = decoder.backend.clone();
                decoder.stop().await;
                return Err(format!("El decodificador FFmpeg ({}) se detuvo.", backend_name));
            }
        }
    }
}

async fn run_audio_stream<S: tokio::io::AsyncRead + Unpin>(
    mut stream: S,
    bridge: VisionLiveBridge,
    mut shut_rx: watch::Receiver<bool>,
) -> Result<(), String> {
    let mut codec_bytes = [0u8; 4];
    stream.read_exact(&mut codec_bytes).await.map_err(|e| e.to_string())?;
    let raw = u32::from_be_bytes(codec_bytes);
    let Some(codec) = AudioCodec::from_be_u32(raw) else {
        return Ok(());
    };
    if codec == AudioCodec::Disabled || codec == AudioCodec::ConfigurationError {
        return Ok(());
    }

    let ffplay_bin = if cfg!(target_os = "windows") { "ffplay.exe" } else { "ffplay" };
    let fmt_args: Vec<&str> = match codec {
        AudioCodec::Raw => vec!["-f", "s16le", "-ar", "48000", "-ac", "2"],
        AudioCodec::Aac => vec!["-f", "aac"],
        AudioCodec::Flac => vec!["-f", "flac"],
        AudioCodec::Opus => vec!["-f", "ogg"],
        _ => vec![],
    };

    let mut child_opt = tokio_command_no_window(ffplay_bin)
        .args(["-nodisp", "-autoexit", "-loglevel", "quiet", "-fflags", "nobuffer", "-flags", "low_delay"])
        .args(&fmt_args)
        .arg("-i")
        .arg("pipe:0")
        .stdin(Stdio::piped())
        .stdout(Stdio::null())
        .stderr(Stdio::null())
        .kill_on_drop(true)
        .spawn()
        .ok();
    let mut stdin_opt = child_opt.as_mut().and_then(|c| c.stdin.take());

    if let Ok(mut m) = bridge.metrics.lock() {
        m.audio_active = stdin_opt.is_some();
        m.audio_status = if stdin_opt.is_some() {
            format!("Audio en vivo ({:?})", codec)
        } else {
            format!("Audio recibido ({:?}, instala ffplay para reproducción)", codec)
        };
    }

    let mut hdr = [0u8; 12];
    loop {
        tokio::select! {
            _ = shut_rx.changed() => break,
            rd = stream.read_exact(&mut hdr) => {
                if rd.is_err() { break; }
            }
        }
        let flags = u64::from_be_bytes([hdr[0], hdr[1], hdr[2], hdr[3], hdr[4], hdr[5], hdr[6], hdr[7]]);
        let len = u32::from_be_bytes([hdr[8], hdr[9], hdr[10], hdr[11]]) as usize;
        if len == 0 || len > MAX_VIDEO_PACKET_LEN {
            break;
        }
        let mut payload = vec![0u8; len];
        if stream.read_exact(&mut payload).await.is_err() {
            break;
        }
        let is_cfg = (flags & CONFIG_FLAG) != 0;
        let muted = bridge.audio_muted.lock().map(|g| *g).unwrap_or(false);
        if !is_cfg && !muted {
            if let Some(ref mut stdin) = stdin_opt {
                if stdin.write_all(&payload).await.is_err() {
                    stdin_opt = None;
                }
            }
        }
    }

    if let Some(mut child) = child_opt {
        let _ = child.kill().await;
    }
    Ok(())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn encodes_input_command_with_4_byte_be_length() {
        let cmd = VisionInputCommand::touch(0, 540, 1200, 1080, 2400, true);
        let frame = cmd.encode_frame().unwrap();
        let len = u32::from_be_bytes([frame[0], frame[1], frame[2], frame[3]]) as usize;
        assert_eq!(len, frame.len() - 4);
        let txt = String::from_utf8(frame[4..].to_vec()).unwrap();
        assert!(txt.contains("\"Type\":2"));
        assert!(txt.contains("\"ScreenWidth\":1080"));
    }

    #[test]
    fn parses_video_session_header_with_rotation() {
        let mut hdr = [0u8; 12];
        hdr[0] = 0x80;
        hdr[1] = 1; // 90 deg
        hdr[2] = 4; // 1 MB
        hdr[4..8].copy_from_slice(&1080u32.to_be_bytes());
        hdr[8..12].copy_from_slice(&2400u32.to_be_bytes());
        let g = parse_session_header(&hdr).unwrap();
        assert_eq!(g.width, 1080);
        assert_eq!(g.height, 2400);
        assert_eq!(g.rotation_degrees, 90);
        assert_eq!(g.output_size(), (2400, 1080));
    }

    #[test]
    fn clamps_capture_params_and_serializes_usb_offer() {
        let (br, sz, fps) = clamp_capture_params(50_000_000, 1080, 120);
        assert_eq!((br, sz, fps), (15_000_000, 1080, 60));
        let offer = UsbVideoSourceOffer {
            port: USB_DEVICE_VIDEO_PORT,
            token: "A".repeat(64),
            bitrate: br,
            max_size: sz,
            fps,
            control_port: USB_DEVICE_CONTROL_PORT,
            control_token: "B".repeat(64),
            audio_port: USB_DEVICE_AUDIO_PORT,
            audio_token: "C".repeat(64),
            mute_device_audio: true,
            audio_enabled: true,
            files_port: 0,
            files_token: String::new(),
            files_wire_version: 0,
            capture_generation: 1,
            audio_source: "Output".to_string(),
        };
        let json = serde_json::to_string(&offer).unwrap();
        assert!(json.contains("\"Port\":27215"));
        assert!(json.contains("\"ControlPort\":27216"));
        assert!(json.contains("\"AudioPort\":27217"));
        assert!(json.contains("\"AudioSource\":\"Output\""));
    }

    #[test]
    fn builds_decode_args_and_backend_candidates() {
        assert_eq!(select_backend_candidates("software"), vec!["software"]);
        assert_eq!(select_backend_candidates("cuda"), vec!["cuda", "software"]);
        let auto = select_backend_candidates("Automático");
        assert_eq!(auto.last().map(String::as_str), Some("software"));

        let geom = VideoSessionGeometry {
            width: 1080,
            height: 2400,
            rotation_degrees: 0,
            max_packet_length: 1_048_576,
        };
        let sw_args = build_ffmpeg_decode_args(VideoCodec::H264, geom, "software");
        assert!(sw_args.contains(&"h264".to_string()));
        assert!(!sw_args.contains(&"-hwaccel".to_string()));

        let vaapi_args = build_ffmpeg_decode_args(VideoCodec::H265, geom, "vaapi");
        assert!(vaapi_args.contains(&"hevc".to_string()));
        assert!(vaapi_args.contains(&"-hwaccel".to_string()));
        assert!(vaapi_args.iter().any(|a| a.contains("hwdownload,format=nv12")));
    }
}
