use crate::link_engine::{self, LinkLiveBridge};
use crate::platform::{config_dir, detect_lan_ipv4s, hostname, is_private_ipv4, route_ipv4_for};
use crate::vision_engine::{self, parse_bitrate_bps, VisionLiveBridge};
use rand::Rng;
use rustls::pki_types::{CertificateDer, PrivateKeyDer, PrivatePkcs8KeyDer};
use serde::{Deserialize, Serialize};
use sha2::{Digest, Sha256};
use std::fs;
use std::net::{IpAddr, Ipv4Addr, SocketAddr};
use std::sync::Arc;
use std::time::{Duration, SystemTime, UNIX_EPOCH};
use tokio::io::{AsyncReadExt, AsyncWriteExt};
use tokio::net::{TcpListener, UdpSocket};
use tokio::sync::{watch, Mutex};
use tokio_rustls::TlsAcceptor;

pub const PROTOCOL_VERSION: i32 = 1;
pub const CONTROL_LAN_PORT: u16 = 27215;
pub const CONTROL_USB_PORT: u16 = 27214;
pub const DISCOVERY_PORT: u16 = 27216;
pub const MAX_FRAME_LEN: usize = 65536;
pub const DISCOVERY_NAME: &str = "NOVORA-CONTROL-DISCOVER/2";

#[derive(Debug, Clone)]
pub struct ControlPushState {
    pub revision: i64,
    pub video_requested: bool,
    pub video_request_id: i64,
    pub bitrate: String,
    pub profile: String,
    pub max_size: i32,
    pub fps: i32,
    pub audio_enabled: bool,
    pub hw_preference: String,
    pub usb_serial: Option<String>,
}

