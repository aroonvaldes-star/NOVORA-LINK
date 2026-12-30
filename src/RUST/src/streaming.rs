use crate::obs_ws::ObsWebSocketClient;
use crate::platform::{ffmpeg_binary, recordings_dir, tokio_command_no_window};
use crate::storage::{read_json, write_json_atomic};
use crate::vision::VideoCodec;
use crate::vision_engine::VisionLiveBridge;
use serde::{Deserialize, Serialize};
use std::collections::VecDeque;
use std::fs;
use std::path::PathBuf;
use std::process::Stdio;
use std::sync::atomic::{AtomicU64, Ordering};
use std::sync::{Arc, Mutex as StdMutex};
use std::time::{Duration, Instant};
use tokio::io::{AsyncBufReadExt, AsyncWriteExt, BufReader};
use tokio::sync::watch;

pub const STREAM_ENCODERS: &[&str] = &["auto", "libx264", "h264_nvenc", "h264_qsv", "h264_amf"];

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub enum StreamDestination {
    LocalRecord,
    RtmpDirect,
    ObsWebSocketV5,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
pub enum StreamInputSource {
    VisionEngine,
    DesktopCapture,
}

#[derive(Debug, Clone, Default)]
pub struct LiveStreamTelemetry {
    pub active: bool,
    pub mode_label: String,
    pub fps: f32,
    pub bitrate_kbps: f32,
    pub duration_secs: u64,
    pub timecode: String,
    pub dropped_frames: u64,
    pub speed: f32,
    pub health_label: String,
    pub status_note: String,
    pub output_path: Option<String>,
    pub obs_connected: bool,
    pub obs_version: String,
    pub last_error: Option<String>,
}

#[derive(Clone)]
pub struct StreamingBridge {
    pub telemetry: Arc<StdMutex<LiveStreamTelemetry>>,
    shutdown_tx: Arc<StdMutex<Option<watch::Sender<bool>>>>,
    session_gen: Arc<AtomicU64>,
}

impl StreamingBridge {
    pub fn new() -> Self {
        Self {
            telemetry: Arc::new(StdMutex::new(LiveStreamTelemetry {
                health_label: "En espera".to_string(),
                timecode: "00:00:00".to_string(),
                status_note: "Listo para grabar en MKV o emitir por RTMP / OBS WebSocket v5.".to_string(),
                ..Default::default()
            })),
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

    pub fn is_active(&self) -> bool {
        self.shutdown_tx.lock().map(|g| g.is_some()).unwrap_or(false)
    }

    pub fn stop(&self) {
        if let Ok(mut g) = self.shutdown_tx.lock() {
            if let Some(tx) = g.take() {
                let _ = tx.send(true);
            }
        }
    }

    pub fn snapshot(&self) -> LiveStreamTelemetry {
        self.telemetry.lock().map(|g| g.clone()).unwrap_or_default()
    }
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct RecordingHistoryEntry {
    pub path: String,
    pub mode: String,
    pub duration: String,
    pub timestamp: String,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct PersistedStreamConfig {
    pub destination: StreamDestination,
    pub source: StreamInputSource,
    pub rtmp_url: String,
    #[serde(default)]
    pub stream_key: String,
    pub obs_host: String,
    pub obs_port: u16,
    #[serde(default)]
    pub obs_password: String,
    pub obs_scene: String,
    pub output_folder: String,
    pub encoder: String,
    pub target_bitrate_kbps: u32,
    pub target_fps: u32,
    #[serde(default = "default_remember")]
    pub remember_credentials: bool,
    #[serde(default)]
    pub recent_recordings: Vec<RecordingHistoryEntry>,
}

fn default_remember() -> bool {
    true
}

impl Default for PersistedStreamConfig {
    fn default() -> Self {
        Self {
            destination: StreamDestination::LocalRecord,
            source: StreamInputSource::VisionEngine,
            rtmp_url: "rtmp://live.twitch.tv/app".to_string(),
            stream_key: String::new(),
            obs_host: "127.0.0.1".to_string(),
            obs_port: 4455,
            obs_password: String::new(),
            obs_scene: String::new(),
            output_folder: recordings_dir().to_string_lossy().to_string(),
            encoder: "auto".to_string(),
            target_bitrate_kbps: 6000,
            target_fps: 60,
            remember_credentials: true,
            recent_recordings: Vec::new(),
        }
    }
}

#[derive(Debug, Clone)]
pub struct StreamingState {
    pub destination: StreamDestination,
    pub source: StreamInputSource,
    pub live_active: bool,
    pub recording_active: bool,
    pub rtmp_url: String,
    pub stream_key: String,
    pub obs_host: String,
    pub obs_port: u16,
    pub obs_password: String,
    pub obs_scene: String,
    pub output_folder: String,
    pub encoder: String,
    pub target_bitrate_kbps: u32,
    pub target_fps: u32,
    pub fps: f32,
    pub bitrate_kbps: f32,
    pub dropped_frames: u64,
    pub speed: f32,
    pub timecode: String,
    pub health_label: String,
    pub fps_history: VecDeque<f32>,
    pub status_note: String,
    pub last_output_path: Option<String>,
    pub remember_credentials: bool,
    pub recent_recordings: Vec<RecordingHistoryEntry>,
    pub obs_verified: bool,
    pub obs_version: String,
    last_hist_push: Instant,
}

impl Default for StreamingState {
    fn default() -> Self {
        let cfg = load_stream_config();
        let mut hist = VecDeque::with_capacity(48);
        for _ in 0..24 {
            hist.push_back(0.0);
        }
        Self {
            destination: cfg.destination,
            source: cfg.source,
            live_active: false,
            recording_active: false,
            rtmp_url: cfg.rtmp_url,
            stream_key: cfg.stream_key,
            obs_host: cfg.obs_host,
            obs_port: cfg.obs_port,
            obs_password: cfg.obs_password,
            obs_scene: cfg.obs_scene,
            output_folder: cfg.output_folder,
            encoder: cfg.encoder,
            target_bitrate_kbps: cfg.target_bitrate_kbps,
            target_fps: cfg.target_fps,
            fps: 0.0,
            bitrate_kbps: 0.0,
            dropped_frames: 0,
            speed: 0.0,
            timecode: "00:00:00".to_string(),
            health_label: "En espera".to_string(),
            fps_history: hist,
            status_note: "Listo para grabar en MKV o emitir por RTMP / OBS WebSocket v5.".to_string(),
            last_output_path: cfg.recent_recordings.first().map(|r| r.path.clone()),
            remember_credentials: cfg.remember_credentials,
            recent_recordings: cfg.recent_recordings,
            obs_verified: false,
            obs_version: String::new(),
            last_hist_push: Instant::now(),
        }
    }
}

impl StreamingState {
    pub fn is_active(&self) -> bool {
        self.live_active || self.recording_active
    }

    pub fn elapsed_text(&self) -> String {
        if self.timecode.is_empty() {
            "00:00:00".to_string()
        } else {
            self.timecode.clone()
        }
    }

    pub fn save_config(&self) {
        let cfg = PersistedStreamConfig {
            destination: self.destination,
            source: self.source,
            rtmp_url: self.rtmp_url.clone(),
            stream_key: if self.remember_credentials {
                self.stream_key.clone()
            } else {
                String::new()
            },
            obs_host: self.obs_host.clone(),
            obs_port: self.obs_port,
            obs_password: if self.remember_credentials {
                self.obs_password.clone()
            } else {
                String::new()
            },
            obs_scene: self.obs_scene.clone(),
            output_folder: self.output_folder.clone(),
            encoder: self.encoder.clone(),
            target_bitrate_kbps: self.target_bitrate_kbps,
            target_fps: self.target_fps,
            remember_credentials: self.remember_credentials,
            recent_recordings: self.recent_recordings.clone(),
        };
        let _ = write_json_atomic("streaming.json", &cfg, true);
    }

    pub fn record_finished_output(&mut self, path: String, mode: &str, duration: &str) {
        if self.recent_recordings.first().map(|r| r.path.as_str()) == Some(path.as_str()) {
            return;
        }
        self.recent_recordings.insert(
            0,
            RecordingHistoryEntry {
                path,
                mode: mode.to_string(),
                duration: duration.to_string(),
                timestamp: chrono::Local::now().format("%Y-%m-%d %H:%M").to_string(),
            },
        );
        self.recent_recordings.truncate(20);
        self.save_config();
    }

    pub fn sync_from_bridge(&mut self, bridge: &StreamingBridge) {
        let was_active = self.is_active();
        let snap = bridge.snapshot();
        let active = snap.active && bridge.is_active();
        match self.destination {
            StreamDestination::LocalRecord => {
                self.recording_active = active;
                self.live_active = false;
            }
            StreamDestination::RtmpDirect | StreamDestination::ObsWebSocketV5 => {
                self.live_active = active;
                self.recording_active = false;
            }
        }
        self.fps = snap.fps;
        self.bitrate_kbps = snap.bitrate_kbps;
        self.dropped_frames = snap.dropped_frames;
        self.speed = snap.speed;
        self.timecode = if snap.timecode.is_empty() {
            format_hhmmss(snap.duration_secs)
        } else {
            snap.timecode
        };
        self.health_label = snap.health_label;
        self.status_note = snap.status_note;
        if let Some(ref out_p) = snap.output_path {
            self.last_output_path = Some(out_p.clone());
            if was_active && !active {
                let tc = self.timecode.clone();
                self.record_finished_output(out_p.clone(), &snap.mode_label, &tc);
            }
        }
        self.obs_verified = snap.obs_connected;
        self.obs_version = snap.obs_version;

        if self.last_hist_push.elapsed().as_millis() >= 250 {
            self.last_hist_push = Instant::now();
            if self.fps_history.len() >= 48 {
                self.fps_history.pop_front();
            }
            self.fps_history.push_back(self.fps);
        }
    }
}

fn load_stream_config() -> PersistedStreamConfig {
    read_json("streaming.json").unwrap_or_default()
}

pub fn build_rtmp_target_url(base_url: &str, stream_key: &str) -> Result<String, String> {
    let base = base_url.trim().trim_end_matches('/');
    if !base.starts_with("rtmp://") && !base.starts_with("rtmps://") {
        return Err("La URL RTMP debe comenzar con rtmp:// o rtmps://.".to_string());
    }
    let key = stream_key.trim().trim_start_matches('/');
    if key.is_empty() {
        Ok(base.to_string())
    } else {
        Ok(format!("{}/{}", base, key))
    }
}

pub fn format_hhmmss(secs: u64) -> String {
    let h = secs / 3600;
    let m = (secs % 3600) / 60;
    let s = secs % 60;
    format!("{:02}:{:02}:{:02}", h, m, s)
}

#[derive(Debug, Clone)]
pub struct StartStreamParams {
    pub destination: StreamDestination,
    pub source: StreamInputSource,
    pub rtmp_url: String,
    pub stream_key: String,
    pub obs_host: String,
    pub obs_port: u16,
    pub obs_password: String,
    pub obs_scene: String,
    pub output_folder: String,
    pub encoder: String,
    pub target_bitrate_kbps: u32,
    pub target_fps: u32,
}

/// Launches the REAL streaming/recording worker (FFmpeg MKV remux/encode, FFmpeg FLV RTMP push, or OBS WebSocket v5).
pub fn launch_real_stream(
    rt: &tokio::runtime::Handle,
    stream_bridge: StreamingBridge,
    vision_bridge: VisionLiveBridge,
    params: StartStreamParams,
    on_status: Arc<dyn Fn(String, bool) + Send + Sync>,
) {
    stream_bridge.stop();
    let my_gen = stream_bridge.next_generation();
    let (shut_tx, shut_rx) = watch::channel(false);
    if let Ok(mut g) = stream_bridge.shutdown_tx.lock() {
        *g = Some(shut_tx);
    }

    rt.spawn(async move {
        let res = match params.destination {
            StreamDestination::ObsWebSocketV5 => {
                run_obs_session(stream_bridge.clone(), params, shut_rx, on_status.clone()).await
            }
            StreamDestination::LocalRecord | StreamDestination::RtmpDirect => {
                run_ffmpeg_session(
                    stream_bridge.clone(),
                    vision_bridge,
                    params,
                    shut_rx,
                    on_status.clone(),
                )
                .await
            }
        };

        if stream_bridge.is_generation(my_gen) {
            if let Err(err) = res {
                if let Ok(mut t) = stream_bridge.telemetry.lock() {
                    t.active = false;
                    t.fps = 0.0;
                    t.bitrate_kbps = 0.0;
                    t.health_label = "Error".to_string();
                    t.status_note = err.clone();
                    t.last_error = Some(err.clone());
                }
                on_status(err, false);
            } else {
                if let Ok(mut t) = stream_bridge.telemetry.lock() {
                    t.active = false;
                    t.fps = 0.0;
                    t.bitrate_kbps = 0.0;
                    t.health_label = "Detenido".to_string();
                    if t.output_path.is_some() {
                        t.status_note = format!(
                            "Grabación guardada: {}",
                            t.output_path.as_deref().unwrap_or("")
                        );
                    } else {
                        t.status_note = "Emisión detenida correctamente.".to_string();
                    }
                }
                on_status("LIVE / REC detenido correctamente.".to_string(), true);
            }

            if let Ok(mut g) = stream_bridge.shutdown_tx.lock() {
                *g = None;
            }
        }
    });
}

/// Tests OBS WebSocket v5 connectivity & authentication without starting a stream.
pub async fn probe_obs_connection(host: String, port: u16, password: String) -> Result<String, String> {
    let mut client = ObsWebSocketClient::connect(&host, port, &password).await?;
    let status = client.query_status().await?;
    Ok(format!(
        "OBS WebSocket v{} conectado · FPS {:.1} · Stream: {} · Rec: {}",
        status.obs_ws_version,
        status.active_fps,
        if status.stream_active { "ACTIVO" } else { "Inactivo" },
        if status.record_active { "ACTIVO" } else { "Inactivo" }
    ))
}

async fn run_obs_session(
    bridge: StreamingBridge,
    params: StartStreamParams,
    mut shut_rx: watch::Receiver<bool>,
    on_status: Arc<dyn Fn(String, bool) + Send + Sync>,
) -> Result<(), String> {
    if let Ok(mut t) = bridge.telemetry.lock() {
        t.active = true;
        t.mode_label = "OBS WebSocket v5".to_string();
        t.health_label = "Conectando...".to_string();
        t.status_note = format!("Conectando a OBS WebSocket en {}:{}...", params.obs_host, params.obs_port);
        t.output_path = None;
        t.last_error = None;
    }

    let mut obs = ObsWebSocketClient::connect(&params.obs_host, params.obs_port, &params.obs_password).await?;

    if !params.obs_scene.trim().is_empty() {
        let _ = obs
            .request(
                "SetCurrentProgramScene",
                Some(serde_json::json!({ "sceneName": params.obs_scene.trim() })),
            )
            .await;
    }

    let initial = obs.query_status().await?;
    if !initial.stream_active {
        obs.request("StartStream", None).await?;
    }

    let msg = format!(
        "OBS WebSocket v{} emitiendo en vivo ({}:{}).",
        obs.obs_ws_version, params.obs_host, params.obs_port
    );
    on_status(msg.clone(), true);
    if let Ok(mut t) = bridge.telemetry.lock() {
        t.obs_connected = true;
        t.obs_version = obs.obs_ws_version.clone();
        t.health_label = "Óptima".to_string();
        t.status_note = msg;
    }

    let mut ticker = tokio::time::interval(Duration::from_secs(1));
    loop {
        tokio::select! {
            _ = shut_rx.changed() => {
                if *shut_rx.borrow() {
                    let _ = obs.request("StopStream", None).await;
                    return Ok(());
                }
            }
            _ = ticker.tick() => {
                let st = obs.query_status().await?;
                if let Ok(mut t) = bridge.telemetry.lock() {
                    t.obs_connected = true;
                    t.obs_version = st.obs_ws_version;
                    t.fps = st.active_fps;
                    t.bitrate_kbps = st.bitrate_kbps;
                    t.timecode = st.timecode;
                    t.dropped_frames = st.skipped_frames;
                    t.health_label = if !st.stream_active {
                        "OBS detenido".to_string()
                    } else if st.skipped_frames > 0 && st.total_frames > 0 && (st.skipped_frames as f32 / st.total_frames as f32) > 0.03 {
                        "Degradada".to_string()
                    } else {
                        "Óptima".to_string()
                    };
                }
                if !st.stream_active {
                    return Ok(());
                }
            }
        }
    }
}

async fn run_ffmpeg_session(
    bridge: StreamingBridge,
    vision_bridge: VisionLiveBridge,
    params: StartStreamParams,
    mut shut_rx: watch::Receiver<bool>,
    on_status: Arc<dyn Fn(String, bool) + Send + Sync>,
) -> Result<(), String> {
    let is_record = params.destination == StreamDestination::LocalRecord;
    let use_ve_pipe = params.source == StreamInputSource::VisionEngine;

    if use_ve_pipe && !vision_bridge.is_active() {
        return Err(
            "Inicia VisionEngine (VER PANTALLA) primero, o cambia la fuente a «Escritorio» para grabar/emitir sin teléfono."
                .to_string(),
        );
    }

    let (target_arg, output_path_opt) = if is_record {
        let dir = PathBuf::from(&params.output_folder);
        fs::create_dir_all(&dir).map_err(|e| format!("No se pudo crear carpeta de grabación: {}", e))?;
        let filename = format!(
            "NOVORA-REC-{}.mkv",
            chrono::Local::now().format("%Y%m%d-%H%M%S")
        );
        let full = dir.join(filename);
        let full_str = full.to_string_lossy().to_string();
        (full_str.clone(), Some(full_str))
    } else {
        let rtmp = build_rtmp_target_url(&params.rtmp_url, &params.stream_key)?;
        (rtmp, None)
    };

    let (tap_rx_opt, codec_demuxer, init_cfg) = if use_ve_pipe {
        let (rx, cfg) = vision_bridge.attach_stream_tap();
        let demux = cfg
            .as_ref()
            .map(|(c, _)| match c {
                VideoCodec::H264 => "h264",
                VideoCodec::H265 => "hevc",
                VideoCodec::Av1 => "obu",
                VideoCodec::Vp8 | VideoCodec::Vp9 => "ivf",
            })
            .unwrap_or("h264");
        (Some(rx), demux, cfg.map(|(_, bytes)| bytes))
    } else {
        (None, "h264", None)
    };

    let args = build_ffmpeg_stream_args(&params, use_ve_pipe, codec_demuxer, &target_arg);

    let mut child = tokio_command_no_window(ffmpeg_binary())
        .args(&args)
        .stdin(Stdio::piped())
        .stdout(Stdio::piped())
        .stderr(Stdio::null())
        .spawn()
        .map_err(|e| format!("No se pudo iniciar {} para LIVE/REC: {}", ffmpeg_binary(), e))?;

    let mut stdin = child.stdin.take();
    let stdout = child.stdout.take().ok_or("FFmpeg no abrió canal -progress pipe:1")?;

    let start_msg = if is_record {
        format!(
            "Grabando MKV real en {}",
            output_path_opt.as_deref().unwrap_or("")
        )
    } else {
        format!("Emitiendo RTMP real hacia {}", params.rtmp_url)
    };
    if let Ok(mut t) = bridge.telemetry.lock() {
        t.active = true;
        t.mode_label = if is_record { "REC MKV" } else { "LIVE RTMP" }.to_string();
        t.health_label = if use_ve_pipe { "Esperando keyframe..." } else { "Óptima" }.to_string();
        t.status_note = start_msg.clone();
        t.output_path = output_path_opt;
        t.dropped_frames = 0;
        t.last_error = None;
    }
    on_status(start_msg, true);

    // Feeder task if piping real VisionEngine H.264/H.265 stream into FFmpeg
    let feed_task = if let Some(mut rx) = tap_rx_opt {
        let mut pipe_in = stdin.take().ok_or("Sin stdin FFmpeg para tap VE")?;
        let mut feed_shut = shut_rx.clone();
        Some(tokio::spawn(async move {
            let mut synced_keyframe = false;
            if let Some(cfg) = init_cfg {
                let _ = pipe_in.write_all(&cfg).await;
            }
            loop {
                tokio::select! {
                    _ = feed_shut.changed() => break,
                    pkt = rx.recv() => {
                        let Some(p) = pkt else { break };
                        if !synced_keyframe {
                            if p.is_config {
                                let _ = pipe_in.write_all(&p.payload).await;
                                continue;
                            }
                            if !p.is_keyframe {
                                continue;
                            }
                            synced_keyframe = true;
                        }
                        if pipe_in.write_all(&p.payload).await.is_err() {
                            break;
                        }
                    }
                }
            }
            let _ = pipe_in.flush().await;
            drop(pipe_in);
        }))
    } else {
        None
    };

    // Real FFmpeg `-progress pipe:1` parser task (4 verifiable signals: FPS, Bitrate, Duration, Health)
    let bridge_prog = bridge.clone();
    let target_fps = params.target_fps.max(1) as f32;
    let started_at = Instant::now();
    let mut lines = BufReader::new(stdout).lines();

    loop {
        tokio::select! {
            _ = shut_rx.changed() => {
                if *shut_rx.borrow() {
                    if let Some(ref mut s) = stdin {
                        let _ = s.write_all(b"q\n").await;
                        let _ = s.flush().await;
                    }
                    if let Some(ft) = feed_task {
                        ft.abort();
                    }
                    vision_bridge.detach_stream_tap();
                    let _ = tokio::time::timeout(Duration::from_secs(3), child.wait()).await;
                    let _ = child.kill().await;
                    return Ok(());
                }
            }
            line_res = lines.next_line() => {
                match line_res {
                    Ok(Some(line)) => {
                        apply_ffmpeg_progress_line(&line, &bridge_prog, target_fps, started_at);
                        if line.trim() == "progress=end" {
                            break;
                        }
                    }
                    Ok(None) | Err(_) => break,
                }
            }
        }
    }

    if let Some(ft) = feed_task {
        ft.abort();
    }
    vision_bridge.detach_stream_tap();
    let status = child.wait().await.map_err(|e| e.to_string())?;
    if !status.success() && !*shut_rx.borrow() {
        return Err(format!(
            "FFmpeg LIVE/REC finalizó inesperadamente (código {:?}). Verifica URL/clave o dispositivo de captura.",
            status.code()
        ));
    }
    Ok(())
}

pub fn build_ffmpeg_stream_args(
    params: &StartStreamParams,
    use_ve_pipe: bool,
    codec_demuxer: &str,
    target_arg: &str,
) -> Vec<String> {
    let mut args = vec![
        "-hide_banner".to_string(),
        "-loglevel".to_string(),
        "error".to_string(),
        "-progress".to_string(),
        "pipe:1".to_string(),
        "-nostats".to_string(),
    ];

    let is_record = params.destination == StreamDestination::LocalRecord;
    let fps_str = params.target_fps.clamp(15, 120).to_string();
    let br_str = format!("{}k", params.target_bitrate_kbps.clamp(500, 50_000));
    let buf_str = format!("{}k", params.target_bitrate_kbps.clamp(500, 50_000) * 2);
    let gop_str = (params.target_fps.clamp(15, 120) * 2).to_string();

    if use_ve_pipe {
        args.extend([
            "-fflags".into(),
            "+genpts".into(),
            "-r".into(),
            fps_str.clone(),
            "-f".into(),
            codec_demuxer.into(),
            "-i".into(),
            "pipe:0".into(),
        ]);
        if is_record || codec_demuxer == "h264" {
            // Zero-reencode remux directly from LINK Control H.264 stream!
            args.extend(["-c:v".into(), "copy".into()]);
        } else {
            let enc = if params.encoder == "auto" { "libx264" } else { params.encoder.as_str() };
            args.extend(["-c:v".into(), enc.into()]);
            if enc == "libx264" {
                args.extend(["-preset".into(), "veryfast".into(), "-tune".into(), "zerolatency".into()]);
            }
            args.extend([
                "-pix_fmt".into(),
                "yuv420p".into(),
                "-b:v".into(),
                br_str.clone(),
                "-maxrate".into(),
                br_str.clone(),
                "-bufsize".into(),
                buf_str.clone(),
                "-g".into(),
                gop_str.clone(),
            ]);
        }
    } else {
        // Standalone cross-platform desktop capture fallback (Linux x11grab / Windows gdigrab)
        #[cfg(target_os = "windows")]
        {
            args.extend([
                "-f".into(),
                "gdigrab".into(),
                "-framerate".into(),
                fps_str.clone(),
                "-i".into(),
                "desktop".into(),
            ]);
        }
        #[cfg(not(target_os = "windows"))]
        {
            let disp = std::env::var("DISPLAY").unwrap_or_else(|_| ":0.0".to_string());
            args.extend([
                "-f".into(),
                "x11grab".into(),
                "-framerate".into(),
                fps_str.clone(),
                "-i".into(),
                disp,
            ]);
        }
        let enc = if params.encoder == "auto" { "libx264" } else { params.encoder.as_str() };
        args.extend(["-c:v".into(), enc.into()]);
        if enc == "libx264" {
            args.extend(["-preset".into(), "veryfast".into(), "-tune".into(), "zerolatency".into()]);
        }
        args.extend([
            "-pix_fmt".into(),
            "yuv420p".into(),
            "-b:v".into(),
            br_str.clone(),
            "-maxrate".into(),
            br_str,
            "-bufsize".into(),
            buf_str,
            "-g".into(),
            gop_str,
        ]);
    }

    if is_record {
        args.extend(["-f".into(), "matroska".into(), target_arg.to_string()]);
    } else {
        args.extend([
            "-flvflags".into(),
            "no_duration_filesize".into(),
            "-f".into(),
            "flv".into(),
            target_arg.to_string(),
        ]);
    }
    args
}

pub fn apply_ffmpeg_progress_line(
    line: &str,
    bridge: &StreamingBridge,
    target_fps: f32,
    started_at: Instant,
) {
    let Some((k, v)) = line.trim().split_once('=') else {
        return;
    };
    let val = v.trim();
    let Ok(mut t) = bridge.telemetry.lock() else {
        return;
    };
    match k {
        "fps" => {
            if let Ok(fps) = val.parse::<f32>() {
                t.fps = fps;
            }
        }
        "bitrate" => {
            let cleaned = val.trim_end_matches("kbits/s").trim();
            if let Ok(kb) = cleaned.parse::<f32>() {
                t.bitrate_kbps = kb;
            }
        }
        "out_time_us" => {
            if let Ok(us) = val.parse::<u64>() {
                let secs = us / 1_000_000;
                t.duration_secs = secs;
                t.timecode = format_hhmmss(secs);
            }
        }
        "drop_frames" => {
            if let Ok(d) = val.parse::<u64>() {
                t.dropped_frames = d;
            }
        }
        "speed" => {
            let cleaned = val.trim_end_matches('x').trim();
            if let Ok(sp) = cleaned.parse::<f32>() {
                t.speed = sp;
            }
        }
        "progress" => {
            if t.duration_secs == 0 {
                let s = started_at.elapsed().as_secs();
                t.duration_secs = s;
                t.timecode = format_hhmmss(s);
            }
            t.health_label = if t.speed > 0.0 && t.speed < 0.85 {
                "Lento (<0.85x)".to_string()
            } else if t.fps > 0.5 && t.fps < target_fps * 0.80 {
                "FPS bajos".to_string()
            } else {
                "Óptima".to_string()
            };
        }
        _ => {}
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn builds_rtmp_target_url_cleanly() {
        assert_eq!(
            build_rtmp_target_url("rtmp://live.twitch.tv/app/", "/live_123").unwrap(),
            "rtmp://live.twitch.tv/app/live_123"
        );
        assert!(build_rtmp_target_url("http://invalid", "key").is_err());
    }

    #[test]
    fn parses_ffmpeg_progress_lines_into_4_signals() {
        let bridge = StreamingBridge::new();
        let start = Instant::now();
        apply_ffmpeg_progress_line("fps=59.8", &bridge, 60.0, start);
        apply_ffmpeg_progress_line("bitrate=6124.5kbits/s", &bridge, 60.0, start);
        apply_ffmpeg_progress_line("out_time_us=125000000", &bridge, 60.0, start);
        apply_ffmpeg_progress_line("speed=1.01x", &bridge, 60.0, start);
        apply_ffmpeg_progress_line("progress=continue", &bridge, 60.0, start);

        let snap = bridge.snapshot();
        assert!((snap.fps - 59.8).abs() < 0.05);
        assert!((snap.bitrate_kbps - 6124.5).abs() < 0.2);
        assert_eq!(snap.timecode, "00:02:05");
        assert_eq!(snap.health_label, "Óptima");
    }

    #[test]
    fn builds_ffmpeg_args_for_mkv_copy_and_hevc_rtmp_transcode() {
        let mkv_params = StartStreamParams {
            destination: StreamDestination::LocalRecord,
            source: StreamInputSource::VisionEngine,
            rtmp_url: String::new(),
            stream_key: String::new(),
            obs_host: "127.0.0.1".into(),
            obs_port: 4455,
            obs_password: String::new(),
            obs_scene: String::new(),
            output_folder: "/tmp".into(),
            encoder: "auto".into(),
            target_bitrate_kbps: 12_000,
            target_fps: 60,
        };
        let mkv = build_ffmpeg_stream_args(&mkv_params, true, "h264", "/tmp/out.mkv");
        assert!(mkv.contains(&"copy".to_string()));
        assert!(mkv.contains(&"matroska".to_string()));

        let mut rtmp_params = mkv_params;
        rtmp_params.destination = StreamDestination::RtmpDirect;
        let flv = build_ffmpeg_stream_args(&rtmp_params, true, "hevc", "rtmp://example/live/key");
        assert!(flv.contains(&"libx264".to_string()));
        assert!(flv.contains(&"zerolatency".to_string()));
        assert!(flv.contains(&"yuv420p".to_string()));
        assert!(flv.contains(&"no_duration_filesize".to_string()));
        assert!(flv.contains(&"flv".to_string()));
    }
}
