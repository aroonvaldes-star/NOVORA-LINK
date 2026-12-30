use crate::adb;
use crate::control::{read_frame, ControlIdentity, PROTOCOL_VERSION};
use crate::platform::tokio_command_no_window;
use rand::Rng;
use serde::{Deserialize, Serialize};
use std::net::{IpAddr, Ipv4Addr, SocketAddr};
use std::path::PathBuf;
use std::process::Stdio;
use std::sync::{Arc, Mutex as StdMutex};
use std::time::{Duration, Instant};
use tokio::io::{AsyncBufReadExt, AsyncReadExt, AsyncWriteExt, BufReader};
use tokio::net::{TcpListener, TcpStream};
use tokio::sync::watch;
use tokio_rustls::TlsAcceptor;

pub const RELAY_DATA_PORT: u16 = 27184;
pub const LINK_PROTO_NAME: &str = "NOVORA-LINK";
pub const LINK_PROTO_VERSION: u32 = 2;
pub const DATA_AUTH_ACK: &str = "NOVORA-LINK|2|DATA|ACK";

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct UsbLinkOffer {
    pub transport: String,
    pub token: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LanLinkOffer {
    pub host: String,
    pub port: u16,
    pub fingerprint: String,
    pub token: String,
    pub transport: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LinkHello {
    pub version: i32,
    pub channel: String,
    pub token: String,
}

#[derive(Debug, Clone)]
pub struct LinkExperimentalConfig {
    pub enabled: bool,
    pub le_cap_mbps: u32,
    pub ve_cap_mbps: u32,
    pub files_cap_mbps: u32,
    #[allow(dead_code)]
    pub qos_priority: String,
}

impl Default for LinkExperimentalConfig {
    fn default() -> Self {
        Self {
            enabled: false,
            le_cap_mbps: 150,
            ve_cap_mbps: 35,
            files_cap_mbps: 80,
            qos_priority: "Balanceado".to_string(),
        }
    }
}

#[derive(Debug, Clone, Default)]
pub struct LiveLinkTelemetry {
    pub started: bool,
    pub relay_running: bool,
    pub tunnel_connected: bool,
    pub transport: String,
    pub state_label: String,
    pub status_message: String,
    pub relay_binary: String,
    pub restarts: u32,
    pub tx_bytes: u64,
    pub rx_bytes: u64,
    pub tx_packets: u64,
    pub rx_packets: u64,
    pub up_mbps: f32,
    pub down_mbps: f32,
    pub relay_mb: f32,
    pub tunnel_rtt_ms: Option<f32>,
    pub tunnel_down_mbps: Option<f32>,
    pub tunnel_up_mbps: Option<f32>,
    pub speedtest_url: Option<String>,
    pub last_error: Option<String>,
}

/// Shared real-time LinkEngine bridge owned by the desktop app and driven by `ControlServer`.
#[derive(Clone)]
pub struct LinkLiveBridge {
    pub telemetry: Arc<StdMutex<LiveLinkTelemetry>>,
    shutdown_tx: Arc<StdMutex<Option<watch::Sender<bool>>>>,
    speedtest_shutdown: Arc<StdMutex<Option<watch::Sender<bool>>>>,
}

impl LinkLiveBridge {
    pub fn new() -> Self {
        Self {
            telemetry: Arc::new(StdMutex::new(LiveLinkTelemetry {
                transport: "USB".to_string(),
                state_label: "Detenida".to_string(),
                status_message: "Conecta el teléfono por USB o LAN y habilita LinkEngine desde LINK Control.".to_string(),
                ..Default::default()
            })),
            shutdown_tx: Arc::new(StdMutex::new(None)),
            speedtest_shutdown: Arc::new(StdMutex::new(None)),
        }
    }

    pub fn is_started(&self) -> bool {
        self.shutdown_tx.lock().map(|g| g.is_some()).unwrap_or(false)
    }

    #[allow(dead_code)]
    pub fn is_connected(&self) -> bool {
        self.telemetry
            .lock()
            .map(|g| g.started && (g.tunnel_connected || g.relay_running))
            .unwrap_or(false)
    }

    pub fn snapshot(&self) -> LiveLinkTelemetry {
        self.telemetry.lock().map(|g| g.clone()).unwrap_or_default()
    }

    pub fn reset_metrics(&self) {
        if let Ok(mut t) = self.telemetry.lock() {
            t.tx_bytes = 0;
            t.rx_bytes = 0;
            t.tx_packets = 0;
            t.rx_packets = 0;
            t.up_mbps = 0.0;
            t.down_mbps = 0.0;
            t.relay_mb = 0.0;
            t.tunnel_rtt_ms = None;
            t.tunnel_down_mbps = None;
            t.tunnel_up_mbps = None;
        }
    }

    pub fn stop(&self) {
        if let Ok(mut g) = self.shutdown_tx.lock() {
            if let Some(tx) = g.take() {
                let _ = tx.send(true);
            }
        }
        if let Ok(mut g) = self.speedtest_shutdown.lock() {
            if let Some(tx) = g.take() {
                let _ = tx.send(true);
            }
        }
        if let Ok(mut t) = self.telemetry.lock() {
            t.started = false;
            t.relay_running = false;
            t.tunnel_connected = false;
            t.state_label = "Detenida".to_string();
            t.status_message = "LinkEngine detenido.".to_string();
            t.up_mbps = 0.0;
            t.down_mbps = 0.0;
            t.relay_mb = 0.0;
            t.tx_bytes = 0;
            t.rx_bytes = 0;
            t.tx_packets = 0;
            t.rx_packets = 0;
            t.speedtest_url = None;
        }
    }
}

#[derive(Debug, Clone)]
pub struct LinkEngineState {
    pub active: bool,
    pub relay_running: bool,
    pub tunnel_connected: bool,
    pub route: String,
    pub state_label: String,
    pub status_message: String,
    pub show_tech_details: bool,
    pub up_mbps: f32,
    pub down_mbps: f32,
    pub relay_mb: f32,
    pub tx_packets: u64,
    pub rx_packets: u64,
    pub restarts: u32,
    pub tunnel_rtt_ms: Option<f32>,
    pub tunnel_down_mbps: Option<f32>,
    pub tunnel_up_mbps: Option<f32>,
    pub speedtest_url: Option<String>,
    pub internet_rtt_ms: Option<f32>,
    pub internet_status: String,
    pub testing_internet: bool,
    pub experimental: LinkExperimentalConfig,
}

impl Default for LinkEngineState {
    fn default() -> Self {
        Self {
            active: false,
            relay_running: false,
            tunnel_connected: false,
            route: "USB".to_string(),
            state_label: "Detenida".to_string(),
            status_message: "Conecta el teléfono por USB o Wi-Fi y prepara la ruta.".to_string(),
            show_tech_details: false,
            up_mbps: 0.0,
            down_mbps: 0.0,
            relay_mb: 0.0,
            tx_packets: 0,
            rx_packets: 0,
            restarts: 0,
            tunnel_rtt_ms: None,
            tunnel_down_mbps: None,
            tunnel_up_mbps: None,
            speedtest_url: None,
            internet_rtt_ms: None,
            internet_status: "Sin probar en esta sesión.".to_string(),
            testing_internet: false,
            experimental: LinkExperimentalConfig::default(),
        }
    }
}

impl LinkEngineState {
    pub fn reset_session_metrics(&mut self) {
        self.up_mbps = 0.0;
        self.down_mbps = 0.0;
        self.relay_mb = 0.0;
        self.tx_packets = 0;
        self.rx_packets = 0;
        self.tunnel_rtt_ms = None;
        self.tunnel_down_mbps = None;
        self.tunnel_up_mbps = None;
    }

    pub fn sync_from_bridge(&mut self, bridge: &LinkLiveBridge) {
        let s = bridge.snapshot();
        self.active = s.started;
        self.relay_running = s.relay_running;
        self.tunnel_connected = s.tunnel_connected;
        if !s.transport.is_empty() {
            self.route = s.transport;
        }
        self.state_label = s.state_label;
        self.status_message = s.status_message;
        self.up_mbps = s.up_mbps;
        self.down_mbps = s.down_mbps;
        self.relay_mb = s.relay_mb;
        self.tx_packets = s.tx_packets;
        self.rx_packets = s.rx_packets;
        self.restarts = s.restarts;
        self.tunnel_rtt_ms = s.tunnel_rtt_ms;
        self.tunnel_down_mbps = s.tunnel_down_mbps;
        self.tunnel_up_mbps = s.tunnel_up_mbps;
        self.speedtest_url = s.speedtest_url;
    }
}

pub fn create_data_auth_payload(token: &str) -> String {
    format!("{}|{}|DATA|{}", LINK_PROTO_NAME, LINK_PROTO_VERSION, token.trim().to_lowercase())
}

#[allow(dead_code)]
pub fn is_valid_hex_token(token: &str) -> bool {
    token.len() == 64 && token.chars().all(|c| c.is_ascii_hexdigit())
}

fn generate_hex_token_lower() -> String {
    let mut rng = rand::thread_rng();
    let bytes: [u8; 32] = rng.gen();
    hex::encode(bytes)
}

/// Parses real relay telemetry lines: `LE_METRIC tx=<bytes> rx=<bytes> txp=<pkts> rxp=<pkts>`.
pub fn parse_le_metric_line(line: &str) -> Option<(u64, u64, u64, u64)> {
    let trimmed = line.trim();
    if !trimmed.starts_with("LE_METRIC ") {
        return None;
    }
    let parts: Vec<&str> = trimmed.split_whitespace().collect();
    if parts.len() != 5 {
        return None;
    }
    let tx = parts[1].strip_prefix("tx=")?.parse::<u64>().ok()?;
    let rx = parts[2].strip_prefix("rx=")?.parse::<u64>().ok()?;
    let txp = parts[3].strip_prefix("txp=")?.parse::<u64>().ok()?;
    let rxp = parts[4].strip_prefix("rxp=")?.parse::<u64>().ok()?;
    Some((tx, rx, txp, rxp))
}

/// Locates the native `novora-linkengine-relay` executable on Linux or Windows.
pub fn find_relay_binary() -> Option<PathBuf> {
    let bin_name = if cfg!(target_os = "windows") {
        "novora-linkengine-relay.exe"
    } else {
        "novora-linkengine-relay"
    };

    let mut candidates = Vec::new();
    if let Ok(exe) = std::env::current_exe() {
        if let Some(dir) = exe.parent() {
            candidates.push(dir.join("Tools").join("LinkEngine").join(bin_name));
            candidates.push(dir.join(bin_name));
        }
    }
    if let Ok(cwd) = std::env::current_dir() {
        candidates.push(cwd.join("Tools").join("LinkEngine").join(bin_name));
        candidates.push(cwd.join("src/LINUX/LinkRelay/target/release").join(bin_name));
        candidates.push(cwd.join("../LINUX/LinkRelay/target/release").join(bin_name));
        candidates.push(cwd.join("src/WINDOWS/LinkEngine/Network/Native/NovoraRelay/target/release").join(bin_name));
        candidates.push(cwd.join("../WINDOWS/LinkEngine/Network/Native/NovoraRelay/target/release").join(bin_name));
    }
    #[cfg(debug_assertions)]
    {
        let manifest_dir = std::path::Path::new(env!("CARGO_MANIFEST_DIR"));
        candidates.push(manifest_dir.join("../LINUX/LinkRelay/target/release").join(bin_name));
        candidates.push(manifest_dir.join("../WINDOWS/LinkEngine/Network/Native/NovoraRelay/target/release").join(bin_name));
    }

    candidates.into_iter().find(|p| p.is_file())
}

async fn write_link_frame<W: AsyncWriteExt + Unpin>(writer: &mut W, payload: &str) -> Result<(), String> {
    let bytes = payload.as_bytes();
    if bytes.is_empty() || bytes.len() > 1024 {
        return Err("Frame CONTROL de LinkEngine fuera de límite.".to_string());
    }
    writer
        .write_all(&(bytes.len() as u32).to_be_bytes())
        .await
        .map_err(|e| e.to_string())?;
    writer.write_all(bytes).await.map_err(|e| e.to_string())?;
    writer.flush().await.map_err(|e| e.to_string())
}

async fn read_link_frame<R: AsyncReadExt + Unpin>(reader: &mut R) -> Result<String, String> {
    let mut hdr = [0u8; 4];
    reader.read_exact(&mut hdr).await.map_err(|e| e.to_string())?;
    let len = u32::from_be_bytes(hdr) as usize;
    if len == 0 || len > 1024 {
        return Err("Longitud de frame LinkEngine inválida.".to_string());
    }
    let mut buf = vec![0u8; len];
    reader.read_exact(&mut buf).await.map_err(|e| e.to_string())?;
    String::from_utf8(buf).map_err(|e| e.to_string())
}

/// Starts a real LinkEngine session (USB or LAN):
/// 1. Launches `novora-linkengine-relay` on 127.0.0.1:27184 with `NOVORA_RELAY_TOKEN` and waits for `LE_READY`.
/// 2. If USB: binds `adb reverse tcp:27184 tcp:27184` and returns `UsbLinkOffer` JSON.
/// 3. If LAN: starts an authenticated TLS DATA gateway (`LinuxLanLinkGateway` protocol) and returns `LanLinkOffer` JSON.
/// 4. Continuously streams real `LE_METRIC` counters and auto-recovers relay crashes (1s..8s backoff).
pub async fn start_real_link_session(
    bridge: LinkLiveBridge,
    identity: ControlIdentity,
    bind_ip: Ipv4Addr,
    transport: String,
    usb_serial: Option<String>,
    on_status: Arc<dyn Fn(String) + Send + Sync>,
) -> Result<String, String> {
    bridge.stop();

    let relay_path = find_relay_binary().ok_or_else(|| {
        "No se encontró el binario nativo novora-linkengine-relay (colócalo en Tools/LinkEngine/).".to_string()
    })?;

    let relay_token = generate_hex_token_lower();
    let (shut_tx, shut_rx) = watch::channel(false);
    if let Ok(mut g) = bridge.shutdown_tx.lock() {
        *g = Some(shut_tx);
    }

    // Spawn relay and wait for initial LE_READY before sending offer to Android
    let (ready_tx, ready_rx) = tokio::sync::oneshot::channel::<Result<(), String>>();
    let bridge_sup = bridge.clone();
    let relay_path_sup = relay_path.clone();
    let relay_tok_sup = relay_token.clone();
    let shut_sup = shut_rx.clone();
    let status_sup = on_status.clone();
    tokio::spawn(async move {
        run_relay_supervisor(
            bridge_sup,
            relay_path_sup,
            relay_tok_sup,
            shut_sup,
            Some(ready_tx),
            status_sup,
        )
        .await;
    });

    tokio::time::timeout(Duration::from_secs(8), ready_rx)
        .await
        .map_err(|_| "Timeout esperando LE_READY del relay nativo.".to_string())?
        .map_err(|_| "El supervisor del relay se cerró inesperadamente.".to_string())??;

    if transport == "USB" {
        let serial = usb_serial.ok_or_else(|| "Se requiere un dispositivo ADB conectado para LinkEngine USB.".to_string())?;
        adb::add_usb_reverse(&serial, RELAY_DATA_PORT).await?;

        // Clean up adb reverse on shutdown
        let mut cleanup_rx = shut_rx.clone();
        let serial_clean = serial.clone();
        tokio::spawn(async move {
            let _ = cleanup_rx.changed().await;
            let _ = adb::remove_usb_reverse(&serial_clean, RELAY_DATA_PORT).await;
        });

        let offer = UsbLinkOffer {
            transport: "USB".to_string(),
            token: relay_token,
        };
        if let Ok(mut t) = bridge.telemetry.lock() {
            t.started = true;
            t.relay_running = true;
            t.transport = "USB".to_string();
            t.state_label = "Esperando túnel USB".to_string();
            t.status_message = "Relay activo en tcp:27184 · esperando VPN DATA de LINK Control.".to_string();
            t.relay_binary = relay_path.to_string_lossy().to_string();
        }
        on_status("LinkEngine USB listo (tcp:27184).".to_string());
        serde_json::to_string(&offer).map_err(|e| e.to_string())
    } else {
        // LAN authenticated TLS DATA gateway bridging Android TLS -> 127.0.0.1:27184
        let acceptor = identity.build_tls_acceptor()?;
        let listener = TcpListener::bind(SocketAddr::new(IpAddr::V4(bind_ip), 0))
            .await
            .map_err(|e| format!("No se pudo abrir gateway DATA LAN: {}", e))?;
        let gw_port = listener.local_addr().map_err(|e| e.to_string())?.port();
        let gw_token = generate_hex_token_lower();

        let gw_bridge = bridge.clone();
        let gw_tok = gw_token.clone();
        let gw_relay_tok = relay_token.clone();
        let gw_shut = shut_rx.clone();
        let gw_cb = on_status.clone();
        tokio::spawn(async move {
            run_lan_data_gateway(listener, acceptor, gw_tok, gw_relay_tok, gw_bridge, gw_shut, gw_cb).await;
        });

        let offer = LanLinkOffer {
            host: bind_ip.to_string(),
            port: gw_port,
            fingerprint: identity.fingerprint,
            token: gw_token,
            transport: "LAN".to_string(),
        };
        if let Ok(mut t) = bridge.telemetry.lock() {
            t.started = true;
            t.relay_running = true;
            t.transport = "LAN".to_string();
            t.state_label = "Esperando túnel LAN".to_string();
            t.status_message = format!("Gateway DATA TLS activo en {}:{}.", bind_ip, gw_port);
            t.relay_binary = relay_path.to_string_lossy().to_string();
        }
        on_status(format!("LinkEngine LAN preparado en {}:{}.", bind_ip, gw_port));
        serde_json::to_string(&offer).map_err(|e| e.to_string())
    }
}

async fn run_relay_supervisor(
    bridge: LinkLiveBridge,
    relay_path: PathBuf,
    relay_token: String,
    mut shut_rx: watch::Receiver<bool>,
    mut initial_ready: Option<tokio::sync::oneshot::Sender<Result<(), String>>>,
    on_status: Arc<dyn Fn(String) + Send + Sync>,
) {
    let mut attempt = 0u32;
    loop {
        if *shut_rx.borrow() {
            return;
        }
        let spawn_res = tokio_command_no_window(&relay_path.to_string_lossy())
            .env("NOVORA_RELAY_TOKEN", &relay_token)
            .env("NOVORA_RELAY_EXIT_ON_STDIN_EOF", "1")
            .stdin(Stdio::piped())
            .stdout(Stdio::piped())
            .stderr(Stdio::null())
            .spawn();

        let mut child = match spawn_res {
            Ok(c) => c,
            Err(e) => {
                let err = format!("Error lanzando relay LinkEngine: {}", e);
                if let Some(tx) = initial_ready.take() {
                    let _ = tx.send(Err(err));
                }
                return;
            }
        };

        let _stdin_guard = child.stdin.take();
        let Some(stdout) = child.stdout.take() else {
            let _ = child.kill().await;
            return;
        };

        let mut lines = BufReader::new(stdout).lines();
        let mut last_tx = 0u64;
        let mut last_rx = 0u64;
        let mut last_ts = Instant::now();
        let started_at = Instant::now();

        loop {
            tokio::select! {
                _ = shut_rx.changed() => {
                    if *shut_rx.borrow() {
                        drop(_stdin_guard);
                        let _ = tokio::time::timeout(Duration::from_secs(2), child.wait()).await;
                        let _ = child.kill().await;
                        return;
                    }
                }
                line_res = lines.next_line() => {
                    match line_res {
                        Ok(Some(line)) => {
                            if line.starts_with("LE_READY ") {
                                if let Some(tx) = initial_ready.take() {
                                    let _ = tx.send(Ok(()));
                                }
                                if let Ok(mut t) = bridge.telemetry.lock() {
                                    t.relay_running = true;
                                }
                            } else if let Some((tx, rx, txp, rxp)) = parse_le_metric_line(&line) {
                                let dt = last_ts.elapsed().as_secs_f32().max(0.2);
                                let d_tx = tx.saturating_sub(last_tx);
                                let d_rx = rx.saturating_sub(last_rx);
                                let up_mbps = (d_tx as f32 * 8.0) / (dt * 1_000_000.0);
                                let down_mbps = (d_rx as f32 * 8.0) / (dt * 1_000_000.0);
                                last_tx = tx;
                                last_rx = rx;
                                last_ts = Instant::now();

                                if let Ok(mut t) = bridge.telemetry.lock() {
                                    t.relay_running = true;
                                    t.tx_bytes = tx;
                                    t.rx_bytes = rx;
                                    t.tx_packets = txp;
                                    t.rx_packets = rxp;
                                    t.up_mbps = up_mbps;
                                    t.down_mbps = down_mbps;
                                    t.relay_mb = (tx + rx) as f32 / (1024.0 * 1024.0);
                                    if tx + rx > 0 {
                                        t.tunnel_connected = true;
                                        t.state_label = format!("Activo ({})", t.transport);
                                    }
                                }
                            }
                        }
                        Ok(None) | Err(_) => break,
                    }
                }
            }
        }

        let _ = child.wait().await;
        if *shut_rx.borrow() {
            return;
        }

        if let Some(tx) = initial_ready.take() {
            let _ = tx.send(Err("El relay LinkEngine salió antes de reportar LE_READY.".to_string()));
            return;
        }

        // Exponential backoff recovery matching LinuxLinkRelay.cs (1s -> 8s, max 8 consecutive failures)
        attempt = if started_at.elapsed() > Duration::from_secs(30) {
            1
        } else {
            attempt + 1
        };
        if attempt > 8 {
            if let Ok(mut t) = bridge.telemetry.lock() {
                t.relay_running = false;
                t.state_label = "Error relay".to_string();
                t.last_error = Some("El relay falló 8 veces consecutivas.".to_string());
            }
            on_status("LinkEngine: el relay terminó 8 veces seguidas; reinicia la sesión.".to_string());
            return;
        }

        if let Ok(mut t) = bridge.telemetry.lock() {
            t.relay_running = false;
            t.restarts = attempt;
            t.state_label = format!("Recuperando (#{})...", attempt);
        }
        let backoff = Duration::from_secs((1u64 << (attempt - 1).min(3)).min(8));
        tokio::select! {
            _ = shut_rx.changed() => return,
            _ = tokio::time::sleep(backoff) => {}
        }
    }
}

async fn run_lan_data_gateway(
    listener: TcpListener,
    acceptor: TlsAcceptor,
    expected_token: String,
    relay_token: String,
    bridge: LinkLiveBridge,
    mut shut_rx: watch::Receiver<bool>,
    on_status: Arc<dyn Fn(String) + Send + Sync>,
) {
    loop {
        tokio::select! {
            _ = shut_rx.changed() => break,
            accepted = listener.accept() => {
                let Ok((tcp, _)) = accepted else { continue };
                let _ = tcp.set_nodelay(true);
                let acceptor = acceptor.clone();
                let exp_tok = expected_token.clone();
                let r_tok = relay_token.clone();
                let b = bridge.clone();
                let mut s_rx = shut_rx.clone();
                let cb = on_status.clone();

                tokio::spawn(async move {
                    let Ok(Ok(mut tls)) = tokio::time::timeout(Duration::from_secs(5), acceptor.accept(tcp)).await else {
                        return;
                    };
                    let Ok(hello) = read_frame::<_, LinkHello>(&mut tls).await else { return };
                    if hello.version != PROTOCOL_VERSION
                        || hello.channel != "DATA"
                        || !hello.token.eq_ignore_ascii_case(&exp_tok)
                    {
                        return;
                    }

                    let Ok(mut relay_stream) = TcpStream::connect((Ipv4Addr::LOCALHOST, RELAY_DATA_PORT)).await else {
                        return;
                    };
                    let _ = relay_stream.set_nodelay(true);
                    if write_link_frame(&mut relay_stream, &create_data_auth_payload(&r_tok)).await.is_err() {
                        return;
                    }
                    let Ok(ack) = read_link_frame(&mut relay_stream).await else { return };
                    if ack.trim() != DATA_AUTH_ACK {
                        return;
                    }

                    if let Ok(mut t) = b.telemetry.lock() {
                        t.tunnel_connected = true;
                        t.state_label = "Conectado (LAN)".to_string();
                        t.status_message = "Túnel DATA TLS autenticado activo.".to_string();
                    }
                    cb("LinkEngine LAN: túnel DATA TLS conectado.".to_string());

                    tokio::select! {
                        _ = s_rx.changed() => {}
                        _ = tokio::io::copy_bidirectional(&mut tls, &mut relay_stream) => {}
                    }

                    if let Ok(mut t) = b.telemetry.lock() {
                        t.tunnel_connected = false;
                        if t.started {
                            t.state_label = "Esperando reconexión LAN".to_string();
                        }
                    }
                });
            }
        }
    }
}

/// Starts a lightweight local HTTP/1.1 SpeedTest server for PC ↔ Android tunnel measurement (`link.speedtest`).
pub async fn start_tunnel_speedtest(
    bridge: LinkLiveBridge,
    bind_ip: Ipv4Addr,
    usb_serial: Option<String>,
) -> Result<String, String> {
    if let Ok(mut g) = bridge.speedtest_shutdown.lock() {
        if let Some(prev) = g.take() {
            let _ = prev.send(true);
        }
    }

    let effective_ip = if usb_serial.is_some() {
        Ipv4Addr::LOCALHOST
    } else {
        bind_ip
    };
    let listener = TcpListener::bind(SocketAddr::new(IpAddr::V4(effective_ip), 0))
        .await
        .map_err(|e| format!("No se pudo abrir servidor SpeedTest: {}", e))?;
    let port = listener.local_addr().map_err(|e| e.to_string())?.port();

    if let Some(ref serial) = usb_serial {
        let _ = adb::add_usb_reverse(serial, port).await;
    }

    let url = format!("http://{}:{}/", effective_ip, port);
    let (shut_tx, mut shut_rx) = watch::channel(false);
    if let Ok(mut g) = bridge.speedtest_shutdown.lock() {
        *g = Some(shut_tx);
    }
    if let Ok(mut t) = bridge.telemetry.lock() {
        t.speedtest_url = Some(url.clone());
    }

    let b = bridge.clone();
    tokio::spawn(async move {
        let deadline = tokio::time::Instant::now() + Duration::from_secs(180);
        loop {
            let rem = deadline.saturating_duration_since(tokio::time::Instant::now());
            if rem.is_zero() {
                break;
            }
            tokio::select! {
                _ = shut_rx.changed() => break,
                _ = tokio::time::sleep(rem) => break,
                accepted = listener.accept() => {
                    let Ok((stream, _)) = accepted else { continue };
                    let b_req = b.clone();
                    tokio::spawn(async move {
                        let _ = handle_speedtest_http(stream, b_req).await;
                    });
                }
            }
        }
        if let Some(serial) = usb_serial {
            let _ = adb::remove_usb_reverse(&serial, port).await;
        }
    });

    Ok(url)
}

async fn handle_speedtest_http(mut stream: TcpStream, bridge: LinkLiveBridge) -> Result<(), String> {
    let mut header_buf = vec![0u8; 4096];
    let n = stream.read(&mut header_buf).await.map_err(|e| e.to_string())?;
    if n == 0 {
        return Ok(());
    }
    let req_str = String::from_utf8_lossy(&header_buf[..n]);
    let first_line = req_str.lines().next().unwrap_or("");
    let mut parts = first_line.split_whitespace();
    let method = parts.next().unwrap_or("GET");
    let path = parts.next().unwrap_or("/");

    if method == "GET" && path == "/ping" {
        let resp = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nCache-Control: no-store\r\nConnection: close\r\n\r\nOK";
        let _ = stream.write_all(resp.as_bytes()).await;
    } else if method == "GET" && path.starts_with("/download") {
        let total = 4 * 1024 * 1024usize;
        let hdr = format!(
            "HTTP/1.1 200 OK\r\nContent-Type: application/octet-stream\r\nContent-Length: {}\r\nCache-Control: no-store\r\nConnection: close\r\n\r\n",
            total
        );
        let _ = stream.write_all(hdr.as_bytes()).await;
        let chunk = vec![0x5Au8; 65536];
        let mut sent = 0usize;
        while sent < total {
            let step = (total - sent).min(chunk.len());
            if stream.write_all(&chunk[..step]).await.is_err() {
                break;
            }
            sent += step;
        }
    } else if method == "POST" && path.starts_with("/report") {
        // Parse query params: /report?rtt=3.2&down=120.5&up=85.1
        if let Some(q) = path.split_once('?').map(|(_, q)| q) {
            let mut rtt = None;
            let mut down = None;
            let mut up = None;
            for pair in q.split('&') {
                if let Some((k, v)) = pair.split_once('=') {
                    match k {
                        "rtt" => rtt = v.parse::<f32>().ok(),
                        "down" => down = v.parse::<f32>().ok(),
                        "up" => up = v.parse::<f32>().ok(),
                        _ => {}
                    }
                }
            }
            if let Ok(mut t) = bridge.telemetry.lock() {
                if let Some(v) = rtt { t.tunnel_rtt_ms = Some(v); }
                if let Some(v) = down { t.tunnel_down_mbps = Some(v); }
                if let Some(v) = up { t.tunnel_up_mbps = Some(v); }
            }
        }
        let resp = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK";
        let _ = stream.write_all(resp.as_bytes()).await;
    } else if method == "POST" && path.starts_with("/upload") {
        // Parse Content-Length and read exact remaining body bytes (avoid hanging until EOF on HTTP/1.1)
        let header_end = header_buf[..n]
            .windows(4)
            .position(|w| w == b"\r\n\r\n")
            .map(|pos| pos + 4)
            .unwrap_or(n);
        let header_text = String::from_utf8_lossy(&header_buf[..header_end]);
        let content_length: usize = header_text
            .lines()
            .find_map(|line| {
                let (k, v) = line.split_once(':')?;
                if k.trim().eq_ignore_ascii_case("content-length") {
                    v.trim().parse::<usize>().ok()
                } else {
                    None
                }
            })
            .unwrap_or(0);
        let already_read = n.saturating_sub(header_end);
        let mut remaining = content_length.saturating_sub(already_read);
        let mut tmp = vec![0u8; 32768];
        let _ = tokio::time::timeout(Duration::from_secs(10), async {
            while remaining > 0 {
                let to_read = remaining.min(tmp.len());
                match stream.read(&mut tmp[..to_read]).await {
                    Ok(0) | Err(_) => break,
                    Ok(read) => remaining -= read,
                }
            }
        })
        .await;
        let resp = "HTTP/1.1 200 OK\r\nContent-Length: 2\r\nConnection: close\r\n\r\nOK";
        let _ = stream.write_all(resp.as_bytes()).await;
    } else {
        let html = r#"<!doctype html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>NOVORA SpeedTest</title><style>body{font-family:sans-serif;background:#0d152b;color:#f5f7f9;padding:24px;text-align:center}button{background:#2443e6;color:#fff;border:0;border-radius:12px;padding:14px 24px;font-size:16px;font-weight:bold}</style></head><body><h2>NOVORA LinkEngine SpeedTest</h2><p id="s">Listo para medir túnel PC ↔ Android</p><button onclick="run()">INICIAR PRUEBA</button><script>async function run(){const s=document.getElementById('s');s.textContent='Midiendo RTT...';let t0=performance.now();await fetch('/ping');let rtt=performance.now()-t0;s.textContent='Midiendo bajada...';t0=performance.now();let d=await (await fetch('/download')).arrayBuffer();let down=(d.byteLength*8)/((performance.now()-t0)*1000);s.textContent='Midiendo subida...';let buf=new Uint8Array(2*1024*1024);t0=performance.now();await fetch('/upload',{method:'POST',body:buf});let up=(buf.byteLength*8)/((performance.now()-t0)*1000);await fetch('/report?rtt='+rtt.toFixed(1)+'&down='+down.toFixed(1)+'&up='+up.toFixed(1),{method:'POST'});s.textContent='RTT '+rtt.toFixed(1)+' ms · ↓ '+down.toFixed(1)+' Mbps · ↑ '+up.toFixed(1)+' Mbps';}</script></body></html>"#;
        let hdr = format!(
            "HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {}\r\nConnection: close\r\n\r\n{}",
            html.len(),
            html
        );
        let _ = stream.write_all(hdr.as_bytes()).await;
    }
    Ok(())
}

#[derive(Debug, Clone)]
pub struct InternetProbeResult {
    pub reachable: bool,
    pub rtt_ms: f32,
    #[allow(dead_code)]
    pub endpoint: String,
    pub message: String,
}

/// Performs a real multi-sample non-blocking TCP connect latency test from the PC.
pub async fn probe_pc_internet() -> InternetProbeResult {
    let targets = ["1.1.1.1:443", "8.8.8.8:443", "9.9.9.9:443"];
    for target in targets {
        let mut samples = Vec::new();
        for _ in 0..3 {
            let start = Instant::now();
            if let Ok(Ok(_)) = tokio::time::timeout(Duration::from_secs(3), TcpStream::connect(target)).await {
                samples.push(start.elapsed().as_secs_f32() * 1000.0);
            }
        }
        if !samples.is_empty() {
            let avg = samples.iter().sum::<f32>() / samples.len() as f32;
            return InternetProbeResult {
                reachable: true,
                rtt_ms: avg,
                endpoint: target.to_string(),
                message: format!("Internet OK ({}) · {:.1} ms promedio ({} muestras)", target, avg, samples.len()),
            };
        }
    }
    InternetProbeResult {
        reachable: false,
        rtt_ms: 0.0,
        endpoint: "none".to_string(),
        message: "Sin salida a Internet desde esta PC (o bloqueada por firewall).".to_string(),
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_real_le_metric_stdout_line() {
        let parsed = parse_le_metric_line("LE_METRIC tx=1048576 rx=2097152 txp=820 rxp=1540").unwrap();
        assert_eq!(parsed, (1_048_576, 2_097_152, 820, 1540));
        assert!(parse_le_metric_line("LE_READY port=27184").is_none());
    }

    #[test]
    fn formats_v2_data_auth_frame_matching_relay() {
        let tok = "a".repeat(64);
        assert!(is_valid_hex_token(&tok));
        assert_eq!(create_data_auth_payload(&tok), format!("NOVORA-LINK|2|DATA|{}", tok));
    }

    #[test]
    fn resolves_built_link_relay_binary() {
        let bin = find_relay_binary();
        assert!(bin.is_some(), "Se esperaba localizar novora-linkengine-relay");
    }
}