impl Default for ControlPushState {
    fn default() -> Self {
        Self {
            revision: 1,
            video_requested: false,
            video_request_id: 0,
            bitrate: "12M".to_string(),
            profile: "Automatic".to_string(),
            max_size: 1080,
            fps: 60,
            audio_enabled: true,
            hw_preference: "Automático".to_string(),
            usb_serial: None,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ControlOption {
    pub value: String,
    pub label: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ControlInvitation {
    pub version: i32,
    pub host: String,
    pub port: u16,
    pub fingerprint: String,
    pub secret: String,
    pub expires_unix: i64,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TunnelBootstrap {
    pub invitation: ControlInvitation,
    pub transport: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct LanPeer {
    pub name: String,
    pub host: String,
    pub port: u16,
    pub fingerprint: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct DiscoveryPacket {
    pub protocol: String,
    pub nonce: String,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub code: Option<String>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub peer: Option<LanPeer>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ControlRequest {
    pub version: i32,
    pub id: i64,
    pub action: String,
    #[serde(default)]
    pub value: Option<String>,
    #[serde(default)]
    pub revision: i64,
    #[serde(default)]
    pub code: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ControlEngines {
    pub video_can_start: bool,
    pub video_can_stop: bool,
    pub link_can_start: bool,
    pub link_can_stop: bool,
    pub link_running: bool,
    pub link_state: String,
    pub link_message: String,
    pub device_name: String,
    pub video_state: String,
    pub video_message: String,
    pub ex_in_state: String,
    pub ex_in_message: String,
    pub video_authorization_requested: bool,
    pub video_authorization_request_id: i64,
    pub video_transport: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ControlVideoSettings {
    pub resolution: String,
    pub fps: String,
    pub resolutions: Vec<ControlOption>,
    pub frame_rates: Vec<ControlOption>,
    pub monitor: String,
    pub can_apply_together: bool,
    pub presentation_mode: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ControlSnapshot {
    pub revision: i64,
    pub pc_name: String,
    pub pc_version: String,
    pub bitrate: String,
    pub profile: String,
    pub audio_output: String,
    pub active_audio_output: String,
    pub video_running: bool,
    pub bitrates: Vec<ControlOption>,
    pub profiles: Vec<ControlOption>,
    pub audio_outputs: Vec<ControlOption>,
    pub engines: ControlEngines,
    pub video_settings: ControlVideoSettings,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TrustedPc {
    pub pc_name: String,
    pub host: String,
    pub port: u16,
    pub fingerprint: String,
    pub device_id: String,
    pub token: String,
    pub transport: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ControlReply {
    pub version: i32,
    pub id: i64,
    pub success: bool,
    pub message: String,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub snapshot: Option<ControlSnapshot>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub trusted_pc: Option<TrustedPc>,
    #[serde(skip_serializing_if = "Option::is_none")]
    pub value: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
struct PersistedIdentity {
    cert_der_hex: String,
    key_der_hex: String,
    trusted_devices: Vec<TrustedDeviceEntry>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct TrustedDeviceEntry {
    pub device_id: String,
    pub name: String,
    pub token_hash: String,
}

#[derive(Clone)]
pub struct ControlIdentity {
    pub cert_der: Vec<u8>,
    pub key_der: Vec<u8>,
    pub fingerprint: String,
    pub trusted: Arc<Mutex<Vec<TrustedDeviceEntry>>>,
}

impl ControlIdentity {
    pub fn load_or_create() -> Result<Self, String> {
        let dir = config_dir();
        let _ = fs::create_dir_all(&dir);
        let path = dir.join("universal-trust.json");

        if path.exists() {
            if let Ok(raw) = fs::read_to_string(&path) {
                if let Ok(saved) = serde_json::from_str::<PersistedIdentity>(&raw) {
                    if let (Ok(cert_der), Ok(key_der)) = (
                        hex::decode(&saved.cert_der_hex),
                        hex::decode(&saved.key_der_hex),
                    ) {
                        let fingerprint = sha256_upper_hex(&cert_der);
                        return Ok(Self {
                            cert_der,
                            key_der,
                            fingerprint,
                            trusted: Arc::new(Mutex::new(saved.trusted_devices)),
                        });
                    }
                }
            }
        }

        let certified = rcgen::generate_simple_self_signed(vec![
            "NOVORA".to_string(),
            "localhost".to_string(),
        ])
        .map_err(|e| format!("Error generando certificado TLS: {}", e))?;

        let cert_der = certified.cert.der().to_vec();
        let key_der = certified.key_pair.serialize_der();
        let fingerprint = sha256_upper_hex(&cert_der);

        let persisted = PersistedIdentity {
            cert_der_hex: hex::encode(&cert_der),
            key_der_hex: hex::encode(&key_der),
            trusted_devices: Vec::new(),
        };
        if let Ok(json) = serde_json::to_string_pretty(&persisted) {
            let _ = fs::write(&path, json);
        }

        Ok(Self {
            cert_der,
            key_der,
            fingerprint,
            trusted: Arc::new(Mutex::new(Vec::new())),
        })
    }

    pub fn build_tls_acceptor(&self) -> Result<TlsAcceptor, String> {
        let certs = vec![CertificateDer::from(self.cert_der.clone())];
        let key = PrivateKeyDer::Pkcs8(PrivatePkcs8KeyDer::from(self.key_der.clone()));
        #[allow(deprecated)]
        let provider = Arc::new(rustls::crypto::ring::default_provider());
        let cfg = rustls::ServerConfig::builder_with_provider(provider)
            .with_safe_default_protocol_versions()
            .map_err(|e| format!("Error versiones TLS: {}", e))?
            .with_no_client_auth()
            .with_single_cert(certs, key)
            .map_err(|e| format!("Error configurando TLS: {}", e))?;
        Ok(TlsAcceptor::from(Arc::new(cfg)))
    }

    pub async fn enroll_device(&self, name: &str) -> (String, String) {
        let (device_id, token) = {
            let mut rng = rand::thread_rng();
            let id_bytes: [u8; 16] = rng.gen();
            let tok_bytes: [u8; 32] = rng.gen();
            (hex::encode(id_bytes), hex::encode_upper(tok_bytes))
        };
        let entry = TrustedDeviceEntry {
            device_id: device_id.clone(),
            name: name.trim().to_string(),
            token_hash: sha256_upper_hex(token.as_bytes()),
        };
        let mut list = self.trusted.lock().await;
        list.push(entry);
        self.save_trusted(&list);
        (device_id, token)
    }

    pub async fn authenticate(&self, device_id: &str, token: &str) -> bool {
        let hash = sha256_upper_hex(token.as_bytes());
        let list = self.trusted.lock().await;
        list.iter()
            .any(|e| e.device_id == device_id && e.token_hash == hash)
    }

    pub async fn revoke_all_trusted(&self) -> usize {
        let mut list = self.trusted.lock().await;
        let count = list.len();
        list.clear();
        self.save_trusted(&list);
        count
    }

    pub fn trusted_count_blocking(&self) -> usize {
        self.trusted.try_lock().map(|l| l.len()).unwrap_or(0)
    }

    fn save_trusted(&self, entries: &[TrustedDeviceEntry]) {
        let path = config_dir().join("universal-trust.json");
        let persisted = PersistedIdentity {
            cert_der_hex: hex::encode(&self.cert_der),
            key_der_hex: hex::encode(&self.key_der),
            trusted_devices: entries.to_vec(),
        };
        if let Ok(json) = serde_json::to_string_pretty(&persisted) {
            let _ = fs::write(path, json);
        }
    }
}

pub fn sha256_upper_hex(data: &[u8]) -> String {
    let mut hasher = Sha256::new();
    hasher.update(data);
    hex::encode_upper(hasher.finalize())
}

pub fn generate_pairing_code() -> String {
    let mut rng = rand::thread_rng();
    format!("{:06}", rng.gen_range(100_000..=999_999))
}

pub fn generate_secret_hex() -> String {
    let mut rng = rand::thread_rng();
    let bytes: [u8; 32] = rng.gen();
    hex::encode_upper(bytes)
}

pub fn unix_now() -> i64 {
    SystemTime::now()
        .duration_since(UNIX_EPOCH)
        .unwrap_or_default()
        .as_secs() as i64
}

#[derive(Debug, Clone)]
pub struct ControlServerStatus {
    pub running: bool,
    pub transport: String,
    pub bind_ip: String,
    pub port: u16,
    pub pairing_code: String,
    pub pairing_expires_unix: i64,
    pub fingerprint: String,
    pub connected_peer: Option<String>,
    pub last_message: String,
}

impl Default for ControlServerStatus {
    fn default() -> Self {
        let ip = detect_lan_ipv4s()
            .first()
            .copied()
            .unwrap_or(Ipv4Addr::LOCALHOST);
        Self {
            running: false,
            transport: "LAN".to_string(),
            bind_ip: ip.to_string(),
            port: CONTROL_LAN_PORT,
            pairing_code: "------".to_string(),
            pairing_expires_unix: 0,
            fingerprint: String::new(),
            connected_peer: None,
            last_message: "Control LAN en espera.".to_string(),
        }
    }
}

pub async fn read_frame<R: AsyncReadExt + Unpin, T: for<'de> Deserialize<'de>>(
    reader: &mut R,
) -> Result<T, String> {
    let mut hdr = [0u8; 4];
    reader
        .read_exact(&mut hdr)
        .await
        .map_err(|e| format!("Error leyendo cabecera: {}", e))?;
    let len = u32::from_be_bytes(hdr) as usize;
    if len == 0 || len > MAX_FRAME_LEN {
        return Err(format!("Tamaño de mensaje inválido: {}", len));
    }
    let mut buf = vec![0u8; len];
    reader
        .read_exact(&mut buf)
        .await
        .map_err(|e| format!("Error leyendo cuerpo: {}", e))?;
    serde_json::from_slice(&buf).map_err(|e| format!("JSON de control inválido: {}", e))
}

pub async fn write_frame<W: AsyncWriteExt + Unpin, T: Serialize>(
    writer: &mut W,
    value: &T,
) -> Result<(), String> {
    let payload = serde_json::to_vec(value).map_err(|e| e.to_string())?;
    if payload.len() > MAX_FRAME_LEN {
        return Err("Mensaje demasiado grande.".to_string());
    }
    let len = (payload.len() as u32).to_be_bytes();
    writer
        .write_all(&len)
        .await
        .map_err(|e| format!("Error escribiendo longitud: {}", e))?;
    writer
        .write_all(&payload)
        .await
        .map_err(|e| format!("Error escribiendo carga: {}", e))?;
    writer.flush().await.map_err(|e| e.to_string())
}

pub fn make_snapshot(
    device_name: &str,
    transport: &str,
    push: &ControlPushState,
    vision_running: bool,
    link_bridge: &LinkLiveBridge,
) -> ControlSnapshot {
    let link_snap = link_bridge.snapshot();
    let link_running = link_bridge.is_started();
    ControlSnapshot {
        revision: push.revision,
        pc_name: hostname(),
        pc_version: "1.4.13".to_string(),
        bitrate: push.bitrate.clone(),
        profile: push.profile.clone(),
        audio_output: if push.audio_enabled { "PC" } else { "Mute" }.to_string(),
        active_audio_output: if push.audio_enabled { "PC" } else { "Mute" }.to_string(),
        video_running: vision_running,
        bitrates: vec![
            ControlOption { value: "4M".into(), label: "4 Mb/s".into() },
            ControlOption { value: "8M".into(), label: "8 Mb/s".into() },
            ControlOption { value: "12M".into(), label: "12 Mb/s".into() },
            ControlOption { value: "20M".into(), label: "20 Mb/s".into() },
        ],
        profiles: vec![
            ControlOption { value: "Automatic".into(), label: "Automático".into() },
            ControlOption { value: "Competitive".into(), label: "Competitivo".into() },
            ControlOption { value: "Balanced".into(), label: "Balanceado".into() },
            ControlOption { value: "Quality".into(), label: "Calidad".into() },
            ControlOption { value: "Smooth".into(), label: "Fluidez".into() },
            ControlOption { value: "Software".into(), label: "Software".into() },
        ],
        audio_outputs: vec![
            ControlOption { value: "PC".into(), label: "Audio en PC".into() },
            ControlOption { value: "Phone".into(), label: "Audio en Teléfono".into() },
            ControlOption { value: "Mute".into(), label: "Silenciado".into() },
        ],
        engines: ControlEngines {
            video_can_start: !vision_running,
            video_can_stop: vision_running,
            link_can_start: !link_running,
            link_can_stop: link_running,
            link_running,
            link_state: if link_running { link_snap.state_label } else { "Ready".to_string() },
            link_message: if link_running {
                link_snap.status_message
            } else {
                format!("NOVORA-LINK listo ({}).", transport)
            },
            device_name: device_name.to_string(),
            video_state: if vision_running { "Running" } else { "Ready" }.to_string(),
            video_message: if vision_running {
                "VisionEngine activo.".to_string()
            } else {
                "VisionEngine listo.".to_string()
            },
            ex_in_state: "Ready".to_string(),
            ex_in_message: "ExInEngine listo.".to_string(),
            video_authorization_requested: push.video_requested,
            video_authorization_request_id: push.video_request_id,
            video_transport: transport.to_string(),
        },
        video_settings: ControlVideoSettings {
            resolution: push.max_size.to_string(),
            fps: push.fps.to_string(),
            resolutions: vec![480, 720, 960, 1080, 1280, 1440, 1600, 1920, 2160]
                .into_iter()
                .map(|r| ControlOption { value: r.to_string(), label: format!("{} px", r) })
                .collect(),
            frame_rates: vec![15, 24, 30, 45, 60]
                .into_iter()
                .map(|f| ControlOption { value: f.to_string(), label: format!("{} FPS", f) })
                .collect(),
            monitor: "0".to_string(),
            can_apply_together: true,
            presentation_mode: "Window".to_string(),
        },
    }
}

/// Spawns UDP LAN discovery (port 27216) + persistent TCP/TLS Control server (port 27215 or 27214)
/// wired directly to the real `VisionLiveBridge` for `startVideo`/`startAppVideo`/`startVideoLan`/`stopVideo`.
#[allow(clippy::too_many_arguments)]
pub async fn run_control_host(
    identity: ControlIdentity,
    bind_ip: Ipv4Addr,
    port: u16,
    transport: String,
    pairing_code: Arc<Mutex<(String, String, i64)>>,
    push_rx: watch::Receiver<ControlPushState>,
    vision_bridge: VisionLiveBridge,
    link_bridge: LinkLiveBridge,
    mut shutdown_rx: watch::Receiver<bool>,
    on_event: Arc<dyn Fn(String, Option<String>) + Send + Sync>,
) -> Result<(), String> {
    let listen_ip = if transport == "LAN" {
        Ipv4Addr::UNSPECIFIED
    } else {
        bind_ip
    };
    let acceptor = identity.build_tls_acceptor()?;
    let listener = TcpListener::bind(SocketAddr::new(IpAddr::V4(listen_ip), port))
        .await
        .map_err(|e| format!("No se pudo abrir {}:{}: {}", listen_ip, port, e))?;

    on_event(
        format!("Servidor de control {} escuchando en {}:{}", transport, bind_ip, port),
        None,
    );

    let discovery_handle = if transport == "LAN" {
        let mut disc_rx = shutdown_rx.clone();
        let fp = identity.fingerprint.clone();
        let pc_name = hostname();
        let fallback_ip = bind_ip;
        Some(tokio::spawn(async move {
            let Ok(udp) = UdpSocket::bind(("0.0.0.0", DISCOVERY_PORT)).await else {
                return;
            };
            let _ = udp.set_broadcast(true);
            let mut buf = [0u8; 1024];
            loop {
                tokio::select! {
                    _ = disc_rx.changed() => {
                        if *disc_rx.borrow() { break; }
                    }
                    recv = udp.recv_from(&mut buf) => {
                        if let Ok((n, src)) = recv {
                            if let IpAddr::V4(v4) = src.ip() {
                                if !is_private_ipv4(v4) { continue; }
                            }
                            if let Ok(query) = serde_json::from_slice::<DiscoveryPacket>(&buf[..n]) {
                                if query.protocol == DISCOVERY_NAME && query.nonce.len() == 32 && query.peer.is_none() {
                                    // Announce exact local interface IP that routes back to the phone!
                                    let announce_ip = route_ipv4_for(src).unwrap_or(fallback_ip);
                                    let reply = DiscoveryPacket {
                                        protocol: DISCOVERY_NAME.to_string(),
                                        nonce: query.nonce,
                                        code: None,
                                        peer: Some(LanPeer {
                                            name: pc_name.clone(),
                                            host: announce_ip.to_string(),
                                            port,
                                            fingerprint: fp.clone(),
                                        }),
                                    };
                                    if let Ok(payload) = serde_json::to_vec(&reply) {
                                        let _ = udp.send_to(&payload, src).await;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }))
    } else {
        None
    };

    loop {
        tokio::select! {
            _ = shutdown_rx.changed() => {
                if *shutdown_rx.borrow() {
                    break;
                }
            }
            accepted = listener.accept() => {
                let Ok((stream, remote)) = accepted else { continue };
                let _ = stream.set_nodelay(true);
                // Detect exact local IP this Android peer connected to (critical on multi-NIC PCs!)
                let conn_local_ip = match stream.local_addr().map(|a| a.ip()) {
                    Ok(IpAddr::V4(v4)) if !v4.is_unspecified() => v4,
                    _ => bind_ip,
                };
                let acceptor = acceptor.clone();
                let identity = identity.clone();
                let pairing = pairing_code.clone();
                let transport_clone = transport.clone();
                let bridge_clone = vision_bridge.clone();
                let link_clone = link_bridge.clone();
                let mut push_sub = push_rx.clone();
                let mut shut_sub = shutdown_rx.clone();
                let on_event = on_event.clone();

                tokio::spawn(async move {
                    let tls_res = tokio::time::timeout(
                        Duration::from_secs(5),
                        acceptor.accept(stream),
                    ).await;
                    let Ok(Ok(mut tls)) = tls_res else { return };

                    let Ok(hello) = read_frame::<_, ControlRequest>(&mut tls).await else { return };
                    let (authorized, dev_name) = match hello.action.as_str() {
                        "pair" | "pair.lan" => {
                            let (expected_code, expected_secret, expires) = pairing.lock().await.clone();
                            let provided = hello.code.clone().unwrap_or_default();
                            let ok = !provided.is_empty()
                                && (provided == expected_code || provided.eq_ignore_ascii_case(&expected_secret))
                                && unix_now() <= expires;
                            if ok {
                                let name = hello.value.unwrap_or_else(|| format!("Android {}", remote.ip()));
                                on_event(
                                    format!("LINK Control conectado por {}: {}", transport_clone, name),
                                    Some(name.clone()),
                                );
                                (true, name)
                            } else {
                                (false, String::new())
                            }
                        }
                        "resume" => {
                            let dev_id = hello.value.clone().unwrap_or_default();
                            let tok = hello.code.clone().unwrap_or_default();
                            if identity.authenticate(&dev_id, &tok).await {
                                let name = format!("LINK Control ({})", remote.ip());
                                on_event(format!("Sesión reanudada desde {}", name), Some(name.clone()));
                                (true, name)
                            } else {
                                (false, String::new())
                            }
                        }
                        "auth" => {
                            let raw_val = hello.value.unwrap_or_default();
                            let mut parts = raw_val.splitn(2, ':');
                            let dev_id = parts.next().unwrap_or("");
                            let tok = parts.next().unwrap_or("");
                            if identity.authenticate(dev_id, tok).await {
                                let name = format!("LINK Control ({})", remote.ip());
                                on_event(format!("Sesión autorizada desde {}", name), Some(name.clone()));
                                (true, name)
                            } else {
                                (false, String::new())
                            }
                        }
                        _ => (false, String::new()),
                    };

                    if !authorized {
                        let _ = write_frame(
                            &mut tls,
                            &ControlReply {
                                version: PROTOCOL_VERSION,
                                id: hello.id,
                                success: false,
                                message: "Código o credenciales de enlace no válidas.".to_string(),
                                snapshot: None,
                                trusted_pc: None,
                                value: None,
                            },
                        )
                        .await;
                        return;
                    }

                    // Send initial authorized snapshot (TrustedPc is null on pair/pair.lan; sent on trust.enroll!)
                    let init_push = push_sub.borrow().clone();
                    let _ = write_frame(
                        &mut tls,
                        &ControlReply {
                            version: PROTOCOL_VERSION,
                            id: hello.id,
                            success: true,
                            message: format!("Conectado a NOVORA-LINK por {}.", transport_clone),
                            snapshot: Some(make_snapshot(
                                &dev_name,
                                &transport_clone,
                                &init_push,
                                bridge_clone.is_active(),
                                &link_clone,
                            )),
                            trusted_pc: None,
                            value: None,
                        },
                    )
                    .await;

                    // Persistent bidirectional session loop
                    loop {
                        tokio::select! {
                            _ = shut_sub.changed() => break,
                            changed = push_sub.changed() => {
                                if changed.is_err() { break; }
                                let st = push_sub.borrow().clone();
                                let push_msg = ControlReply {
                                    version: PROTOCOL_VERSION,
                                    id: 0,
                                    success: true,
                                    message: "Estado actualizado.".to_string(),
                                    snapshot: Some(make_snapshot(
                                        &dev_name,
                                        &transport_clone,
                                        &st,
                                        bridge_clone.is_active(),
                                        &link_clone,
                                    )),
                                    trusted_pc: None,
                                    value: None,
                                };
                                if write_frame(&mut tls, &push_msg).await.is_err() {
                                    break;
                                }
                            }
                            req_res = read_frame::<_, ControlRequest>(&mut tls) => {
                                let Ok(req) = req_res else { break };
                                let st = push_sub.borrow().clone();
                                let reply = handle_authorized_request(
                                    req,
                                    &dev_name,
                                    &transport_clone,
                                    conn_local_ip,
                                    port,
                                    &identity,
                                    &st,
                                    &bridge_clone,
                                    &link_clone,
                                    &on_event,
                                )
                                .await;
                                if write_frame(&mut tls, &reply).await.is_err() {
                                    break;
                                }
                            }
                        }
                    }
                });
            }
        }
    }

    if let Some(h) = discovery_handle {
        h.abort();
    }
    Ok(())
}

#[allow(clippy::too_many_arguments)]
async fn handle_authorized_request(
    req: ControlRequest,
    dev_name: &str,
    transport: &str,
    bind_ip: Ipv4Addr,
    port: u16,
    identity: &ControlIdentity,
    st: &ControlPushState,
    bridge: &VisionLiveBridge,
    link_bridge: &LinkLiveBridge,
    on_event: &Arc<dyn Fn(String, Option<String>) + Send + Sync>,
) -> ControlReply {
    match req.action.as_str() {
        "get" | "snapshot" => ControlReply {
            version: PROTOCOL_VERSION,
            id: req.id,
            success: true,
            message: "Estado actual.".to_string(),
            snapshot: Some(make_snapshot(dev_name, transport, st, bridge.is_active(), link_bridge)),
            trusted_pc: None,
            value: None,
        },
        "trust.enroll" => {
            let name = req.value.unwrap_or_else(|| dev_name.to_string());
            let (dev_id, token) = identity.enroll_device(&name).await;
            ControlReply {
                version: PROTOCOL_VERSION,
                id: req.id,
                success: true,
                message: "Dispositivo registrado.".to_string(),
                snapshot: Some(make_snapshot(dev_name, transport, st, bridge.is_active(), link_bridge)),
                trusted_pc: Some(TrustedPc {
                    pc_name: hostname(),
                    host: bind_ip.to_string(),
                    port,
                    fingerprint: identity.fingerprint.clone(),
                    device_id: dev_id,
                    token,
                    transport: transport.to_string(),
                }),
                value: None,
            }
        }
        "startLink" => {
            let ev_cb = on_event.clone();
            let status_cb: Arc<dyn Fn(String) + Send + Sync> = Arc::new(move |msg| {
                ev_cb(msg, None);
            });
            match link_engine::start_real_link_session(
                link_bridge.clone(),
                identity.clone(),
                bind_ip,
                transport.to_string(),
                st.usb_serial.clone(),
                status_cb,
            )
            .await
            {
                Ok(offer_json) => ControlReply {
                    version: PROTOCOL_VERSION,
                    id: req.id,
                    success: true,
                    message: if transport == "LAN" {
                        "LinkEngine LAN preparado. Android abrirá el canal DATA TLS autenticado.".to_string()
                    } else {
                        "LinkEngine USB preparado. Esperando túnel DATA en tcp:27184.".to_string()
                    },
                    snapshot: Some(make_snapshot(dev_name, transport, st, bridge.is_active(), link_bridge)),
                    trusted_pc: None,
                    value: Some(offer_json),
                },
                Err(err) => ControlReply {
                    version: PROTOCOL_VERSION,
                    id: req.id,
                    success: false,
                    message: format!("No se pudo iniciar LinkEngine por {}: {}", transport, err),
                    snapshot: Some(make_snapshot(dev_name, transport, st, bridge.is_active(), link_bridge)),
                    trusted_pc: None,
                    value: None,
                },
            }
        }
        "stopLink" => {
            link_bridge.stop();
            on_event("LinkEngine detenido desde LINK Control.".to_string(), None);
            ControlReply {
                version: PROTOCOL_VERSION,
                id: req.id,
                success: true,
                message: "LinkEngine detenido.".to_string(),
                snapshot: Some(make_snapshot(dev_name, transport, st, bridge.is_active(), link_bridge)),
                trusted_pc: None,
                value: None,
            }
        }
        "link.speedtest" => {
            if !link_bridge.is_started() {
                return ControlReply {
                    version: PROTOCOL_VERSION,
                    id: req.id,
                    success: false,
                    message: "Inicia LinkEngine antes de medir el túnel.".to_string(),
                    snapshot: Some(make_snapshot(dev_name, transport, st, bridge.is_active(), link_bridge)),
                    trusted_pc: None,
                    value: None,
                };
            }
            let usb_ser = if transport == "USB" { st.usb_serial.clone() } else { None };
            match link_engine::start_tunnel_speedtest(link_bridge.clone(), bind_ip, usb_ser).await {
                Ok(url) => {
                    on_event(format!("SpeedTest de túnel listo en {}", url), None);
                    ControlReply {
                        version: PROTOCOL_VERSION,
                        id: req.id,
                        success: true,
                        message: "Abre la prueba del túnel en Android.".to_string(),
                        snapshot: Some(make_snapshot(dev_name, transport, st, bridge.is_active(), link_bridge)),
                        trusted_pc: None,
                        value: Some(url),
                    }
                }
                Err(err) => ControlReply {
                    version: PROTOCOL_VERSION,
                    id: req.id,
                    success: false,
                    message: format!("No se pudo preparar SpeedTest: {}", err),
                    snapshot: Some(make_snapshot(dev_name, transport, st, bridge.is_active(), link_bridge)),
                    trusted_pc: None,
                    value: None,
                },
            }
        }
        "startVideo" | "startAppVideo" | "startVideoLan" => {
            let lan_req = req.action == "startVideoLan" || transport == "LAN";
            let audio_enabled = st.audio_enabled && req.value.as_deref() != Some("video-only");
            let ev_cb = on_event.clone();
            let status_cb: Arc<dyn Fn(String) + Send + Sync> = Arc::new(move |msg| {
                ev_cb(msg, None);
            });
            let result = if lan_req {
                vision_engine::start_real_lan_vision_session(
                    bridge.clone(),
                    identity.clone(),
                    bind_ip,
                    parse_bitrate_bps(&st.bitrate),
                    st.max_size,
                    st.fps,
                    audio_enabled,
                    st.hw_preference.clone(),
                    status_cb,
                )
                .await
            } else {
                match st.usb_serial.clone() {
                    Some(serial) => {
                        vision_engine::start_real_usb_vision_session(
                            bridge.clone(),
                            serial,
                            parse_bitrate_bps(&st.bitrate),
                            st.max_size,
                            st.fps,
                            audio_enabled,
                            st.hw_preference.clone(),
                            status_cb,
                        )
                        .await
                    }
                    None => Err("No se encontró serial ADB activo para VisionEngine USB.".to_string()),
                }
            };
            match result {
                Ok(prepared) => {
                    on_event(
                        format!(
                            "Oferta VisionEngine ({}) enviada a {} (Video:{} Control:{})",
                            transport, dev_name, prepared.video_port, prepared.control_port
                        ),
                        None,
                    );
                    ControlReply {
                        version: PROTOCOL_VERSION,
                        id: req.id,
                        success: true,
                        message: "VisionEngine listo; esperando flujo de pantalla autorizado.".to_string(),
                        snapshot: Some(make_snapshot(dev_name, transport, st, true, link_bridge)),
                        trusted_pc: None,
                        value: Some(prepared.offer_json),
                    }
                }
                Err(err) => ControlReply {
                    version: PROTOCOL_VERSION,
                    id: req.id,
                    success: false,
                    message: format!("No se pudo iniciar VisionEngine: {}", err),
                    snapshot: Some(make_snapshot(dev_name, transport, st, false, link_bridge)),
                    trusted_pc: None,
                    value: None,
                },
            }
        }
        "stopVideo" | "restartVideo" => {
            bridge.stop();
            on_event("VisionEngine detenido desde LINK Control.".to_string(), None);
            ControlReply {
                version: PROTOCOL_VERSION,
                id: req.id,
                success: true,
                message: "VisionEngine detenido.".to_string(),
                snapshot: Some(make_snapshot(dev_name, transport, st, false, link_bridge)),
                trusted_pc: None,
                value: None,
            }
        }
        _ => ControlReply {
            version: PROTOCOL_VERSION,
            id: req.id,
            success: true,
            message: format!("Acción '{}' aplicada.", req.action),
            snapshot: Some(make_snapshot(dev_name, transport, st, bridge.is_active(), link_bridge)),
            trusted_pc: None,
            value: None,
        },
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn generates_6_digit_pairing_code() {
        let code = generate_pairing_code();
        assert_eq!(code.len(), 6);
        assert!(code.chars().all(|c| c.is_ascii_digit()));
    }

    #[tokio::test]
    async fn control_frame_roundtrip() {
        let req = ControlRequest {
            version: PROTOCOL_VERSION,
            id: 42,
            action: "snapshot".into(),
            value: None,
            revision: 1,
            code: None,
        };
        let mut buf = Vec::new();
        write_frame(&mut buf, &req).await.unwrap();
        let mut cursor = std::io::Cursor::new(buf);
        let decoded: ControlRequest = read_frame(&mut cursor).await.unwrap();
        assert_eq!(decoded.id, 42);
        assert_eq!(decoded.action, "snapshot");
    }
}
